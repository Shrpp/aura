namespace Aura;

/// <summary>Bars that the pointer drags, such as the position of the song and the volume.</summary>
internal sealed partial class Widgets
{
    internal sealed record Slider(
        RectangleF Bounds,
        float Left,
        float Width,
        Action<float> Commit,
        Action<float> Preview
    );

    private Slider _dragged;

    internal List<Slider> Sliders { get; } = [];

    internal bool IsDragging => _dragged != null;

    /// <summary>From 0 to 1. It keeps the last value after the release.</summary>
    internal float DragValue { get; private set; }

    internal void MoveDrag(float x)
    {
        DragValue = Math.Clamp((x - _dragged.Left) / _dragged.Width, 0, 1);
        _dragged.Preview?.Invoke(DragValue);
    }

    /// <summary>Returns the slider that was moving, so that the window decides what to do.</summary>
    internal Slider EndDrag()
    {
        var slider = _dragged;
        _dragged = null;
        return slider;
    }

    /// <param name="preview">Runs while it moves. Without it, only the release counts.</param>
    /// <param name="describe">Text of the bubble, or nothing to hide it. A percentage by default.</param>
    internal void DrawSlider(
        float x,
        float y,
        float width,
        float value,
        Action<float> callback,
        Action<float> preview = null,
        bool isAccent = false,
        Func<float, string> describe = null
    )
    {
        bool isHovered = AddHitArea(x - 3, y - 11, width + 6, 22, () =>
            callback(Math.Clamp((Pointer.X - x) / width, 0, 1))
        );
        Sliders.Add(new(HitAreas[^1].Bounds, x, width, callback, preview));
        bool drag = _dragged?.Left == x;
        if (drag)
            value = DragValue;
        float thickness = drag ? 1 : GetHoverAmount(isHovered);
        float height = 2 + 3 * thickness;
        canvas.FillRoundedRect(x, y - height / 2, width, height, Shade(0x333333), height / 2);
        canvas.FillRoundedRect(
            x,
            y - height / 2,
            width * value,
            height,
            isAccent ? getAccent() : InkColor,
            height / 2
        );
        if (thickness > 0.01f)
        {
            float radius = 6 * thickness;
            canvas.FillRoundedRect(
                x + width * value - radius,
                y - radius,
                2 * radius,
                2 * radius,
                InkColor,
                radius
            );
        }
        if (!drag && (!isHovered || IsDragging))
            return;
        float fraction = drag ? DragValue : Math.Clamp((Pointer.X - x) / width, 0, 1);
        string label = describe?.Invoke(fraction) ?? $"{Math.Round(fraction * 100)}%";
        if (label == "")
            return;
        float bubbleLeft = Math.Clamp(x + fraction * width - 27, 5, Width - 59);
        canvas.FillRoundedRect(bubbleLeft, y - 40, 54, 26, Shade(0x2b2b2b), 8);
        canvas.DrawLabel(label, bubbleLeft, y - 40, 54, 26, 13, InkColor, 1, 1);
    }
}
