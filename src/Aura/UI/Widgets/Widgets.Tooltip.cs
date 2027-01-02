namespace Aura;

/// <summary>The small text that explains what is under the pointer.</summary>
internal sealed partial class Widgets
{
    internal float _tooltipX;
    internal float _tooltipY;

    internal string TooltipText { get; set; } = "";

    internal void SetTooltip(string text, float x, float y)
    {
        TooltipText = text;
        _tooltipX = x;
        _tooltipY = y;
    }

    internal void DrawTooltip()
    {
        if (TooltipText == "" || IsDragging || NowMs - _hoverChangedAt < 380 || FocusedArea >= 0)
            return;
        const float lineHeight = 18;
        string[] lines = TooltipText.Split('\n');
        float width = lines.Max(line => canvas.MeasureText(line, 13)) + 22;
        float height = 10 + lineHeight * lines.Length;
        float x = Math.Clamp(_tooltipX - width / 2, 8, Math.Max(8, Width - width - 8));
        float y = _tooltipY < 80 ? _tooltipY + 24 : _tooltipY - 24 - height;
        canvas.FillRoundedRect(x, y, width, height, Shade(0x2b2b2b), 8);
        for (int i = 0; i < lines.Length; i++)
            canvas.DrawLabel(
                lines[i],
                x,
                y + 5 + lineHeight * i,
                width,
                lineHeight,
                13,
                InkColor,
                0,
                1
            );
    }
}
