namespace Aura;

/// <summary>
/// The mark of Aura: a halo and a bar that together read as an "a". The other icons
/// of Aura are made of the same two pieces.
/// </summary>
static class Artwork
{
    private static readonly int[] IconSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    public static Color ToColor(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);

    /// <summary>Draws the mark in the colours of the icon.</summary>
    public static void DrawLogo(Graphics graphics, float x, float y, float size)
    {
        var area = new RectangleF(x, y, size, size);
        using var halo = CreateHaloBrush(area);
        DrawLogo(graphics, area, halo, Color.White);
    }

    /// <summary>Draws the mark in a single colour, to go with text.</summary>
    public static void DrawLogo(Graphics graphics, float x, float y, float size, Color color)
    {
        using var brush = new SolidBrush(color);
        DrawLogo(graphics, new RectangleF(x, y, size, size), brush, color);
    }

    /// <summary>
    /// The name of the app. The four letters share one height, one thickness and the pieces of
    /// the mark: "u" and "r" are cut from the same halo and bar as both letters "a".
    /// </summary>
    /// <returns>The width of the name.</returns>
    public static float DrawWordmark(Graphics graphics, float x, float y, float height, Color color)
    {
        const float barToBar = .27f;
        const float armToHalo = .09f;
        const float markWidth = 1.07f;
        const float uWidth = .88f;
        // Degrees of halo that make the arm of the "r".
        const float armSweep = 118;
        float thickness = height * .225f;
        float half = thickness / 2;
        float left = x;
        using var brush = new SolidBrush(color);
        using var pen = new Pen(color, thickness);

        void DrawMark()
        {
            float width = height * markWidth;
            DrawLogo(graphics, new RectangleF(left, y, width, height), brush, color);
            left += width;
        }

        DrawMark();
        left += height * barToBar;

        // "u": a bar that turns at the bottom and climbs to the bar on the right.
        float bowl = height * uWidth - thickness;
        using (var letter = new GraphicsPath())
        {
            letter.AddLine(left + half, y, left + half, y + height - half - bowl / 2);
            letter.AddArc(left + half, y + height - half - bowl, bowl, bowl, 180, -180);
            graphics.DrawPath(pen, letter);
        }
        graphics.FillRectangle(brush, left + bowl, y, thickness, height);
        left += height * (uWidth + barToBar);

        // "r": the bar and the first stretch of the halo.
        float halo = height - thickness;
        graphics.FillRectangle(brush, left, y, thickness, height);
        graphics.DrawArc(pen, left + half, y + half, halo, halo, 180, armSweep);
        float armEnd = halo / 2 * (1 + MathF.Cos((180 + armSweep) * MathF.PI / 180));
        left += half + armEnd + half + height * armToHalo;

        DrawMark();
        return left - x;
    }

    /// <summary>From coral to violet, the colours of Aura.</summary>
    internal static LinearGradientBrush CreateHaloBrush(RectangleF area) =>
        new(
            RectangleF.Inflate(area, area.Width * .19f, area.Height * .19f),
            Color.Black,
            Color.Black,
            LinearGradientMode.ForwardDiagonal
        )
        {
            InterpolationColors = new ColorBlend
            {
                Colors = [ToColor(0xff8a5c), ToColor(0xff4f7b), ToColor(0x8b5cff)],
                Positions = [0, .5f, 1],
            },
        };

    /// <summary>A halo with eight bars around it. It turns as the pointer arrives.</summary>
    public static void DrawGear(
        Graphics graphics,
        float centerX,
        float centerY,
        float size,
        Color color,
        float turn
    )
    {
        const int teeth = 8;
        float radius = size / 2;
        float ringRadius = radius * .56f;
        var state = graphics.Save();
        graphics.TranslateTransform(centerX, centerY);
        graphics.RotateTransform(turn * 360 / teeth);
        using var pen = new Pen(color, radius * .36f);
        graphics.DrawEllipse(pen, -ringRadius, -ringRadius, 2 * ringRadius, 2 * ringRadius);
        using var brush = new SolidBrush(color);
        float width = radius * .34f;
        for (int i = 0; i < teeth; i++)
        {
            graphics.FillRectangle(brush, -width / 2, -radius, width, radius * .36f);
            graphics.RotateTransform(360f / teeth);
        }
        graphics.Restore(state);
    }

    /// <summary>A record made of the halo, with the bar as its arm.</summary>
    public static void DrawRecord(
        Graphics graphics,
        float centerX,
        float centerY,
        float size,
        Color color
    )
    {
        float radius = size * .36f;
        // The record leaves room for the arm on the right.
        float x = centerX - size * .1f;
        float y = centerY + size * .06f;
        using var brush = new SolidBrush(color);
        using var ring = new Pen(color, size * .15f);
        graphics.DrawEllipse(ring, x - radius, y - radius, 2 * radius, 2 * radius);
        float hole = size * .1f;
        graphics.FillEllipse(brush, x - hole, y - hole, 2 * hole, 2 * hole);
        using var arm = new Pen(color, size * .13f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        graphics.DrawLines(
            arm,
            [
                new PointF(centerX + size * .46f, centerY - size * .46f),
                new PointF(centerX + size * .46f, centerY + size * .12f),
                new PointF(centerX + size * .3f, centerY + size * .34f),
            ]
        );
    }

    private static void DrawLogo(
        Graphics graphics,
        RectangleF area,
        Brush halo,
        Color bar,
        bool snapsToPixels = false
    )
    {
        // The halo is as tall as the bar, and the bar covers its right edge.
        float height = area.Height;
        float thickness = height * .225f;
        float left = area.X + (area.Width - height * 1.07f) / 2;
        float barX = left + height * 1.07f - thickness;
        float barWidth = thickness;
        if (snapsToPixels)
        {
            // In a tiny icon, a bar between two pixels would look blurred.
            barX = MathF.Round(barX);
            barWidth = MathF.Round(barWidth);
        }
        using var pen = new Pen(halo, thickness);
        graphics.DrawEllipse(
            pen,
            left + thickness / 2,
            area.Y + thickness / 2,
            height - thickness,
            height - thickness
        );
        using var brush = new SolidBrush(bar);
        graphics.FillRectangle(brush, barX, area.Y, barWidth, height);
    }

    internal static Bitmap CreateIcon(int size)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using (var tile = CreateTile(size))
            graphics.FillPath(Brushes.Black, tile);
        // Small icons need a larger mark and no glow to stay readable.
        bool isSmall = size <= 32;
        float mark = MathF.Round(size * (isSmall ? .625f : .52f));
        // The same margin on both sides needs an even difference.
        mark += (size - mark) % 2;
        var area = new RectangleF((size - mark) / 2, (size - mark) / 2, mark, mark);
        using var halo = CreateHaloBrush(area);
        if (!isSmall)
            DrawGlow(graphics, area);
        DrawLogo(graphics, area, halo, Color.White, isSmall);
        return bitmap;
    }

    private static GraphicsPath CreateTile(int size)
    {
        float corner = size * .44f;
        var path = new GraphicsPath();
        path.AddArc(0, 0, corner, corner, 180, 90);
        path.AddArc(size - corner, 0, corner, corner, 270, 90);
        path.AddArc(size - corner, size - corner, corner, corner, 0, 90);
        path.AddArc(0, size - corner, corner, corner, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Soft light around the halo, made of many faint rings.</summary>
    private static void DrawGlow(Graphics graphics, RectangleF area)
    {
        const int rings = 26;
        using var pen = new Pen(Color.FromArgb(5, ToColor(0xff5f86)));
        var ring = RectangleF.Inflate(area, -area.Width * .11f, -area.Height * .11f);
        ring.Offset(-area.Width * .035f, 0);
        for (int i = 1; i <= rings; i++)
        {
            float distance = (float)i / rings;
            pen.Width = area.Width * (.22f + .85f * distance * distance);
            graphics.DrawEllipse(pen, ring);
        }
    }

    /// <summary>Writes one picture per size, so that Windows never has to scale the icon.</summary>
    public static void WriteIcon(string file)
    {
        const int headerBytes = 6;
        const int entryBytes = 16;
        var pictures = IconSizes.Select(EncodeIcon).ToArray();
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)pictures.Length);
        int offset = headerBytes + entryBytes * pictures.Length;
        for (int i = 0; i < pictures.Length; i++)
        {
            // The format stores 256 as zero.
            byte side = (byte)(IconSizes[i] % 256);
            writer.Write([side, side, 0, 0, 1, 0, 32, 0]);
            writer.Write(pictures[i].Length);
            writer.Write(offset);
            offset += pictures[i].Length;
        }
        foreach (byte[] picture in pictures)
            writer.Write(picture);
    }

    private static byte[] EncodeIcon(int size)
    {
        using var bitmap = CreateIcon(size);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
