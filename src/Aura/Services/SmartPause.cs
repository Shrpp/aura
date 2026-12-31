namespace Aura;

/// <summary>
/// Pauses the music of this PC when the headphones go away, so that it does not go on through the
/// speakers. It can also continue when the same ones return.
/// </summary>
internal sealed class SmartPause(IAppHost host, Player player) : AppService(host)
{
    // Headphones that return much later should not start to sound by surprise.
    internal const int MaxAbsenceMs = 30 * 60000;

    private Speaker _speaker;

    /// <summary>The headphones that left with the music, or null.</summary>
    private Speaker _lost;
    private string _pausedTrackId;
    private int _pausedOrder;
    private long _pausedAt;

    internal void Follow() => player.StateChanged += ForgetIfPlaying;

    /// <summary>Starts again from the speakers of now, without reacting to them.</summary>
    internal void Start(Speaker current)
    {
        _speaker = current;
        _lost = null;
    }

    /// <summary>Something changed in the speakers. It can be called more than once for it.</summary>
    internal void Look(Speaker current, Func<string, bool> isUnplugged)
    {
        var last = _speaker;
        // Windows can still name the headphones that just left.
        bool isGone = last != null && isUnplugged(last.Id);
        _speaker = isGone && current?.Id == last.Id ? null : current;
        if (isGone)
        {
            if (last.IsPortable)
                RunAndReport(() => PauseAsync(last));
        }
        else if (_lost != null && current?.Id == _lost.Id)
            Return();
    }

    /// <summary>Only Aura PC sounds through these headphones.</summary>
    private bool IsHeardHere =>
        player.CanControlLocally && Output.Name == SoloistReceiver.DeviceName;

    private async Task PauseAsync(Speaker lost)
    {
        if (!Settings.PausesOnUnplug || !player.IsPlaying || !IsHeardHere)
            return;
        await player.PauseAsync();
        if (IsClosed || player.IsPlaying)
            return;
        _lost = lost;
        _pausedTrackId = player.CurrentTrack?.Id;
        _pausedOrder = player.OrderCount;
        _pausedAt = NowMs;
        ShowToast(Translate("Headphones disconnected. Music paused."));
    }

    /// <summary>Only what Aura paused by itself, if the user did nothing since then.</summary>
    private void Return()
    {
        _lost = null;
        if (
            Settings.ResumesOnReconnect
            && !player.IsPlaying
            && player.CanControlLocally
            && player.CurrentTrack != null
            && player.CurrentTrack.Id == _pausedTrackId
            && player.OrderCount == _pausedOrder
            && NowMs - _pausedAt < MaxAbsenceMs
        )
            RunAndReport(player.TogglePlaybackAsync);
    }

    private void ForgetIfPlaying()
    {
        if (player.IsPlaying)
            _lost = null;
    }
}
