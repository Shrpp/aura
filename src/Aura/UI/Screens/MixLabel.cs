namespace Aura;

/// <summary>
/// Marks what Spotify mixes: two songs that cross, drawn as an infinity with the colours of
/// Spotify. It goes before the artist of a song or the author of a playlist.
/// </summary>
internal sealed class MixLabel(MainWindow window) : AppScreen(window)
{
    private const int CurvePoints = 48;

    /// <summary>Green, blue, violet, pink, orange and yellow.</summary>
    private static readonly int[] DarkColors =
    [
        0x1ed760,
        0x2fb9ff,
        0x9a6bff,
        0xf549a8,
        0xff6a3d,
        0xffc933,
    ];

    /// <summary>The same ones, dark enough to be seen on white.</summary>
    private static readonly int[] LightColors =
    [
        0x0f9f43,
        0x0a84cf,
        0x6d3fe0,
        0xd11f83,
        0xd9430f,
        0xb97d00,
    ];

    /// <summary>The ends of the curve are narrow, so their colours take more room.</summary>
    private static readonly float[] ColorPositions = [0, .32f, .5f, .66f, .8f, 1];

    /// <param name="middle">The centre of the line of text that follows.</param>
    /// <param name="size">The size of that text.</param>
    /// <returns>How much room it took, with its margin.</returns>
    internal float Draw(float x, float middle, float size, bool showsName = false)
    {
        float iconWidth = size * 1.75f;
        float width = iconWidth;
        DrawInfinity(x, middle, iconWidth, size * .8f);
        if (showsName)
        {
            string name = Translate("Mix");
            float nameX = x + iconWidth + size * .4f;
            float nameWidth = Canvas.MeasureText(name, size, 1) + 2;
            Canvas.DrawLabel(name, nameX, middle - 12, nameWidth, 24, size, InkColor, 1);
            width = nameX + nameWidth - x;
        }
        string source = Translate("We read the rhythm of what you play to spot the mix.");
        string warning = Translate("Spotify doesn't confirm it, so it isn't 100% reliable.");
        bool isHovered = Widgets.AddHitArea(x, middle - size * .8f, width, size * 1.6f, () =>
            ShowToast(source + " " + warning, 8)
        );
        if (isHovered)
            Widgets.SetTooltip(source + "\n" + warning, x + width / 2, middle);
        return width + size * (showsName ? .9f : .6f);
    }

    private void DrawInfinity(float x, float middle, float width, float height)
    {
        float thickness = height * .19f;
        float radiusX = (width - thickness) / 2;
        float radiusY = (height - thickness) / 2;
        var points = new PointF[CurvePoints];
        for (int i = 0; i < CurvePoints; i++)
        {
            double angle = 2 * Math.PI * i / CurvePoints;
            points[i] = new(
                x + width / 2 + radiusX * (float)Math.Cos(angle),
                middle + radiusY * (float)Math.Sin(2 * angle)
            );
        }
        var colors = IsLight ? LightColors : DarkColors;
        // A little wider than the drawing, because a gradient starts again at its edge.
        var area = new RectangleF(x - 1, middle - height, width + 2, height * 2);
        using var brush = new LinearGradientBrush(area, Color.Black, Color.Black, 0f)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = [.. colors.Select(ToColor)],
                Positions = ColorPositions,
            },
        };
        using var pen = new Pen(brush, thickness) { LineJoin = LineJoin.Round };
        Canvas.Graphics.DrawClosedCurve(pen, points);
    }
}
