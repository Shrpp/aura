namespace Aura;

internal sealed partial class MainWindow
{
    private readonly Motion _motion;
    private long _trackChangedAt;
    private long _toastShownAt;
    private long _scanStartedAt;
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

    private void UpdateHover(int hit)
    {
        if (!_widgets.Hover(hit))
            return;
        _tooltipTimer.Stop();
        if (hit >= 0 && !_isTestMode)
            _tooltipTimer.Start();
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
