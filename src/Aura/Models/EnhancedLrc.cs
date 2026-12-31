namespace Aura;

/// <summary>
/// Reads the word timings that Enhanced LRC writes inside a line:
/// <c>&lt;00:01.00&gt;The &lt;00:01.40&gt;tide&lt;00:01.90&gt;</c>.
/// </summary>
internal static class EnhancedLrc
{
    /// <summary>The end of a word that lasts until the next line.</summary>
    internal const int UnknownEnd = -1;

    private static readonly Regex Stamp = new(@"<(\d{1,3}:\d{2}(?:[.:]\d{1,3})?)>");
    private static readonly Regex Voice = new(@"^v\d+:\s*");

    /// <summary>The text of a line without its marks, and its words if all have a time.</summary>
    internal static (string Text, LyricWord[] Words) ReadLine(string line)
    {
        var stamps = Stamp.Matches(line);
        if (stamps.Count == 0)
            return (line, []);
        var words = new List<LyricWord>();
        string text = Voice.Replace(line[..stamps[0].Index].TrimStart(), "");
        bool isTimed = string.IsNullOrWhiteSpace(text);
        for (int i = 0; i < stamps.Count; i++)
        {
            int from = stamps[i].Index + stamps[i].Length;
            int to = i + 1 < stamps.Count ? stamps[i + 1].Index : line.Length;
            string word = line[from..to];
            // Some files put a space on both sides of the mark.
            if (text.Length == 0 || char.IsWhiteSpace(text[^1]))
                word = word.TrimStart();
            text += word;
            if (string.IsNullOrWhiteSpace(word))
            {
                // A mark without text only says when the word before it ends.
                if (words.Count > 0)
                    words[^1] = words[^1] with { Text = words[^1].Text + word };
                continue;
            }
            int startMs = NativeEngine.ParseTimestamp(stamps[i].Groups[1].Value);
            int endMs =
                i + 1 < stamps.Count
                    ? NativeEngine.ParseTimestamp(stamps[i + 1].Groups[1].Value)
                    : UnknownEnd;
            isTimed &= startMs >= 0 && (endMs == UnknownEnd || endMs >= startMs);
            words.Add(new(word, startMs, endMs));
        }
        return (text.Trim(), isTimed ? words.ToArray() : []);
    }
}
