namespace Aura;

/// <summary>Buttons, icons that can be pressed and tabs.</summary>
internal sealed partial class Widgets
{
    internal void DrawButton(
        string label,
        float x,
        float y,
        float width,
        Action action,
        bool isPrimary = true,
        float height = 40,
        bool showsPlay = false,
        int? fill = null,
        int? ink = null
    )
    {
        bool isHovered = AddHitArea(x, y, width, height, action);
        float hover = GetHoverAmount(isHovered);
        float push = GetPressAmount();
        float inset = 1.6f * push;
        x += inset;
        y += inset;
        width -= 2 * inset;
        height -= 2 * inset;
        int rest = fill ?? InkColor;
        int pointed = fill == null ? Shade(0xd4d4d4) : BlendRgb(rest, 0x000000, .17f);
        if (isPrimary)
            canvas.FillRoundedRect(
                x,
                y,
                width,
                height,
                BlendRgb(rest, pointed, hover),
                ControlRadius
            );
        else
            canvas.FillGlass(x, y, width, height, .13f + .09f * hover, ControlRadius);
        int color = ink ?? (isPrimary ? BackgroundColor : InkColor);
        if (!showsPlay)
        {
            canvas.DrawLabel(label, x + 4, y, width - 8, height, 14, color, 1, 1);
            return;
        }
        float textWidth = canvas.MeasureText(label, 14, 1);
        float left = x + (width - textWidth - 21) / 2;
        canvas.DrawPlayPauseIcon(left + 5, y + height / 2, false, color, .72f);
        canvas.DrawLabel(label, left + 21, y, textWidth + 4, height, 14, color, 1);
    }

    internal void DrawIconButton(
        string icon,
        float x,
        float y,
        Action action,
        float size = 18,
        bool isActive = false,
        float hitSize = 35
    )
    {
        bool isHovered = AddHitArea(x - hitSize / 2, y - hitSize / 2, hitSize, hitSize, action);
        if (isHovered)
            SetTooltip(describeIcon(icon), x, y);
        float hover = GetHoverAmount(isHovered);
        float centerY = y + GetPressAmount() * 1.5f;
        canvas.DrawIcon(
            icon,
            x,
            centerY,
            size,
            isActive ? getAccent() : BlendRgb(Shade(0xc4c4c4), InkColor, hover)
        );
        // Colour alone would not tell every user that the option is on.
        if (isActive)
            canvas.FillRoundedRect(x - 1.5f, y + size * .5f + 5, 3, 3, getAccent(), 1.5f);
    }

    /// <summary>Text that works as a tab or as one of several options.</summary>
    /// <returns>Where the next one goes.</returns>
    internal float DrawTab(
        string label,
        float x,
        float y,
        bool isSelected,
        Action action,
        float size = 15,
        float gap = 26
    )
    {
        float width = canvas.MeasureText(label, size, 1);
        bool isHovered = AddHitArea(x - 6, y, width + 12, 36, action);
        canvas.DrawLabel(
            label,
            x,
            y,
            width + 6,
            32,
            size,
            BlendRgb(isSelected ? InkColor : MutedColor, InkColor, GetHoverAmount(isHovered)),
            1
        );
        if (isSelected)
            canvas.FillRoundedRect(x, y + 32, width, 2, InkColor, 1);
        return x + width + gap;
    }
}
