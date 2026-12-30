namespace Aura;

/// <summary>Surfaces, icons and pictures.</summary>
internal sealed partial class Canvas
{
    private const long CoverRasterBytes = 3_000_000;

    private readonly record struct CoverRasterKey(Bitmap Cover, int Width, int Height, int Radius);

    private readonly RasterCache<CoverRasterKey> _coverRasters = new(CoverRasterBytes);

    internal void FillShape(float x, float y, float width, float height, Color color, float radius)
    {
        if (width <= 0 || height <= 0 || color.A == 0)
            return;
        using var brush = new SolidBrush(color);
        if (radius == 0)
            Graphics.FillRectangle(brush, x, y, width, height);
        else
        {
            using var path = CreateRoundedRect(x, y, width, height, radius);
            Graphics.FillPath(brush, path);
        }
    }

    internal void FillRoundedRect(
        float x,
        float y,
        float width,
        float height,
        int color,
        float radius = 0
    ) => FillShape(x, y, width, height, ToColor(color), radius);

    /// <summary>Ink at low opacity, so that the light of the cover shows through.</summary>
    internal void FillGlass(
        float x,
        float y,
        float width,
        float height,
        float opacity,
        float radius = 0
    ) => FillShape(x, y, width, height, GetClearInk(opacity), radius);

    /// <summary>Thin line that separates rows.</summary>
    internal void DrawRule(float x, float y, float width, float opacity = .12f) =>
        FillGlass(x, MathF.Round(y), width, 1, opacity);

    internal void DrawOutline(
        float x,
        float y,
        float width,
        float height,
        float opacity,
        float radius
    )
    {
        using var path = CreateRoundedRect(x + .5f, y + .5f, width - 1, height - 1, radius);
        using var pen = new Pen(GetClearInk(opacity));
        Graphics.DrawPath(pen, path);
    }

    internal void DrawIcon(string code, float x, float y, float size = 18, int? color = null)
    {
        int ink = color ?? InkColor;
        if (!IconShapes.TryDraw(Graphics, code, x, y, size, ToColor(ink)))
            DrawLabel(code, x - size, y - size, 2 * size, 2 * size, size, ink, 3, 1);
    }

    internal void DrawPlayPauseIcon(float x, float y, bool pause, int color, float scale = 1)
    {
        if (pause)
        {
            FillRoundedRect(
                x - 6 * scale,
                y - 8 * scale,
                4 * scale,
                16 * scale,
                color,
                1.2f * scale
            );
            FillRoundedRect(
                x + 2 * scale,
                y - 8 * scale,
                4 * scale,
                16 * scale,
                color,
                1.2f * scale
            );
            return;
        }
        using var brush = new SolidBrush(ToColor(color));
        // The line around the triangle rounds its corners.
        using var pen = new Pen(brush, 2.4f * scale) { LineJoin = LineJoin.Round };
        PointF[] triangle =
        [
            new(x - 3.8f * scale, y - 6.6f * scale),
            new(x + 7.2f * scale, y),
            new(x - 3.8f * scale, y + 6.6f * scale),
        ];
        Graphics.FillPolygon(brush, triangle);
        Graphics.DrawPolygon(pen, triangle);
    }

    /// <summary>Circle of ink that plays a whole list from its cover.</summary>
    internal void DrawRoundPlayButton(float x, float y, float size)
    {
        FillRoundedRect(x, y, size, size, InkColor, size / 2);
        DrawPlayPauseIcon(x + size / 2, y + size / 2, false, BackgroundColor, .85f);
    }

    internal void DrawPicture(
        Bitmap bitmap,
        float x,
        float y,
        float width,
        float height,
        float radius = 0
    )
    {
        var transform = Graphics.TransformElements;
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
            ScalePicture(Graphics, bitmap, x, y, width, height);
    }

    /// <summary>Copies a picture to exact pixels, without scaling it.</summary>
    private void DrawPixels(Raster raster, int x, int y)
    {
        var bitmap = raster.Bitmap;
        var transform = Graphics.TransformElements;
        var interpolation = Graphics.InterpolationMode;
        Graphics.ResetTransform();
        Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        Graphics.DrawImage(bitmap, x + raster.X, y + raster.Y, bitmap.Width, bitmap.Height);
        Graphics.InterpolationMode = interpolation;
        Graphics.TransformElements = transform;
    }
}
