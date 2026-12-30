namespace Aura;

internal sealed partial class MainWindow
{
    internal Motion Motion { get; }
    internal long TrackChangedAt { get; set; }
    internal long ShownAt { get; set; }
    internal long ScanStartedAt { get; set; }
    private string _lastAnimatedTrackId;

    private void ReadMotionPreference()
    {
        Motion.IsEnabled = !IsTestMode && Settings.UsesAnimations && Motion.IsAllowedByWindows();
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
        foreach (var field in new[] { SoloistScreen.ReceiverKeyBox, InputBox })
        {
            field.GotFocus += (s, e) => Invalidate();
            field.LostFocus += (s, e) => Invalidate();
        }
    }

    private void UpdateHover(int hit)
    {
        if (!Widgets.Hover(hit))
            return;
        _tooltipTimer.Stop();
        if (hit >= 0 && !IsTestMode)
            _tooltipTimer.Start();
        Invalidate();
    }

    internal void AnimateTrackChange()
    {
        string id = CurrentTrack?.Id ?? "";
        if (id == _lastAnimatedTrackId)
            return;
        _lastAnimatedTrackId = id;
        TrackChangedAt = NowMs;
        Motion.Animate(255);
    }
}
