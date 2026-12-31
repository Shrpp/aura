using System.Xml;
using System.Xml.Linq;

namespace Aura;

/// <summary>Reads lyrics in TTML, with a paragraph for each line and a span for each word.</summary>
internal static class TtmlLyrics
{
    private static readonly XNamespace Metadata = "http://www.w3.org/ns/ttml#metadata";

    internal static Lyrics Parse(string file)
    {
        // The file comes from the Internet, so it may not define entities or read other files.
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        using var reader = XmlReader.Create(new StringReader(file), settings);
        var lines = XDocument
            .Load(reader, LoadOptions.PreserveWhitespace)
            .Descendants()
            .Where(element => element.Name.LocalName == "p")
            .Select(ReadLine)
            .Where(line => line.Text.Length > 0 && line.StartMs >= 0)
            .OrderBy(line => line.StartMs)
            .ToArray();
        return new()
        {
            Lines = lines.Select(line => line.Text).ToArray(),
            Times = lines.Select(line => line.StartMs).ToArray(),
            Words = lines.Select(line => line.Words).ToArray(),
        };
    }

    private static (string Text, int StartMs, LyricWord[] Words) ReadLine(XElement paragraph)
    {
        var words = new List<LyricWord>();
        var text = new StringBuilder();
        bool isTimed = true;
        foreach (var node in paragraph.Nodes())
        {
            if (node is XElement span)
            {
                // Translations, pronunciations and background voices are not part of the line.
                if (span.Attribute(Metadata + "role") != null)
                    continue;
                int startMs = ReadTime(span, "begin");
                int endMs = ReadTime(span, "end");
                isTimed &= startMs >= 0 && endMs >= startMs;
                words.Add(new(span.Value, startMs, endMs));
                text.Append(span.Value);
            }
            else if (node is XText gap && !gap.Value.Contains('\n'))
            {
                // The space between two words goes with the first one.
                text.Append(gap.Value);
                if (words.Count > 0)
                    words[^1] = words[^1] with { Text = words[^1].Text + gap.Value };
                else if (!string.IsNullOrWhiteSpace(gap.Value))
                    isTimed = false;
            }
        }
        return (
            text.ToString().Trim(),
            ReadTime(paragraph, "begin"),
            isTimed ? words.ToArray() : []
        );
    }

    /// <summary>Accepts "1:02.345", "00:01:02.345" and "62.345s". Anything else is -1.</summary>
    private static int ReadTime(XElement element, string name)
    {
        string value = element.Attribute(name)?.Value.TrimEnd('s') ?? "";
        double seconds = 0;
        foreach (string part in value.Split(':'))
        {
            if (
                !double.TryParse(
                    part,
                    NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,
                    out double number
                )
            )
                return -1;
            seconds = seconds * 60 + number;
        }
        return seconds < 86400 ? (int)Math.Round(seconds * 1000) : -1;
    }
}
