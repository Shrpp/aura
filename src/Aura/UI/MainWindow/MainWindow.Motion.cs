namespace Aura;

internal sealed partial class MainWindow
{
    private readonly Motion _motion;
    private long _hoverChangedAt;
    private long _pressedAt;
    private long _trackChangedAt;
    private long _toastShownAt;
    private long _scanStartedAt;
    private RectangleF _hoveredBounds;
    private RectangleF _previousHoveredBounds;
    private RectangleF _pressedBounds;
    private string _lastAnimatedTrackId;

    private void ReadMotionPreference()
    {
        _motion.IsEnabled = !_isTestMode && _settings.UsesAnimations && Motion.IsAllowedByWindows();
    }

    private bool CanAnimate => !IsDisposed && WindowState != FormWindowState.Minimized;

    private void DrawFrame()
    {
        if (IsDisposed)
            return;
        Invalidate();
        Update();
    }

    private void InitializeMotion()
    {
        _tooltipTimer.Tick += (s, e) =>
        {
            _tooltipTimer.Stop();
            Invalidate();
        };
        ReadMotionPreference();
        foreach (var field in new[] { _receiverKeyBox, _inputBox })
        {
            field.GotFocus += (s, e) => Invalidate();
            field.LostFocus += (s, e) => Invalidate();
        }
    }

    private float GetHoverAmount(bool isHovered)
    {
        var rect = _hitAreas[^1].Bounds;
        if (!_motion.IsEnabled)
            return isHovered ? 1 : 0;
        if (isHovered)
            return rect == _hoveredBounds ? _motion.GetProgress(_hoverChangedAt, 160) : 1;
        return rect == _previousHoveredBounds ? 1 - _motion.GetProgress(_hoverChangedAt, 150) : 0;
    }

    private float GetPressAmount()
    {
        if (!_motion.IsEnabled || _pressedBounds != _hitAreas[^1].Bounds || _pressedAt == 0)
            return 0;
        float progress = Math.Clamp((NowMs - _pressedAt) / 210f, 0, 1);
        return MathF.Sin(progress * MathF.PI) * (1 - progress) * 1.65f;
    }

    private void UpdateHover(int hit)
    {
        RectangleF rect = hit >= 0 ? _hitAreas[hit].Bounds : RectangleF.Empty;
        if (rect == _hoveredBounds)
            return;
        _tooltipTimer.Stop();
        if (hit >= 0 && !_isTestMode)
            _tooltipTimer.Start();
        _previousHoveredBounds = _hoveredBounds;
        _hoveredBounds = rect;
        _hoverChangedAt = NowMs;
        _motion.Animate();
        Invalidate();
    }

    private void AnimateTrackChange()
    {
        string id = _currentTrack?.Id ?? "";
        if (id == _lastAnimatedTrackId)
            return;
        _lastAnimatedTrackId = id;
        _trackChangedAt = NowMs;
        _motion.Animate(255);
    }
}
