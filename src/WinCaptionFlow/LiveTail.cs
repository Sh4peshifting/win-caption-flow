using System.Globalization;
using System.Text;

namespace WinCaptionFlow;

// One instance per activation. Only text to the right of the cursor can be sent.
// Never attempt to "correct" an editor by deleting already emitted characters.
internal sealed class LiveTail
{
    private const int StableMs = 600;
    private string previous;
    private int cursor;
    private readonly List<long> seen = [];

    public LiveTail(string baseline)
    {
        previous = SentenceSplitter.Normalize(baseline);
        cursor = previous.Length;
    }

    public bool Observe(string snapshot, long now)
    {
        string next = SentenceSplitter.Normalize(snapshot);
        if (next == previous) return true;
        int shift = CaptionHistory.Align(previous, next);
        if (shift < 0 || shift > cursor) return false;
        int shared = previous.AsSpan(shift).CommonPrefixLength(next);
        cursor -= shift;
        // A revision crossed the activation or output boundary. Without a
        // trustworthy mapping it is unsafe to resend part of that sentence.
        if (shared < cursor) return false;
        int unchanged = shared - cursor;
        seen.RemoveRange(unchanged, seen.Count - unchanged);
        while (seen.Count < next.Length - cursor) seen.Add(now);
        previous = next;
        return true;
    }

    public string TakeStable(long now)
    {
        int end = cursor;
        while (end < previous.Length && end - cursor < 24)
        {
            int size = StringInfo.GetNextTextElementLength(previous.AsSpan(end));
            if (now - seen[end + size - cursor - 1] < StableMs) break;
            end += size;
        }
        if (end == cursor) return "";
        var result = new StringBuilder();
        foreach (char c in previous.AsSpan(cursor, end - cursor))
        {
            if (char.IsControl(c) || c is '\u2028' or '\u2029') continue;
            result.Append(c);
        }
        seen.RemoveRange(0, end - cursor);
        cursor = end;
        return result.ToString();
    }
}
