using System.Collections.ObjectModel;

namespace WinCaptionFlow;

internal sealed class CaptionHistory
{
    internal const int PauseMs = 2000;

    // Only the recent window and the unfinished line preceding it need re-alignment.
    // Older rows remain in Rows but never participate in another text comparison.
    private string buffer = "";
    private int windowStart;
    private int firstRow;
    private readonly List<int> starts = [];
    private HashSet<int> pauses = [];
    private long changedAt;
    private long nextId;
    private bool disconnected;

    public ObservableCollection<CaptionRow> Rows { get; } = [];
    public void Disconnect() => disconnected = true;

    public bool Observe(string snapshot, DateTime localTime, long ticks)
    {
        string next = SentenceSplitter.Normalize(snapshot);
        if (next.Length == 0) return false;
        string old = buffer[windowStart..];
        bool paused = disconnected || ticks - changedAt >= PauseMs;
        if (next == old) return false;

        int shift = Align(old, next);
        // A new question can start with the same word as the last one. After
        // silence, don't discard a whole finished sentence on a weak prefix.
        if (shift == 0 && paused && HasTerminal(old) && CommonPrefix(old, next) * 2 < old.Length)
            shift = -1;
        int offset;
        int expanded = FindExpandedWindow(old, next);
        if (expanded >= 0)
        {
            offset = expanded;
        }
        else if (shift >= 0)
        {
            offset = windowStart + shift;
        }
        else if (!paused && !HasTerminal(old) && starts.Count > 0)
        {
            // The recognizer replaced the entire unfinished sentence.
            offset = Math.Max(windowStart, starts[^1]);
        }
        else
        {
            offset = buffer.Length;
            paused = true;
        }

        int shared = offset + CommonPrefix(buffer.AsSpan(offset), next);
        bool extends = shared == buffer.Length;
        int previousEnd = buffer.Length;
        windowStart = offset;
        if (extends && next.Length == previousEnd - offset) return false; // left edge only

        disconnected = false;
        buffer = buffer[..offset] + next;
        changedAt = ticks;
        pauses.RemoveWhere(p => p > shared || p >= buffer.Length);
        if (paused && extends && previousEnd > 0 &&
            !SentenceSplitter.IsStop(buffer[previousEnd]) && !SentenceSplitter.IsClosing(buffer[previousEnd]))
            pauses.Add(previousEnd);

        // Reparse from the affected row, including the preceding punctuation when
        // a decimal or closing quote arrives later than its apparent sentence end.
        int index = starts.Count - 1;
        while (index >= 0 && starts[index] >= shared) index--;
        index = Math.Max(0, index);
        int from = index == 0 ? 0 : starts[index];
        foreach (var (start, text) in SentenceSplitter.Split(buffer, from, pauses))
        {
            if (index < starts.Count)
            {
                starts[index] = start;
                Rows[firstRow + index].Revise(text);
            }
            else
            {
                starts.Add(start);
                Rows.Add(new(++nextId, localTime, text));
            }
            index++;
        }

        while (starts.Count > index)
        {
            starts.RemoveAt(starts.Count - 1);
            Rows.RemoveAt(Rows.Count - 1);
        }
        TrimBuffer();
        return true;
    }

    // Resizing the source can reveal rows which just scrolled out. Compare the
    // whole newly revealed prefix, not just the text of one repeated sentence.
    private int FindExpandedWindow(string old, string next)
    {
        if (windowStart == 0 || next.Length <= old.Length || next.StartsWith(old, StringComparison.Ordinal))
            return -1;
        int from = Math.Max(0, buffer.Length - next.Length);
        for (int i = from; i < windowStart; i++)
            if (next.AsSpan().StartsWith(buffer.AsSpan(i))) return i;
        return -1;
    }

    private void TrimBuffer()
    {
        const int resizeContext = 1024;
        if (windowStart <= resizeContext) return;
        int count = starts.FindLastIndex(start => start <= windowStart - resizeContext);
        if (count <= 0) return;
        int cut = starts[count];
        buffer = buffer[cut..];
        windowStart -= cut;
        firstRow += count;
        starts.RemoveRange(0, count);
        for (int i = 0; i < starts.Count; i++) starts[i] -= cut;
        pauses = pauses.Where(p => p > cut).Select(p => p - cut).ToHashSet();
    }

    private static bool HasTerminal(string text)
    {
        int i = text.Length - 1;
        while (i >= 0 && SentenceSplitter.IsClosing(text[i])) i--;
        return i >= 0 && SentenceSplitter.IsStop(text[i]);
    }

    private static int CommonPrefix(ReadOnlySpan<char> a, ReadOnlySpan<char> b) =>
        a.CommonPrefixLength(b);

    internal static int Align(string old, string next)
    {
        int best = CommonPrefix(old, next);
        if (best == old.Length || best == next.Length) return 0;
        int shift = best > 0 ? 0 : -1;
        // Choose the longest anchor, even when a scroll and a tail revision
        // happen in the same frame. Never match arbitrary punctuation alone.
        for (int i = 1; i < old.Length - best; i++)
        {
            if (old[i] != next[0]) continue;
            int length = CommonPrefix(old.AsSpan(i), next);
            if (length <= best || length < 2) continue;
            if (i + length < old.Length && length < 3) continue;
            best = length;
            shift = i;
        }
        return shift;
    }
}
