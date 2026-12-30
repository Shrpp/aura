namespace Aura;

/// <summary>
/// The corners that every page shares. A larger piece has a larger radius, and a piece inside
/// another one has the radius of the outer one minus the space between both.
/// </summary>
internal static class Shapes
{
    internal const float ControlRadius = 10;
    internal const float ToastRadius = 14;
    internal const float PanelRadius = 18;

    internal static float GetCoverRadius(float size) => Math.Clamp(size * .08f, 6, 14);

    internal static GraphicsPath CreateRoundedRect(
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

    internal static void ScalePicture(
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

    /// <summary>
    /// Scales a picture and cuts its corners. The thin line of ink keeps the edge of a cover
    /// visible when it has the colour of the background.
    /// </summary>
    internal static Bitmap CreateRoundedPicture(Bitmap bitmap, int width, int height, float radius)
    {
        using var square = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(square))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            ScalePicture(graphics, bitmap, 0, 0, width, height);
        }
        var rounded = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(rounded))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            // Without this the brush starts half a pixel away and blurs the picture.
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var brush = new TextureBrush(square);
            using var path = CreateRoundedRect(0, 0, width, height, radius);
            graphics.FillPath(brush, path);
            using var edge = CreateRoundedRect(.5f, .5f, width - 1, height - 1, radius - .5f);
            using var pen = new Pen(GetClearInk(.1f));
            graphics.DrawPath(pen, edge);
        }
        return rounded;
    }
}
