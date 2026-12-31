namespace Aura;

/// <summary>The look of a row, the same in the palette of the window and over the other apps.</summary>
internal static class PaletteRow
{
    internal const float Height = 44;
    internal const float IconLeft = 23;
    internal const float TextLeft = 50;
    private const float PictureSize = 30;
    private const float RightMargin = 14;

    /// <param name="rightRoom">Space at the end of the row for something else.</param>
    internal static void Draw(
        Canvas canvas,
        CoverStore covers,
        PaletteEntry entry,
        float x,
        float y,
        float width,
        bool isSelected,
        float rightRoom = 0
    )
    {
        if (isSelected)
            canvas.FillGlass(x, y + 1, width, Height - 2, .1f, ControlRadius);
        width -= rightRoom;
        float middle = y + Height / 2;
        float iconX = x + IconLeft;
        int iconColor = isSelected ? InkColor : MutedColor;
        if (!string.IsNullOrEmpty(entry.Cover))
            covers.Draw(
                entry.Cover,
                iconX - PictureSize / 2,
                middle - PictureSize / 2,
                PictureSize,
                entry.Icon,
                canvas
            );
        else if (entry.Icon == Icons.Settings)
            DrawGear(canvas.Graphics, iconX, middle, 18, ToColor(iconColor), 0);
        else
            canvas.DrawIcon(entry.Icon, iconX, middle, 17, iconColor);
        float detailWidth =
            entry.Keys != ""
                ? canvas.MeasureKeys(entry.Keys)
                : Math.Min(width * .36f, canvas.MeasureText(entry.Detail, 13) + 4);
        float nameWidth = width - TextLeft - detailWidth - 2 * RightMargin;
        canvas.DrawLabel(entry.Name, x + TextLeft, y, nameWidth, Height, 15, InkColor, 1);
        if (entry.Keys != "")
        {
            canvas.DrawKeys(entry.Keys, x + width - RightMargin, middle);
            return;
        }
        canvas.DrawLabel(
            entry.Detail,
            x + width - detailWidth - RightMargin,
            y,
            detailWidth,
            Height,
            13,
            MutedColor,
            0,
            2
        );
    }
}
