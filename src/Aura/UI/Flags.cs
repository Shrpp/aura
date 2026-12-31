using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>
/// The flags of the languages, drawn by Aura. Windows shows letters instead of the flags of its
/// emoji. They have no coats of arms, which cannot be seen at this size.
/// </summary>
internal static class Flags
{
    private const int Width = 96;
    private const int Height = 64;

    private static readonly Dictionary<string, Bitmap> _drawn = [];

    /// <param name="language">A code of <see cref="Language.Languages"/>.</param>
    internal static Bitmap Get(string language)
    {
        if (_drawn.TryGetValue(language, out var flag))
            return flag;
        flag = new(Width, Height);
        using var graphics = Graphics.FromImage(flag);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Draw(graphics, language);
        return _drawn[language] = flag;
    }

    private static void Draw(Graphics graphics, string language)
    {
        switch (language)
        {
            case "en":
                DrawUnionJack(graphics);
                break;
            case "es":
                Fill(graphics, 0xaa151b, 0, 0, Width, Height);
                Fill(graphics, 0xf1bf00, 0, Height / 4, Width, Height / 2);
                break;
            // The texts are in the Portuguese of Brazil.
            case "pt":
                DrawBrazil(graphics);
                break;
            case "fr":
                DrawColumns(graphics, 0x000091, 0xffffff, 0xe1000f);
                break;
            case "de":
                Fill(graphics, 0x000000, 0, 0, Width, Height);
                Fill(graphics, 0xdd0000, 0, Height / 3f, Width, Height);
                Fill(graphics, 0xffce00, 0, Height * 2 / 3f, Width, Height);
                break;
            case "it":
                DrawColumns(graphics, 0x008c45, 0xf4f5f0, 0xcd212a);
                break;
        }
    }

    private static void Fill(
        Graphics graphics,
        int color,
        float x,
        float y,
        float width,
        float height
    )
    {
        using var brush = new SolidBrush(ToColor(color));
        graphics.FillRectangle(brush, x, y, width, height);
    }

    private static void DrawColumns(Graphics graphics, int left, int middle, int right)
    {
        Fill(graphics, left, 0, 0, Width / 3f, Height);
        Fill(graphics, middle, Width / 3f, 0, Width / 3f, Height);
        Fill(graphics, right, Width * 2 / 3f, 0, Width / 3f, Height);
    }

    private static void DrawBrazil(Graphics graphics)
    {
        const float margin = 8;
        const float radius = 15;
        const float centerX = Width / 2f;
        const float centerY = Height / 2f;
        Fill(graphics, 0x009739, 0, 0, Width, Height);
        using var yellow = new SolidBrush(ToColor(0xfedd00));
        graphics.FillPolygon(
            yellow,
            [
                new PointF(margin, centerY),
                new PointF(centerX, margin),
                new PointF(Width - margin, centerY),
                new PointF(centerX, Height - margin),
            ]
        );
        var globe = new RectangleF(centerX - radius, centerY - radius, 2 * radius, 2 * radius);
        using var blue = new SolidBrush(ToColor(0x012169));
        graphics.FillEllipse(blue, globe);
        using var band = new Pen(Color.White, 3.5f);
        graphics.DrawArc(band, centerX - 26, centerY - 4, 46, 46, 232, 84);
    }

    private static void DrawUnionJack(Graphics graphics)
    {
        const int blue = 0x012169;
        const int red = 0xc8102e;
        const float whiteCross = Height / 3f;
        const float redCross = Height / 5f;
        const float redDiagonal = Height / 15f;
        var center = new PointF(Width / 2f, Height / 2f);
        // In turn around the flag, so that the red of each arm falls on the same side.
        PointF[] corners = [new(0, 0), new(Width, 0), new(Width, Height), new(0, Height)];
        Fill(graphics, blue, 0, 0, Width, Height);
        using var white = new Pen(Color.White, Height / 5f);
        foreach (var corner in corners)
            graphics.DrawLine(white, center, corner);
        using var thin = new Pen(ToColor(red), redDiagonal);
        foreach (var corner in corners)
        {
            float x = corner.X - center.X;
            float y = corner.Y - center.Y;
            float length = MathF.Sqrt(x * x + y * y);
            float moveX = y / length * redDiagonal / 2;
            float moveY = -x / length * redDiagonal / 2;
            graphics.DrawLine(
                thin,
                center.X + moveX,
                center.Y + moveY,
                corner.X + x + moveX,
                corner.Y + y + moveY
            );
        }
        Fill(graphics, 0xffffff, 0, center.Y - whiteCross / 2, Width, whiteCross);
        Fill(graphics, 0xffffff, center.X - whiteCross / 2, 0, whiteCross, Height);
        Fill(graphics, red, 0, center.Y - redCross / 2, Width, redCross);
        Fill(graphics, red, center.X - redCross / 2, 0, redCross, Height);
    }
}
