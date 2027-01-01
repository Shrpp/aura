namespace Aura;

/// <summary>
/// The soft change between songs. It only works in Aura PC, where Soloist sounds.
/// </summary>
internal sealed partial class TrackFader(IAppHost host, Player player) : AppService(host)
{
    private const int StepMs = 40;

    /// <summary>
    /// The main clock ticks once per second, so the fade gets ready before its time.
    /// </summary>
    private const int LeadMs = 2500;
    internal System.Windows.Forms.Timer Timer { get; } = new() { Interval = StepMs };
    private readonly TrackFade _fade = new();
    private readonly ProcessVolume _soloistVolume = new();
    private int _isSettingVolume;
    private volatile float _sentGain = 1;
    private int _gainProcessId;
    internal bool FadesTracks =>
        Settings.FadeSeconds > 0
        && Output.PrefersLocalOutput
        && Output.ReceiverRunning
        // The mix of Spotify already joins the songs.
        && !player.IsMixing
        && (
            Settings.FadesAlbums || player.Source?.ContextUri?.StartsWith("spotify:album:") != true
        );

    /// <summary>Called every second. The fast timer only runs around a change of song.</summary>
    internal void Check()
    {
        if (Timer.Enabled || player.CurrentTrack == null)
            return;
        if (!FadesTracks)
        {
            if (_sentGain < 1)
                SendGain(1);
            return;
        }
        if (!player.IsPlaying)
            return;
        Update();
        long remainingMs = player.CurrentTrack.Duration - player.RunningPositionMs;
        if (remainingMs < Settings.FadeSeconds * 1000 + LeadMs || _fade.Level < 1)
        {
            // The speakers may have changed since the last song.
            _soloistVolume.Forget();
            Timer.Start();
        }
    }

    internal void OnTick()
    {
        if (player.CurrentTrack == null || !FadesTracks)
        {
            // The clock repeats this order if Windows is busy now.
            Timer.Stop();
            SendGain(1);
            return;
        }
        // In pause the volume waits where it is and goes on with the music.
        if (!player.IsPlaying)
        {
            Timer.Stop();
            return;
        }
        Update();
        SendGain(_fade.Gain);
        long remainingMs = player.CurrentTrack.Duration - player.RunningPositionMs;
        // The last order may have been left out while Windows was busy with another.
        bool isFull = _fade.Level >= 1 && _sentGain >= 1;
        if (isFull && remainingMs > Settings.FadeSeconds * 1000 + LeadMs)
            Timer.Stop();
    }

    private void Update() =>
        _fade.Update(
            player.CurrentTrack.Id,
            player.RunningPositionMs,
            player.CurrentTrack.Duration,
            Settings.FadeSeconds * 1000,
            NowMs
        );

    /// <summary>Windows can take a while to answer, so the window does not wait for it.</summary>
    private void SendGain(float gain)
    {
        int processId = Receiver.ProcessId;
        // Soloist starts again at full volume.
        if (processId != _gainProcessId)
        {
            _gainProcessId = processId;
            _sentGain = 1;
        }
        if (IsTestMode || processId == 0 || gain == _sentGain)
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
