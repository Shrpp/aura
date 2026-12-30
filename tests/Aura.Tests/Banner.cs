namespace Aura;

/// <summary>Draws the banner of the README with the same code that draws the app.</summary>
internal static class Banner
{
    private const int Width = 1600;
    private const int Height = 480;
    private const int IconSize = 208;
    private const int LetterHeight = 124;
    private const int Gap = 64;

    internal static void Save(string file)
    {
        using var banner = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(banner);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using var panel = CreatePanel(48);
        using (var background = new SolidBrush(Color.FromArgb(10, 10, 12)))
            graphics.FillPath(background, panel);

        // The name is measured on a drawing that nobody sees.
        float nameWidth;
        using (var scratch = new Bitmap(1, 1))
        using (var measuring = Graphics.FromImage(scratch))
            nameWidth = Artwork.DrawWordmark(measuring, 0, 0, LetterHeight, Color.White);

        float left = (Width - IconSize - Gap - nameWidth) / 2;
        graphics.SetClip(panel);
        DrawLight(graphics, left + IconSize / 2f, Height / 2f);
        graphics.ResetClip();
        using (var icon = Artwork.CreateIcon(IconSize))
            graphics.DrawImage(icon, left, (Height - IconSize) / 2f, IconSize, IconSize);
        Artwork.DrawWordmark(
            graphics,
            left + IconSize + Gap,
            (Height - LetterHeight) / 2f,
            LetterHeight,
            Color.White
        );
        banner.Save(file, ImageFormat.Png);
    }

    /// <summary>Light in the colours of Aura that fades before the edges.</summary>
    private static void DrawLight(Graphics graphics, float centerX, float centerY)
    {
        const float radiusX = 1150;
        const float radiusY = 430;
        using var shape = new GraphicsPath();
        shape.AddEllipse(centerX - radiusX, centerY - radiusY, 2 * radiusX, 2 * radiusY);
        using var light = new PathGradientBrush(shape)
        {
            InterpolationColors = new ColorBlend
            {
                Colors =
                [
                    Color.FromArgb(0, Artwork.ToColor(0x8b5cff)),
                    Color.FromArgb(34, Artwork.ToColor(0x8b5cff)),
                    Color.FromArgb(88, Artwork.ToColor(0xff4f7b)),
                ],
                Positions = [0, .5f, 1],
            },
        };
        graphics.FillPath(light, shape);
    }

    private static GraphicsPath CreatePanel(int corner)
    {
        var path = new GraphicsPath();
        path.AddArc(0, 0, corner, corner, 180, 90);
        path.AddArc(Width - corner, 0, corner, corner, 270, 90);
        path.AddArc(Width - corner, Height - corner, corner, corner, 0, 90);
        path.AddArc(0, Height - corner, corner, corner, 90, 90);
        path.CloseFigure();
        return path;
    }
}
