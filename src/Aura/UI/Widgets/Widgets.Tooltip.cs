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
        float width = canvas.MeasureText(TooltipText, 13) + 22;
        float x = Math.Clamp(_tooltipX - width / 2, 8, Math.Max(8, Width - width - 8));
        float y = _tooltipY < 80 ? _tooltipY + 24 : _tooltipY - 52;
        canvas.FillRoundedRect(x, y, width, 28, Shade(0x2b2b2b), 8);
        canvas.DrawLabel(TooltipText, x, y, width, 28, 13, InkColor, 0, 1);
    }
}
