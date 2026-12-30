namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>Height of one scroll step, which is also the height of a track row.</summary>
    private const float ScrollStep = 56;
    private const float ScrollSmoothingMs = 62;

    // Areas outside the visible part of a page stay in the list but can never be reached.
    private static readonly RectangleF HiddenArea = new(-9999, -9999, 1, 1);

    private float _scrollPosition;
    private int _scrollGeneration = -1;
    private long _scrollFrameAt;
    private RectangleF? _viewport;
    private GraphicsState _scrollState;
    private float _scrollOffset;
    private float _scrollContentHeight;

    /// <summary>Moves the page towards the position the user asked for.</summary>
    private void UpdateScrollPosition()
    {
        float elapsedMs = Math.Clamp(NowMs - _scrollFrameAt, 0, 60);
        _scrollFrameAt = NowMs;
        bool isNewPage = _scrollGeneration != _pageGeneration;
        _scrollGeneration = _pageGeneration;
        float remaining = _scroll - _scrollPosition;
        if (isNewPage || !_motion.IsEnabled || Math.Abs(remaining) < .006f)
        {
            _scrollPosition = _scroll;
            return;
        }
        _scrollPosition += remaining * (1 - MathF.Exp(-elapsedMs / ScrollSmoothingMs));
        _motion.Animate(50);
    }

    /// <summary>Jumps to the saved position without the movement, for example when returning.</summary>
    private void SnapScroll() => _scrollGeneration = -1;

    /// <summary>
    /// Starts drawing content that may be taller than the window. Returns where its top goes.
    /// A fixed header stays above the content, which never shows behind it.
    /// </summary>
    private float BeginScroll(float contentHeight, float fixedHeaderHeight = 0)
    {
        float viewportHeight = _playerTop - TopBarHeight;
        float overflow = Math.Max(0, contentHeight - viewportHeight);
        _scrollLimit = (int)MathF.Ceiling(overflow / ScrollStep - .001f);
        _scroll = Math.Clamp(_scroll, 0, _scrollLimit);
        _scrollPosition = Math.Clamp(_scrollPosition, 0, _scrollLimit);
        // Whole pixels keep texts and covers together while they move.
        _scrollOffset =
            MathF.Round(Math.Min(_scrollPosition * ScrollStep, overflow) * _canvas.Scale)
            / _canvas.Scale;
        _scrollContentHeight = contentHeight;
        _viewport = new RectangleF(
            0,
            TopBarHeight + fixedHeaderHeight,
            _windowWidth,
            viewportHeight - fixedHeaderHeight
        );
        _scrollState = _canvas.Graphics.Save();
        _canvas.Graphics.SetClip(_viewport.Value, CombineMode.Intersect);
        return TopBarHeight - _scrollOffset + GetPageRise();
    }

    /// <summary>Hides what is drawn from now on above a line, until the page ends.</summary>
    private void LimitViewport(float top)
    {
        var viewport = _viewport.Value;
        _viewport = RectangleF.FromLTRB(viewport.Left, top, viewport.Right, viewport.Bottom);
        _canvas.Graphics.SetClip(_viewport.Value, CombineMode.Intersect);
    }

    private void EndScroll()
    {
        _canvas.Graphics.Restore(_scrollState);
        _viewport = null;
        if (_scrollLimit == 0)
            return;
        float viewportHeight = _playerTop - TopBarHeight;
        float trackTop = TopBarHeight + 6;
        float trackHeight = viewportHeight - 12;
        float thumbHeight = Math.Max(34, trackHeight * viewportHeight / _scrollContentHeight);
        float x = _windowWidth - 9;
        bool isHovered = AddHitArea(x - 7, trackTop, 16, trackHeight, () =>
        {
            float fraction =
                (_pointer.Y - trackTop - thumbHeight / 2) / Math.Max(1, trackHeight - thumbHeight);
            _scroll = (int)Math.Round(_scrollLimit * Math.Clamp(fraction, 0, 1));
            LoadMoreRows();
            Invalidate();
        });
        float width = 3 + 3 * GetHoverAmount(isHovered);
        float travelled = _scrollOffset / Math.Max(1, _scrollContentHeight - viewportHeight);
        _canvas.FillGlass(
            x + 3 - width,
            trackTop + travelled * (trackHeight - thumbHeight),
            width,
            thumbHeight,
            isHovered ? .55f : .28f,
            width / 2
        );
    }

    private bool IsInViewport(float y, float height) => y + height > TopBarHeight && y < _playerTop;
}
