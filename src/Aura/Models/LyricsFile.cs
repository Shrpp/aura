namespace Aura;

/// <summary>
/// Reads the word timings that LRCLIB publishes. It covers the few YAML forms that they use, and
/// anything unexpected only means that the line has no word timings.
/// </summary>
internal static class LyricsFile
{
    private static readonly Regex TextLine = new(@"^(\s*)- text:\s?(.*)$");
    private static readonly Regex TimeLine = new(@"^\s+(start_ms|end_ms):\s*(\d{1,8})\s*$");

    private sealed class Entry
    {
        public string Text;
        public int StartMs = -1;
        public int EndMs = -1;
        public readonly List<Entry> Words = [];
    }

    internal static Lyrics Parse(string file)
    {
        var lines = new List<Entry>();
        Entry current = null;
        foreach (string row in file.Replace("\r", "").Split('\n').Take(60000))
        {
            var text = TextLine.Match(row);
            if (text.Success)
            {
                current = new Entry { Text = ReadScalar(text.Groups[2].Value) };
                bool isWord = text.Groups[1].Length > 0;
                if (!isWord)
                    lines.Add(current);
                else if (lines.Count > 0)
                    lines[^1].Words.Add(current);
                continue;
            }
            var time = TimeLine.Match(row);
            if (!time.Success || current == null)
                continue;
            int value = int.Parse(time.Groups[2].Value, CultureInfo.InvariantCulture);
            if (time.Groups[1].Value == "start_ms")
                current.StartMs = value;
            else
                current.EndMs = value;
        }
        var timed = lines
            .Where(line => line.StartMs >= 0 && !string.IsNullOrWhiteSpace(line.Text))
            .OrderBy(line => line.StartMs)
            .ToArray();
        return new()
        {
            Lines = timed.Select(line => line.Text.Trim()).ToArray(),
            Times = timed.Select(line => line.StartMs).ToArray(),
            Words = timed.Select(ReadWords).ToArray(),
        };
    }

    /// <summary>A word without its own end lasts until the next one, or until the line ends.</summary>
    private static LyricWord[] ReadWords(Entry line)
    {
        var words = new LyricWord[line.Words.Count];
        for (int i = words.Length - 1; i >= 0; i--)
        {
            var word = line.Words[i];
            int limit = i + 1 < words.Length ? words[i + 1].StartMs : line.EndMs;
            int endMs = word.EndMs >= 0 ? word.EndMs : limit;
            if (word.StartMs < 0 || endMs < word.StartMs)
                return [];
            words[i] = new(word.Text, word.StartMs, endMs);
        }
        string joined = string.Concat(words.Select(word => word.Text));
        return joined.Trim() == line.Text.Trim() ? words : [];
    }

    private static string ReadScalar(string value)
    {
        value = value.TrimEnd();
        if (value.Length > 1 && value[0] == '\'' && value[^1] == '\'')
            return value[1..^1].Replace("''", "'");
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
            return value;
        try
        {
            return JsonSerializer.Deserialize<string>(value);
        }
        catch (JsonException)
        {
            return value[1..^1];
        }
    }
}
