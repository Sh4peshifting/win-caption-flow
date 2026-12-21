using System.Text.RegularExpressions;

namespace WinCaptionFlow;

internal static class SentenceSplitter
{
    // A visual line wrap isn't a speech boundary. Preserve spaces between Latin words.
    public static string Normalize(string text)
    {
        text = text.Trim();
        return Regex.Replace(text, @"[ \t]*[\r\n]+[ \t]*", match =>
        {
            var start = match.Index;
            var end = start + match.Length;
            return start > 0 && end < text.Length &&
                char.IsAsciiLetterOrDigit(text[start - 1]) && char.IsAsciiLetterOrDigit(text[end])
                ? " " : "";
        });
    }

    public static bool IsStop(char c) => "。！？!?….".Contains(c);
    public static bool IsClosing(char c) => "”’」』】）》〉)]\"'".Contains(c);

    private static bool EndsSentence(string text, int i)
    {
        if (!IsStop(text[i])) return false;
        if (text[i] != '.' || i == 0 || i + 1 == text.Length) return true;
        // Inside a decimal, version number, or domain name.
        return !(char.IsAsciiLetterOrDigit(text[i - 1]) && char.IsAsciiLetterOrDigit(text[i + 1]));
    }

    public static IEnumerable<(int Start, string Text)> Split(string text, int from, HashSet<int> pauses)
    {
        int i = from;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
                continue;
            }

            int start = i;
            while (i < text.Length)
            {
                if (i > start && pauses.Contains(i)) break;
                if (!EndsSentence(text, i++)) continue;
                while (i < text.Length && (IsStop(text[i]) || IsClosing(text[i]))) i++;
                break;
            }
            yield return (start, text[start..i].TrimEnd());
        }
    }
}
