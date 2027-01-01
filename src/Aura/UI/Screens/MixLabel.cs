namespace Aura;

/// <summary>The small "Mix" before the artist or the author of a playlist that Spotify mixes.</summary>
internal sealed class MixLabel(MainWindow window) : AppScreen(window)
{
    /// <param name="middle">The centre of the line of text that follows.</param>
    /// <param name="size">The size of that text.</param>
    /// <returns>How much room it took, with its margin.</returns>
    internal float Draw(float x, float middle, float size)
    {
        string text = Translate("Mix");
        float textSize = size * .8f;
        float height = size * 1.3f;
        float width = Canvas.MeasureText(text, textSize, 1) + size * .9f;
        float top = middle - height / 2;
        Canvas.FillGlass(x, top, width, height, .16f, height / 2);
        Canvas.DrawLabel(text, x, top, width, height, textSize, InkColor, 1, 1);
        if (new RectangleF(x, top, width, height).Contains(Widgets.Pointer))
            Widgets.SetTooltip(
                Translate("Spotify mixes the songs of this playlist"),
                x + width / 2,
                middle
            );
        return width + size * .6f;
    }
}
