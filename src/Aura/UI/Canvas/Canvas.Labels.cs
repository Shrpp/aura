namespace Aura;

/// <summary>Fonts, lines of text and paragraphs.</summary>
internal sealed partial class Canvas
{
    private readonly Dictionary<(float, int), Font> _fonts = new();
    private readonly StringFormat[] _lineFormats = Enumerable
        .Range(0, 3)
        .Select(CreateLineFormat)
        .ToArray();
    internal static readonly StringFormat TypographicFormat = StringFormat.GenericTypographic;

    // The default format adds a margin that would leave large titles out of line.
    private static StringFormat CreateLineFormat(int align) =>
        new(StringFormat.GenericTypographic)
        {
            LineAlignment = StringAlignment.Center,
            Alignment = (StringAlignment)align,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags =
                StringFormatFlags.NoWrap
                | StringFormatFlags.NoClip
                | StringFormatFlags.MeasureTrailingSpaces,
        };

    internal Font GetFont(float size, int weight)
    {
        if (!_fonts.TryGetValue((size, weight), out var font))
        {
            font = weight switch
            {
                4 => new Font("Segoe UI Emoji", size, GraphicsUnit.Pixel),
                3 => new Font("Segoe Fluent Icons", size, GraphicsUnit.Pixel),
                2 => new Font(Typeface.Bold, size, FontStyle.Bold, GraphicsUnit.Pixel),
                1 => new Font(Typeface.SemiBold, size, FontStyle.Regular, GraphicsUnit.Pixel),
                _ => new Font(Typeface.Regular, size, FontStyle.Regular, GraphicsUnit.Pixel),
            };
            _fonts[(size, weight)] = font;
        }
        return font;
    }

    internal float MeasureText(string text, float size, int weight = 0) =>
        SplitEmoji(text)
            .Sum(part =>
                Graphics
                    .MeasureString(
                        part.Text,
                        GetFont(size, part.IsEmoji ? 4 : weight),
                        PointF.Empty,
                        _lineFormats[0]
                    )
                    .Width
            );

    internal float MeasureParagraph(string text, float width, float size, int weight = 0) =>
        Graphics.MeasureString(text, GetFont(size, weight), (int)width, TypographicFormat).Height;

    /// <summary>Separates emoji, which need their own font to be visible.</summary>
    internal static IEnumerable<(string Text, bool IsEmoji)> SplitEmoji(string text)
    {
        int start = 0;
        bool isEmoji = false;
        for (int i = 0; i < text.Length; i++)
        {
            char letter = text[i];
            bool joins = letter is '\u200d' or '\ufe0f';
            bool next =
                char.IsSurrogate(letter)
                || letter is >= '\u2600' and <= '\u27bf'
                || joins && isEmoji;
            if (next == isEmoji)
                continue;
            if (i > start)
                yield return (text[start..i], isEmoji);
            start = i;
            isEmoji = next;
        }
        if (start < text.Length)
            yield return (text[start..], isEmoji);
    }

    /// <summary>Draws one line of text, trimmed with an ellipsis when it does not fit.</summary>
    /// <param name="weight">0 regular, 1 semibold, 2 bold, 3 icon font.</param>
    /// <param name="align">0 left, 1 centre, 2 right.</param>
    internal void DrawLabel(
        string text,
        float x,
        float y,
        float width,
        float height,
        float size = 15,
        int? color = null,
        int weight = 0,
        int align = 0
    )
    {
        if (width <= 0 || string.IsNullOrEmpty(text))
            return;
        using var brush = new SolidBrush(ToColor(color ?? InkColor));
        if (weight == 3 || !SplitEmoji(text).Any(part => part.IsEmoji))
        {
            DrawText(
                text,
                GetFont(size, weight),
                brush,
                new RectangleF(x, y, width, height),
                _lineFormats[align]
            );
            return;
        }
        float spare = width - MeasureText(text, size, weight);
        float left = x + (spare <= 0 ? 0 : spare * align / 2);
        foreach (var (part, isEmoji) in SplitEmoji(text))
        {
            float room = x + width - left;
            if (room < size * .6f)
                break;
            DrawText(
                part,
                GetFont(size, isEmoji ? 4 : weight),
                brush,
                new RectangleF(left, y, room + 1, height),
                _lineFormats[0]
            );
            left += MeasureText(part, size, weight);
        }
    }

    /// <summary>A large text that gets smaller in the languages where it would be cut.</summary>
    internal void DrawTitle(string text, float x, float y, float width, float height, float size)
    {
        while (size > 20 && MeasureText(text, size, 2) > width)
            size -= 2;
        DrawLabel(text, x, y, width + 4, height, size, InkColor, 2);
    }

    /// <summary>Draws text on several lines and returns their height.</summary>
    internal float DrawParagraph(
        string text,
        float x,
        float y,
        float width,
        float size = 15,
        int? color = null,
        int weight = 0
    )
    {
        using var brush = new SolidBrush(ToColor(color ?? MutedColor));
        var font = GetFont(size, weight);
        float height = Graphics.MeasureString(text, font, (int)width, TypographicFormat).Height;
        DrawText(text, font, brush, new RectangleF(x, y, width, height + 4), TypographicFormat);
        return height;
    }
}
