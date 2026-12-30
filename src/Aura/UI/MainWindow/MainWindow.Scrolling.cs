namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>Height of one scroll step, which is also the height of a track row.</summary>
    internal const float ScrollStep = 56;
    private const float ScrollSmoothingMs = 62;

    internal float ScrollPosition { get; set; }
    private int _scrollGeneration = -1;
    private long _scrollFrameAt;
    internal GraphicsState ScrollState { get; set; }
    internal float ScrollOffset { get; set; }
    private float _scrollContentHeight;

    /// <summary>Moves the page towards the position the user asked for.</summary>
    private void UpdateScrollPosition()
    {
        float elapsedMs = Math.Clamp(NowMs - _scrollFrameAt, 0, 60);
        _scrollFrameAt = NowMs;
        bool isNewPage = _scrollGeneration != PageGeneration;
        _scrollGeneration = PageGeneration;
        float remaining = ScrollTarget - ScrollPosition;
        if (isNewPage || !Motion.IsEnabled || Math.Abs(remaining) < .006f)
        {
            ScrollPosition = ScrollTarget;
            return;
        }
        ScrollPosition += remaining * (1 - MathF.Exp(-elapsedMs / ScrollSmoothingMs));
        Motion.Animate(50);
    }

    /// <summary>
    /// Jumps to the saved position without the movement, for example when returning.
    /// </summary>
    internal void SnapScroll() => _scrollGeneration = -1;

    /// <summary>
    /// Starts drawing content that may be taller than the window. Returns where its top goes.
    /// A fixed header stays above the content, which never shows behind it.
    /// </summary>
    internal float BeginScroll(float contentHeight, float fixedHeaderHeight = 0)
    {
        float viewportHeight = PlayerTop - TopBarHeight;
        float overflow = Math.Max(0, contentHeight - viewportHeight);
        ScrollLimit = (int)MathF.Ceiling(overflow / ScrollStep - .001f);
        ScrollTarget = Math.Clamp(ScrollTarget, 0, ScrollLimit);
        ScrollPosition = Math.Clamp(ScrollPosition, 0, ScrollLimit);
        // Whole pixels keep texts and covers together while they move.
        ScrollOffset =
            MathF.Round(Math.Min(ScrollPosition * ScrollStep, overflow) * Canvas.Scale)
            / Canvas.Scale;
        _scrollContentHeight = contentHeight;
        Widgets.Viewport = new RectangleF(
            0,
            TopBarHeight + fixedHeaderHeight,
            WindowWidth,
            viewportHeight - fixedHeaderHeight
        );
        ScrollState = Canvas.Graphics.Save();
        Canvas.Graphics.SetClip(Widgets.Viewport.Value, CombineMode.Intersect);
        return TopBarHeight - ScrollOffset + GetPageRise();
    }

    /// <summary>Hides what is drawn from now on above a line, until the page ends.</summary>
    internal void LimitViewport(float top)
    {
        var viewport = Widgets.Viewport.Value;
        Widgets.Viewport = RectangleF.FromLTRB(viewport.Left, top, viewport.Right, viewport.Bottom);
        Canvas.Graphics.SetClip(Widgets.Viewport.Value, CombineMode.Intersect);
    }

    internal void EndScroll()
    {
        Canvas.Graphics.Restore(ScrollState);
        Widgets.Viewport = null;
        if (ScrollLimit == 0)
            return;
        float viewportHeight = PlayerTop - TopBarHeight;
        float trackTop = TopBarHeight + 6;
        float trackHeight = viewportHeight - 12;
        float thumbHeight = Math.Max(34, trackHeight * viewportHeight / _scrollContentHeight);
        float x = WindowWidth - 9;
        bool isHovered = Widgets.AddHitArea(x - 7, trackTop, 16, trackHeight, () =>
        {
            float fraction =
                (Widgets.Pointer.Y - trackTop - thumbHeight / 2)
                / Math.Max(1, trackHeight - thumbHeight);
            ScrollTarget = (int)Math.Round(ScrollLimit * Math.Clamp(fraction, 0, 1));
            LoadMoreRows();
            Invalidate();
        });
        float width = 3 + 3 * Widgets.GetHoverAmount(isHovered);
        float travelled = ScrollOffset / Math.Max(1, _scrollContentHeight - viewportHeight);
        Canvas.FillGlass(
            x + 3 - width,
            trackTop + travelled * (trackHeight - thumbHeight),
            width,
            thumbHeight,
            isHovered ? .55f : .28f,
            width / 2
        );
    }

    internal bool IsInViewport(float y, float height) => y + height > TopBarHeight && y < PlayerTop;
}
