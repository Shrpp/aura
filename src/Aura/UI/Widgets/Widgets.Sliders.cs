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

    /// <summary>A page can have several sliders in one column, so the height counts as well.</summary>
    private bool IsDraggingLast(float x) =>
        _dragged?.Left == x && Math.Abs(_dragged.Bounds.Y - Sliders[^1].Bounds.Y) < 1;

    /// <summary>A bar that stops at a few values, with a knob that is always visible.</summary>
    /// <param name="last">The number of the last stop. The first one is 0.</param>
    /// <param name="preview">Runs while it moves.</param>
    /// <param name="commit">Runs with the chosen stop when it is released.</param>
    /// <param name="origin">Where the filled part starts, from 0 to 1.</param>
    internal void DrawStepSlider(
        string key,
        float x,
        float middle,
        float width,
        int last,
        int selected,
        Action<int> preview,
        Action<int> commit,
        float origin = 0
    )
    {
        const float thickness = 6;
        const int maxDots = 12;
        int FindStop(float value) => (int)MathF.Round(value * last);
        bool isHovered = AddHitArea(
            x - 11,
            middle - 17,
            width + 22,
            34,
            () =>
                // With the keyboard, each press goes one stop further and the last one goes back.
                commit(
                    IsUsingKeyboard
                        ? (selected + 1) % (last + 1)
                        : FindStop(Math.Clamp((Pointer.X - x) / width, 0, 1))
                )
        );
        Sliders.Add(
            new(
                HitAreas[^1].Bounds,
                x,
                width,
                value => commit(FindStop(value)),
                value => preview(FindStop(value))
            )
        );
        bool isDragged = IsDraggingLast(x);
        if (isDragged)
            HoldGlide(key, DragValue);
        float value = GlideTo(key, isDragged ? DragValue : (float)selected / last);
        float active = isDragged ? 1 : GetHoverAmount(isHovered);
        float top = middle - thickness / 2;
        canvas.FillGlass(x, top, width, thickness, .16f, thickness / 2);
        float from = Math.Min(origin, value);
        canvas.FillRoundedRect(
            x + from * width,
            top,
            Math.Abs(value - origin) * width,
            thickness,
            InkColor,
            thickness / 2
        );
        for (int i = 1; i < last && last <= maxDots; i++)
        {
            float at = (float)i / last;
            bool isFilled = at > from && at < Math.Max(origin, value);
            canvas.FillRoundedRect(
                x + at * width - 1.5f,
                middle - 1.5f,
                3,
                3,
                isFilled ? BackgroundColor : MutedColor,
                1.5f
            );
        }
        float radius = 9 + 2 * active;
        float center = x + value * width;
        canvas.FillRoundedRect(
            center - radius - 3,
            middle - radius - 3,
            2 * radius + 6,
            2 * radius + 6,
            BackgroundColor,
            radius + 3
        );
        canvas.FillRoundedRect(
            center - radius,
            middle - radius,
            2 * radius,
            2 * radius,
            InkColor,
            radius
        );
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
        bool drag = IsDraggingLast(x);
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
