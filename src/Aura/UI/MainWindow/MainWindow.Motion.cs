using System.Diagnostics;

namespace Aura;

internal sealed partial class MainWindow
{
    // Fastest pace for drawing. A 180 Hz screen gets one frame every two refreshes.
    private const double MinFrameMs = 7;

    private bool _isAnimating;
    private bool _animationsEnabled;
    private long _hoverChangedAt;
    private long _pressedAt;
    private long _trackChangedAt;
    private long _toastShownAt;
    private long _scanStartedAt;
    private long _animateUntil;
    private RectangleF _hoveredBounds;
    private RectangleF _previousHoveredBounds;
    private RectangleF _pressedBounds;
    private string _lastAnimatedTrackId;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(
        uint action,
        uint param,
        out int enabled,
        uint flags
    );

    /// <summary>
    /// Time since Windows started. Environment.TickCount64 only advances every 16 ms, which would
    /// make movements uneven.
    /// </summary>
    private static long NowMs => (long)Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    /// <summary>Waits until Windows has shown the current frame.</summary>
    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    private void ReadMotionPreference()
    {
        _animationsEnabled =
            !_isTestMode
            && _settings.UsesAnimations
            && SystemParametersInfo(0x1042, 0, out int enabled, 0)
            && enabled != 0;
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

    private void Animate(int positionMs = 180)
    {
        if (!_animationsEnabled || IsDisposed || WindowState == FormWindowState.Minimized)
            return;
        _animateUntil = Math.Max(_animateUntil, NowMs + positionMs);
        if (!_isAnimating)
            DrawFrames();
    }

    private bool HasMoreFrames =>
        !IsDisposed
        && _animationsEnabled
        && WindowState != FormWindowState.Minimized
        && (NowMs < _animateUntil || ShouldShowLoader);

    /// <summary>
    /// Draws at the pace of the screen while something moves. Windows timers are too coarse: they
    /// gave between 30 and 60 uneven frames per second.
    /// </summary>
    private async void DrawFrames()
    {
        _isAnimating = true;
        try
        {
            long shownAt = Stopwatch.GetTimestamp();
            while (HasMoreFrames)
            {
                long previous = shownAt;
                shownAt = await Task.Run(() => WaitForNextFrame(previous));
                if (IsDisposed)
                    return;
                Invalidate();
                Update();
            }
        }
        finally
        {
            _isAnimating = false;
        }
        // The last frame shows everything at rest.
        Invalidate();
    }

    /// <summary>Returns when it finished, which is when the next frame starts.</summary>
    private static long WaitForNextFrame(long previous)
    {
        do
        {
            // It fails when there is no composition, for example in a remote session.
            if (DwmFlush() != 0)
                Thread.Sleep(16);
        } while (Stopwatch.GetElapsedTime(previous).TotalMilliseconds < MinFrameMs);
        return Stopwatch.GetTimestamp();
    }

    private static int BlendRgb(int from, int to, float amount)
    {
        int BlendChannel(int shift)
        {
            int start = from >> shift & 255;
            int end = to >> shift & 255;
            return (int)Math.Round(start + (end - start) * Math.Clamp(amount, 0, 1)) << shift;
        }
        return BlendChannel(0) | BlendChannel(8) | BlendChannel(16);
    }

    private static float EaseOut(float progress)
    {
        float remaining = 1 - Math.Clamp(progress, 0, 1);
        return 1 - remaining * remaining * remaining;
    }

    private float GetAnimationProgress(long time, float duration) =>
        !_animationsEnabled || time == 0 ? 1 : EaseOut((NowMs - time) / duration);

    private float GetHoverAmount(bool isHovered)
    {
        var rect = _hitAreas[^1].Bounds;
        if (!_animationsEnabled)
            return isHovered ? 1 : 0;
        if (isHovered)
            return rect == _hoveredBounds ? GetAnimationProgress(_hoverChangedAt, 160) : 1;
        return rect == _previousHoveredBounds ? 1 - GetAnimationProgress(_hoverChangedAt, 150) : 0;
    }

    private float GetPressAmount()
    {
        if (!_animationsEnabled || _pressedBounds != _hitAreas[^1].Bounds || _pressedAt == 0)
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
        Animate();
        Invalidate();
    }

    private void AnimateTrackChange()
    {
        string id = _currentTrack?.Id ?? "";
        if (id == _lastAnimatedTrackId)
            return;
        _lastAnimatedTrackId = id;
        _trackChangedAt = NowMs;
        Animate(255);
    }
}
