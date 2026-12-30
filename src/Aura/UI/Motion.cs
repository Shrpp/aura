namespace Aura;

/// <summary>
/// The clock of the animations. It asks for frames while something moves and stops when everything
/// is at rest.
/// </summary>
/// <param name="canAnimate">Whether somebody can see the window.</param>
/// <param name="isBusy">Whether something moves without a known end, such as a loading sign.</param>
/// <param name="drawFrame">Draws everything again, right now.</param>
internal sealed class Motion(Func<bool> canAnimate, Func<bool> isBusy, Action drawFrame)
{
    // Fastest pace for drawing. A 180 Hz screen gets one frame every two refreshes.
    private const double MinFrameMs = 7;
    private const uint GetClientAreaAnimation = 0x1042;

    private long _animateUntil;

    /// <summary>Without it, everything appears at once in its final place.</summary>
    internal bool IsEnabled { get; set; }

    /// <summary>Whether it is drawing frames now.</summary>
    internal bool IsRunning { get; private set; }

    /// <summary>
    /// Time since Windows started. Environment.TickCount64 only advances every 16 ms, which would
    /// make movements uneven.
    /// </summary>
    internal static long NowMs => (long)Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    /// <summary>Whether the user keeps the animations of Windows on.</summary>
    internal static bool IsAllowedByWindows() =>
        SystemParametersInfo(GetClientAreaAnimation, 0, out int enabled, 0) && enabled != 0;

    /// <summary>Starts fast and arrives slowly.</summary>
    internal static float EaseOut(float progress)
    {
        float remaining = 1 - Math.Clamp(progress, 0, 1);
        return 1 - remaining * remaining * remaining;
    }

    /// <summary>From 0 when it starts to 1 at rest.</summary>
    internal float GetProgress(long startedAt, float duration) =>
        !IsEnabled || startedAt == 0 ? 1 : EaseOut((NowMs - startedAt) / duration);

    /// <summary>Draws frames during this time, or longer if a previous request asked for it.</summary>
    internal void Animate(int durationMs = 180)
    {
        if (!IsEnabled || !canAnimate())
            return;
        _animateUntil = Math.Max(_animateUntil, NowMs + durationMs);
        if (!IsRunning)
            DrawFrames();
    }

    private bool HasMoreFrames => IsEnabled && canAnimate() && (NowMs < _animateUntil || isBusy());

    /// <summary>
    /// Draws at the pace of the screen while something moves. Windows timers are too coarse: they
    /// gave between 30 and 60 uneven frames per second.
    /// </summary>
    private async void DrawFrames()
    {
        IsRunning = true;
        try
        {
            long shownAt = Stopwatch.GetTimestamp();
            while (HasMoreFrames)
            {
                long previous = shownAt;
                shownAt = await Task.Run(() => WaitForNextFrame(previous));
                drawFrame();
            }
        }
        finally
        {
            IsRunning = false;
        }
        // The last frame shows everything at rest.
        drawFrame();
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

    /// <summary>Waits until Windows has shown the current frame.</summary>
    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(
        uint action,
        uint param,
        out int enabled,
        uint flags
    );
}
