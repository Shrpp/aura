namespace Aura;

/// <summary>The moving clouds behind the lyrics.</summary>
internal sealed partial class Backdrop
{
    private readonly Clouds _clouds = new(30, 2.6f);
    private System.Windows.Forms.Timer _cloudTimer;
    private long _cloudsDrawnAt;

    /// <summary>The drawing of the window that had them for the last time.</summary>
    private long _cloudPaint;
    private (Size Size, int Main, int Second, int Percent, bool IsLight) _cloudState;
    private float _musicSeconds;
    private long _musicReadAt;

    /// <summary>It starts again each hour, because large numbers would make the clouds jump.</summary>
    internal float Seconds => Motion.IsEnabled ? NowMs % 3_600_000 / 1000f : 0;

    /// <summary>It only advances with the music.</summary>
    internal float MusicSeconds
    {
        get
        {
            long now = NowMs;
            // After a while without drawing, the clouds go on from where they were.
            if (Player.IsPlaying && Motion.IsEnabled && now - _musicReadAt < 1000)
                _musicSeconds = (_musicSeconds + (now - _musicReadAt) / 1000f) % 3600;
            _musicReadAt = now;
            return _musicSeconds;
        }
    }

    private void DrawClouds()
    {
        var colors = Clouds.Prepare(CoverColors);
        var state = (Window.ClientSize, colors.Main, colors.Second, Settings.LightPercent, IsLight);
        // The words of the lyrics can ask for more frames than the clouds need.
        if (
            _clouds.Picture == null
            || state != _cloudState
            || NowMs - _cloudsDrawnAt >= Clouds.FrameMs - 8
        )
        {
            _cloudState = state;
            _cloudsDrawnAt = NowMs;
            _clouds.Render(
                Window.ClientSize.Width,
                Window.ClientSize.Height,
                MusicSeconds,
                colors,
                SoftenForText
            );
        }
        DrawLightLayer(_clouds.Picture, 1);
        _cloudPaint = Window.PaintCount;
        if (!Motion.IsEnabled || !Player.IsPlaying)
            return;
        if (_cloudTimer == null)
        {
            _cloudTimer = new() { Interval = Clouds.FrameMs };
            _cloudTimer.Tick += (s, e) => MoveClouds();
            Window.Disposed += (s, e) => _cloudTimer.Dispose();
        }
        // It keeps running. Starting it again each time would lose a step of the clock.
        _cloudTimer.Start();
    }

    private void MoveClouds()
    {
        // The last drawing of the window did not have them, so they are no longer on screen.
        if (IsDisposed || _cloudPaint != Window.PaintCount || !Player.IsPlaying)
            _cloudTimer.Stop();
        else if (!Motion.IsRunning)
            Invalidate();
    }

    /// <summary>Calmer on the right, where the lyrics are.</summary>
    private int SoftenForText(int color, float x)
    {
        float strength = (.62f - .3f * CoverLight.SmoothStep((x - .25f) / .5f));
        strength = Math.Min(.9f, strength * Settings.LightPercent / 100f);
        return BlendRgb(BackgroundColor, color, IsLight ? .55f * strength : strength);
    }

    internal void ReleaseClouds()
    {
        _cloudTimer?.Stop();
        _clouds.Dispose();
    }
}
