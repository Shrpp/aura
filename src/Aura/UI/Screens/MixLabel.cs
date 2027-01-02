namespace Aura;

/// <summary>
/// Marks what Spotify mixes: a hollow ring with the greens of Spotify. It goes before the artist
/// of a song or the author of a playlist.
/// </summary>
internal sealed class MixLabel(MainWindow window) : AppScreen(window)
{
    /// <summary>From the light side of the ring to the dark one.</summary>
    private static readonly int[] DarkColors = [0x8dffb5, 0x1ed760, 0x0f7f39];

    /// <summary>The same ones, dark enough to be seen on white.</summary>
    private static readonly int[] LightColors = [0x35cf6c, 0x169c46, 0x07552a];

    /// <param name="middle">The centre of the line of text that follows.</param>
    /// <param name="size">The size of that text.</param>
    /// <returns>How much room it took, with its margin.</returns>
    internal float Draw(float x, float middle, float size, bool showsName = false)
    {
        float iconWidth = size;
        float width = iconWidth;
        DrawRing(x, middle, iconWidth);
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

    private void DrawRing(float x, float middle, float size)
    {
        float thickness = size * .2f;
        var colors = IsLight ? LightColors : DarkColors;
        // A little larger than the ring, because a gradient starts again at its edge.
        var area = new RectangleF(x - 1, middle - size / 2 - 1, size + 2, size + 2);
        using var brush = new LinearGradientBrush(area, Color.Black, Color.Black, 45f)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = [.. colors.Select(ToColor)],
                Positions = [0, .5f, 1],
            },
        };
        using var pen = new Pen(brush, thickness);
        Canvas.Graphics.DrawEllipse(
            pen,
            x + thickness / 2,
            middle - size / 2 + thickness / 2,
            size - thickness,
            size - thickness
        );
    }
}
