namespace Aura;

internal readonly record struct LyricWord(string Text, int StartMs, int EndMs);

internal class Lyrics
{
    private const int LongestWordMs = 2000;

    internal string[] Lines = [];
    internal int[] Times = [];

    /// <summary>Words of each line. A line without word timings has none.</summary>
    internal LyricWord[][] Words = [];

    internal int FindLineAt(int positionMs) =>
        Times.Length == 0 ? -1 : NativeEngine.FindActiveLine(Times, positionMs);

    internal static Lyrics Parse(string raw)
    {
        var rows = new List<(int t, string s, LyricWord[] words)>();
        var plain = new List<string>();
        int offset = 0;
        foreach (string line in raw.Replace("\r", "").Split('\n').Take(5000))
        {
            var body = line.Trim();
            if (body.Length == 0)
                continue;
            var offsetTag = Regex.Match(
                body,
                @"^\[offset:([+-]?\d{1,7})\]$",
                RegexOptions.IgnoreCase
            );
            if (offsetTag.Success)
            {
                offset = int.Parse(offsetTag.Groups[1].Value);
                continue;
            }
            if (Regex.IsMatch(body, @"^\[[A-Za-z]{2,8}:"))
                continue;
            var stamps = new List<int>();
            while (body.StartsWith('[') && body.IndexOf(']') is > 0 and < 20)
            {
                int close = body.IndexOf(']');
                int startMs = NativeEngine.ParseTimestamp(body[1..close]);
                if (startMs < 0)
                    break;
                stamps.Add(startMs);
                body = body[(close + 1)..].TrimStart();
            }
            (body, var words) = EnhancedLrc.ReadLine(body);
            if (body.Length == 0)
                continue;
            plain.Add(body);
            foreach (int startMs in stamps)
                // The words have only one time, so a repeated line follows the music as a whole.
                rows.Add((startMs, body, stamps.Count == 1 ? words : []));
        }
        if (rows.Count == 0)
            return new() { Lines = plain.ToArray() };
        var ordered = rows.OrderBy(row => row.t).ToArray();
        bool hasWords = ordered.Any(row => row.words.Length > 0);
        return new()
        {
            Lines = ordered.Select(row => row.s).ToArray(),
            Times = ordered.Select(row => Math.Max(0, row.t - offset)).ToArray(),
            Words = hasWords ? ordered.Select(ReadWords).ToArray() : [],
        };

        LyricWord[] ReadWords((int t, string s, LyricWord[] words) row, int index)
        {
            int nextMs = index + 1 < ordered.Length ? ordered[index + 1].t : int.MaxValue;
            return row
                .words.Select(word =>
                {
                    int endMs = word.EndMs;
                    if (endMs == EnhancedLrc.UnknownEnd)
                        endMs = Math.Clamp(nextMs, word.StartMs, word.StartMs + LongestWordMs);
                    return word with
                    {
                        StartMs = Math.Max(0, word.StartMs - offset),
                        EndMs = Math.Max(0, endMs - offset),
                    };
                })
                .ToArray();
        }
    }
}
