namespace Aura;

/// <summary>The soft change between songs. It only works in Aura PC, where Soloist sounds.</summary>
internal sealed partial class MainWindow
{
    private const int FadeStepMs = 40;

    /// <summary>The main clock ticks once per second, so the fade gets ready before its time.</summary>
    private const int FadeLeadMs = 2500;

    private readonly System.Windows.Forms.Timer _fadeTimer = new() { Interval = FadeStepMs };
    private readonly TrackFade _fade = new();
    private readonly ProcessVolume _soloistVolume = new();
    private int _isSettingVolume;
    private volatile float _sentGain = 1;
    private int _gainProcessId;

    private bool FadesTracks =>
        _settings.FadeSeconds > 0
        && _prefersLocalOutput
        && _receiverRunning
        && (
            _settings.FadesAlbums
            || _playbackSource?.ContextUri?.StartsWith("spotify:album:") != true
        );

    /// <summary>Called every second. The fast timer only runs around a change of song.</summary>
    private void CheckFade()
    {
        if (_fadeTimer.Enabled || _currentTrack == null)
            return;
        if (!FadesTracks)
        {
            if (_sentGain < 1)
                SendGain(1);
            return;
        }
        if (!_isPlaying)
            return;
        UpdateFade();
        long remainingMs = _currentTrack.Duration - FadePositionMs;
        if (remainingMs < _settings.FadeSeconds * 1000 + FadeLeadMs || _fade.Level < 1)
        {
            // The speakers may have changed since the last song.
            _soloistVolume.Forget();
            _fadeTimer.Start();
        }
    }

    /// <summary>Unlike the position on screen, it goes on past the end of the song.</summary>
    private long FadePositionMs => _positionMs + NowMs - _positionUpdatedAt;

    private void OnFadeTick()
    {
        if (_currentTrack == null || !FadesTracks)
        {
            // The clock repeats this order if Windows is busy now.
            _fadeTimer.Stop();
            SendGain(1);
            return;
        }
        // In pause the volume waits where it is and goes on with the music.
        if (!_isPlaying)
        {
            _fadeTimer.Stop();
            return;
        }
        UpdateFade();
        SendGain(_fade.Gain);
        long remainingMs = _currentTrack.Duration - FadePositionMs;
        // The last order may have been left out while Windows was busy with another.
        bool isFull = _fade.Level >= 1 && _sentGain >= 1;
        if (isFull && remainingMs > _settings.FadeSeconds * 1000 + FadeLeadMs)
            _fadeTimer.Stop();
    }

    private void UpdateFade() =>
        _fade.Update(
            _currentTrack.Id,
            FadePositionMs,
            _currentTrack.Duration,
            _settings.FadeSeconds * 1000,
            NowMs
        );

    /// <summary>Windows can take a while to answer, so the window does not wait for it.</summary>
    private void SendGain(float gain)
    {
        int processId = _receiver.ProcessId;
        // Soloist starts again at full volume.
        if (processId != _gainProcessId)
        {
            _gainProcessId = processId;
            _sentGain = 1;
        }
        if (_isTestMode || processId == 0 || gain == _sentGain)
            return;
        if (Interlocked.Exchange(ref _isSettingVolume, 1) == 1)
            return;
        Task.Run(() =>
        {
            try
            {
                // An order that Windows refused is sent again, so the music never stays silent.
                if (_soloistVolume.TrySet(processId, gain))
                    _sentGain = gain;
            }
            finally
            {
                Volatile.Write(ref _isSettingVolume, 0);
            }
        });
    }
}
