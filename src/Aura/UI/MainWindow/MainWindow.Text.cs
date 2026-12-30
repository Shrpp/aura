using System.Drawing.Drawing2D;
using System.Numerics;

namespace Aura;

/// <summary>
/// Draws text from the outline of its letters. GDI+ places its own letters on whole pixels, which
/// leaves some strokes bright and others dim. Outlines keep every stroke even.
/// </summary>
internal sealed partial class MainWindow
{
    private const int TextOutlineLimit = 150;
    private const long TextRasterBytes = 2_000_000;

    // Moving titles advance less than a pixel per frame.
    private const int StepsPerPixel = 4;

    private readonly Dictionary<TextOutlineKey, GraphicsPath> _textOutlines = new();
    private readonly RasterCache<TextRasterKey> _textRasters = new(TextRasterBytes);

    private readonly record struct TextOutlineKey(
        string Text,
        Font Font,
        StringFormat Format,
        float Width,
        float Height
    );

    private readonly record struct TextRasterKey(
        TextOutlineKey Outline,
        int Color,
        float Scale,
        int Step
    );

    /// <param name="area">Without a size, the text starts at its corner and is not trimmed.</param>
    /// <param name="format">Kept as a key, so it must live as long as the window.</param>
    private void DrawText(
        string text,
        Font font,
        SolidBrush brush,
        RectangleF area,
        StringFormat format
    )
    {
        var transform = _graphics.TransformElements;
        float scale = transform.M11;
        float left = area.X * scale + transform.M31;
        float top = area.Y * scale + transform.M32;
        // Letters stand on a whole pixel, which keeps their base sharp.
        float baseline = GetBaseline(font, area.Height, format) * scale;
        top = MathF.Round(top + baseline) - baseline;
        left = MathF.Round(left * StepsPerPixel) / StepsPerPixel;
        int pixelX = (int)MathF.Floor(left);
        int pixelY = (int)MathF.Round(top + baseline);

        var outlineKey = new TextOutlineKey(text, font, format, area.Width, area.Height);
        var key = new TextRasterKey(
            outlineKey,
            brush.Color.ToArgb(),
            scale,
            (int)((left - pixelX) * StepsPerPixel)
        );
        var raster = _textRasters.Find(key);
        if (raster == null && _textRasters.IsRepeated(key))
            raster = RasterizeText(key, brush, left - pixelX, -baseline);
        if (raster != null)
        {
            DrawPixels(raster, pixelX, pixelY);
            return;
        }
        FillOutline(
            _graphics,
            GetOutline(outlineKey),
            brush,
            Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(left, top)
        );
    }

    /// <summary>Copies a picture to exact pixels, without scaling it.</summary>
    private void DrawPixels(Raster raster, int x, int y)
    {
        var bitmap = raster.Bitmap;
        var transform = _graphics.TransformElements;
        var interpolation = _graphics.InterpolationMode;
        _graphics.ResetTransform();
        _graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        _graphics.DrawImage(bitmap, x + raster.X, y + raster.Y, bitmap.Width, bitmap.Height);
        _graphics.InterpolationMode = interpolation;
        _graphics.TransformElements = transform;
    }

    /// <summary>Null when the text has nothing to draw, such as a space.</summary>
    private Raster RasterizeText(TextRasterKey key, Brush brush, float left, float top)
    {
        var outline = GetOutline(key.Outline);
        var bounds = outline.GetBounds();
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return null;
        var offset = new Point(
            (int)MathF.Floor(left + bounds.X * key.Scale) - 1,
            (int)MathF.Floor(top + bounds.Y * key.Scale) - 1
        );
        var bitmap = new Bitmap(
            (int)MathF.Ceiling(left + bounds.Right * key.Scale) + 1 - offset.X,
            (int)MathF.Ceiling(top + bounds.Bottom * key.Scale) + 1 - offset.Y,
            PixelFormat.Format32bppPArgb
        );
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            FillOutline(
                graphics,
                outline,
                brush,
                Matrix3x2.CreateScale(key.Scale)
                    * Matrix3x2.CreateTranslation(left - offset.X, top - offset.Y)
            );
        }
        var raster = new Raster(bitmap, offset.X, offset.Y);
        _textRasters.Add(key, raster);
        // The picture replaces the outline, which would only take memory.
        _textOutlines.Remove(key.Outline);
        outline.Dispose();
        return raster;
    }

    private GraphicsPath GetOutline(TextOutlineKey key)
    {
        if (_textOutlines.TryGetValue(key, out var outline))
            return outline;
        if (_textOutlines.Count >= TextOutlineLimit)
            ClearTextOutlines();
        outline = new GraphicsPath(FillMode.Winding);
        outline.AddString(
            key.Text,
            key.Font.FontFamily,
            (int)key.Font.Style,
            key.Font.Size,
            new RectangleF(0, 0, key.Width, key.Height),
            key.Format
        );
        return _textOutlines[key] = outline;
    }

    private static void FillOutline(
        Graphics graphics,
        GraphicsPath outline,
        Brush brush,
        Matrix3x2 position
    )
    {
        // Restoring these two values by hand is faster than saving the whole state per label.
        var transform = graphics.TransformElements;
        var offsetMode = graphics.PixelOffsetMode;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.TransformElements = position;
        graphics.FillPath(brush, outline);
        graphics.TransformElements = transform;
        graphics.PixelOffsetMode = offsetMode;
    }

    /// <summary>Distance from the top of the area to the line where the letters stand.</summary>
    private static float GetBaseline(Font font, float height, StringFormat format)
    {
        var family = font.FontFamily;
        float unit = font.Size / family.GetEmHeight(font.Style);
        float baseline = family.GetCellAscent(font.Style) * unit;
        return format.LineAlignment == StringAlignment.Center
            ? baseline + (height - family.GetLineSpacing(font.Style) * unit) / 2
            : baseline;
    }

    private void ClearTextOutlines()
    {
        foreach (var outline in _textOutlines.Values)
            outline.Dispose();
        _textOutlines.Clear();
    }
}
