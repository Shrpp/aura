namespace Aura;

/// <summary>
/// The pieces that answer to the pointer and the keyboard. Each frame registers its areas again
/// while it draws, and the last one drawn is the one on top.
/// </summary>
/// <param name="getAccent">Colour of what is on. It follows the cover of the song.</param>
/// <param name="describeIcon">Text that explains an icon button.</param>
internal sealed partial class Widgets(
    Canvas canvas,
    Motion motion,
    Func<int> getAccent,
    Func<string, string> describeIcon
)
{
    // Areas outside the visible part of a page stay in the list but can never be reached.
    private static readonly RectangleF HiddenArea = new(-9999, -9999, 1, 1);

    private long _hoverChangedAt;
    private long _pressedAt;
    private RectangleF _hoveredBounds;
    private RectangleF _previousHoveredBounds;
    private RectangleF _pressedBounds;

    internal List<(RectangleF Bounds, Action Action)> HitAreas { get; } = [];

    /// <summary>Where the pointer is, or a negative place when it is not over the window.</summary>
    internal PointF Pointer { get; set; } = new(-1, -1);

    /// <summary>The area chosen with the keyboard, or -1.</summary>
    internal int FocusedArea { get; set; } = -1;

    /// <summary>The part that a page can use while it scrolls. Outside it nothing answers.</summary>
    internal RectangleF? Viewport { get; set; }

    /// <summary>Width of the window, which keeps the bubbles inside.</summary>
    internal float Width { get; set; }

    /// <summary>Forgets the areas, before drawing them again.</summary>
    internal void Clear()
    {
        HitAreas.Clear();
        Sliders.Clear();
    }

    /// <summary>Returns whether the pointer went to another area.</summary>
    internal bool Hover(int index)
    {
        var bounds = index >= 0 ? HitAreas[index].Bounds : RectangleF.Empty;
        if (bounds == _hoveredBounds)
            return false;
        _previousHoveredBounds = _hoveredBounds;
        _hoveredBounds = bounds;
        _hoverChangedAt = NowMs;
        motion.Animate();
        return true;
    }

    /// <summary>Shows that an area was pressed. A slider starts to follow the pointer.</summary>
    internal void Press(int index)
    {
        _pressedBounds = HitAreas[index].Bounds;
        _pressedAt = NowMs;
        motion.Animate(225);
        _dragged = Sliders.Find(bar => bar.Bounds == _pressedBounds);
    }

    /// <summary>Registers a clickable area for this frame. Returns whether the pointer is over it.</summary>
    internal bool AddHitArea(float x, float y, float width, float height, Action action)
    {
        var rect = new RectangleF(x, y, width, height);
        if (Viewport is RectangleF viewport)
        {
            rect.Intersect(viewport);
            if (rect.Width < 1 || rect.Height < 1)
                rect = HiddenArea;
        }
        HitAreas.Add((rect, action));
        return rect.Contains(Pointer);
    }

    private bool IsUsingKeyboard => FocusedArea >= 0;

    /// <summary>Whether the last area is the one chosen with the keyboard.</summary>
    internal bool IsLastAreaFocused => FocusedArea == HitAreas.Count - 1;

    internal int FindHitArea(PointF point) =>
        HitAreas.FindLastIndex(area => area.Bounds.Contains(point));

    internal float GetHoverAmount(bool isHovered)
    {
        var rect = HitAreas[^1].Bounds;
        if (!motion.IsEnabled)
            return isHovered ? 1 : 0;
        if (isHovered)
            return rect == _hoveredBounds ? motion.GetProgress(_hoverChangedAt, 160) : 1;
        return rect == _previousHoveredBounds ? 1 - motion.GetProgress(_hoverChangedAt, 150) : 0;
    }

    internal float GetPressAmount()
    {
        if (!motion.IsEnabled || _pressedBounds != HitAreas[^1].Bounds || _pressedAt == 0)
            return 0;
        float progress = Math.Clamp((NowMs - _pressedAt) / 210f, 0, 1);
        return MathF.Sin(progress * MathF.PI) * (1 - progress) * 1.65f;
    }

    /// <summary>Rows that are scrolled out of view cannot take the focus.</summary>
    internal void SkipHiddenAreas(int step)
    {
        for (int i = 0; i < HitAreas.Count && FocusedArea >= 0; i++)
        {
            if (HitAreas[FocusedArea].Bounds != HiddenArea)
                return;
            FocusedArea = (FocusedArea + step + HitAreas.Count) % HitAreas.Count;
        }
    }

    internal void DrawFocus()
    {
        if (FocusedArea < 0 || FocusedArea >= HitAreas.Count)
            return;
        var rect = HitAreas[FocusedArea].Bounds;
        using var path = CreateRoundedRect(
            rect.X - 2,
            rect.Y - 2,
            rect.Width + 4,
            rect.Height + 4,
            Math.Min(ControlRadius + 2, rect.Height / 2)
        );
        using var pen = new Pen(ToColor(InkColor), 2);
        canvas.Graphics.DrawPath(pen, path);
    }
}
