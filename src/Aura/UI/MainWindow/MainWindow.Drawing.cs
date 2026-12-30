namespace Aura;

internal sealed partial class MainWindow
{
    private const float PageMargin = 34;

    private readonly Dictionary<string, Bitmap> _covers = new();
    private readonly SemaphoreSlim _coverSlots = new(6);
    private readonly Dictionary<(float, int), Font> _fonts = new();
    private readonly StringFormat[] _lineFormats = Enumerable
        .Range(0, 3)
        .Select(CreateLineFormat)
        .ToArray();
    private static readonly StringFormat TypographicFormat = StringFormat.GenericTypographic;
    private const long CoverRasterBytes = 3_000_000;

    private readonly record struct CoverRasterKey(Bitmap Cover, int Width, int Height, int Radius);

    private readonly RasterCache<CoverRasterKey> _coverRasters = new(CoverRasterBytes);
    private float _uiScale = 1;
    private float _windowWidth;
    private float _windowHeight;
    private readonly float _contentLeft = PageMargin;
    private float _contentRight;
    private float _contentWidth;
    private float _playerTop;
    private Graphics _graphics;

    private void DisposeGraphics()
    {
        ReleaseOldFrame();
        _light?.Dispose();
        _previousLight?.Dispose();
        foreach (var bitmap in _covers.Values)
            bitmap?.Dispose();
        ClearTextOutlines();
        _textRasters.Clear();
        _coverRasters.Clear();
        foreach (var font in _fonts.Values)
            font.Dispose();
    }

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

    private Font GetFont(float size, int weight)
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

    private float MeasureText(string text, float size, int weight = 0) =>
        SplitEmoji(text)
            .Sum(part =>
                _graphics
                    .MeasureString(
                        part.Text,
                        GetFont(size, part.IsEmoji ? 4 : weight),
                        PointF.Empty,
                        _lineFormats[0]
                    )
                    .Width
            );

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
    private void DrawLabel(
        string text,
        float x,
        float y,
        float width,
        float height,
        float size = 15,
        int color = InkColor,
        int weight = 0,
        int align = 0
    )
    {
        if (width <= 0 || string.IsNullOrEmpty(text))
            return;
        using var brush = new SolidBrush(ToColor(color));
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

    /// <summary>Draws text on several lines and returns their height.</summary>
    private float DrawParagraph(
        string text,
        float x,
        float y,
        float width,
        float size = 15,
        int color = MutedColor,
        int weight = 0
    )
    {
        using var brush = new SolidBrush(ToColor(color));
        var font = GetFont(size, weight);
        float height = _graphics.MeasureString(text, font, (int)width, TypographicFormat).Height;
        DrawText(text, font, brush, new RectangleF(x, y, width, height + 4), TypographicFormat);
        return height;
    }

    private void DrawIcon(string code, float x, float y, float size = 18, int color = InkColor)
    {
        if (!IconShapes.TryDraw(_graphics, code, x, y, size, ToColor(color)))
            DrawLabel(code, x - size, y - size, 2 * size, 2 * size, size, color, 3, 1);
    }

    private static GraphicsPath CreateRoundedRect(
        float x,
        float y,
        float width,
        float height,
        float radius
    )
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(width, height));
        if (d < 1)
        {
            path.AddRectangle(new RectangleF(x, y, width, height));
            return path;
        }
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void FillShape(float x, float y, float width, float height, Color color, float radius)
    {
        if (width <= 0 || height <= 0 || color.A == 0)
            return;
        using var brush = new SolidBrush(color);
        if (radius == 0)
            _graphics.FillRectangle(brush, x, y, width, height);
        else
        {
            using var path = CreateRoundedRect(x, y, width, height, radius);
            _graphics.FillPath(brush, path);
        }
    }

    private void FillRoundedRect(
        float x,
        float y,
        float width,
        float height,
        int color,
        float radius = 0
    ) => FillShape(x, y, width, height, ToColor(color), radius);

    /// <summary>White at low opacity, so that the light of the cover shows through.</summary>
    private void FillGlass(
        float x,
        float y,
        float width,
        float height,
        float opacity,
        float radius = 0
    ) =>
        FillShape(
            x,
            y,
            width,
            height,
            Color.FromArgb((int)(255 * Math.Clamp(opacity, 0, 1)), Color.White),
            radius
        );

    /// <summary>Thin line that separates rows.</summary>
    private void DrawRule(float x, float y, float width, float opacity = .12f) =>
        FillGlass(x, MathF.Round(y), width, 1, opacity);

    private void DrawPicture(
        Bitmap bitmap,
        float x,
        float y,
        float width,
        float height,
        float radius = 0
    )
    {
        var transform = _graphics.TransformElements;
        int left = (int)MathF.Round(x * transform.M11 + transform.M31);
        int top = (int)MathF.Round(y * transform.M22 + transform.M32);
        var key = new CoverRasterKey(
            bitmap,
            (int)MathF.Round((x + width) * transform.M11 + transform.M31) - left,
            (int)MathF.Round((y + height) * transform.M22 + transform.M32) - top,
            (int)MathF.Round(radius * transform.M11)
        );
        var raster = _coverRasters.Find(key);
        bool isEmpty = key.Width <= 0 || key.Height <= 0;
        if (raster == null && !isEmpty && radius > 0)
        {
            raster = new(CreateRoundedPicture(bitmap, key.Width, key.Height, key.Radius));
            if (_coverRasters.IsRepeated(key))
                _coverRasters.Add(key, raster);
            else
            {
                DrawPixels(raster, left, top);
                raster.Bitmap.Dispose();
                return;
            }
        }
        else if (raster == null && !isEmpty && _coverRasters.IsRepeated(key))
        {
            raster = new(new Bitmap(key.Width, key.Height, PixelFormat.Format32bppPArgb));
            using var graphics = Graphics.FromImage(raster.Bitmap);
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            ScalePicture(graphics, bitmap, 0, 0, key.Width, key.Height);
            _coverRasters.Add(key, raster);
        }
        if (raster != null)
            DrawPixels(raster, left, top);
        else
            ScalePicture(_graphics, bitmap, x, y, width, height);
    }

    private static void ScalePicture(
        Graphics graphics,
        Bitmap bitmap,
        float x,
        float y,
        float width,
        float height
    )
    {
        // Half a pixel more hides the soft edge that scaling leaves around the picture.
        float side = Math.Min(bitmap.Width, bitmap.Height * width / height);
        float sourceHeight = side * height / width;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(
            bitmap,
            [new PointF(x, y), new PointF(x + width, y), new PointF(x, y + height)],
            new RectangleF(
                (bitmap.Width - side) / 2,
                (bitmap.Height - sourceHeight) / 2,
                side,
                sourceHeight
            ),
            GraphicsUnit.Pixel,
            edges
        );
    }

    /// <summary>Registers a clickable area for this frame. Returns whether the pointer is over it.</summary>
    private bool AddHitArea(float x, float y, float width, float height, Action action)
    {
        var rect = new RectangleF(x, y, width, height);
        if (_viewport is RectangleF viewport)
        {
            rect.Intersect(viewport);
            if (rect.Width < 1 || rect.Height < 1)
                rect = HiddenArea;
        }
        _hitAreas.Add((rect, action));
        return rect.Contains(_pointer);
    }

    /// <summary>Whether the last area is the one chosen with the keyboard.</summary>
    private bool IsLastAreaFocused => _focusedHitArea == _hitAreas.Count - 1;
}
