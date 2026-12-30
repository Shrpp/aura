namespace Aura;

/// <summary>Pauses the music after a while. It lasts until Aura closes.</summary>
internal sealed partial class MainWindow
{
    private const int SleepAfterTrack = -1;

    // The pause is sent a little early, because Spotify takes a moment to apply it.
    private const int SleepLeadMs = 1200;

    private int _sleepMinutes;
    private long _sleepAt;
    private string _sleepTrackId = "";

    private void SetSleepTimer(int minutes)
    {
        _sleepMinutes = minutes;
        _sleepAt = minutes > 0 ? NowMs + minutes * 60000L : 0;
        _sleepTrackId = minutes == SleepAfterTrack ? _currentTrack?.Id ?? "" : "";
        ShowToast(
            minutes == 0 ? Translate("Sleep timer off.")
                : minutes == SleepAfterTrack ? Translate("Music will pause when this song ends.")
                : string.Format(Translate("Music will pause in {0} minutes."), minutes),
            4
        );
    }

    private bool IsSleepDue =>
        _sleepMinutes == SleepAfterTrack
            ? _currentTrack != null
                && (
                    _currentTrack.Id != _sleepTrackId
                    || _currentTrack.Duration - ProgressMs < SleepLeadMs
                )
            : _sleepMinutes > 0 && NowMs >= _sleepAt;

    private void CheckSleepTimer()
    {
        // An order on its way finishes first. The next second tries again.
        if (!IsSleepDue || _isSendingCommand || _isResuming || IsWaitingForTrack)
            return;
        _sleepMinutes = 0;
        if (!_isPlaying)
            return;
        RunAndReport(TogglePlaybackAsync);
        ShowToast(Translate("Sleep timer: music paused."));
    }
}
