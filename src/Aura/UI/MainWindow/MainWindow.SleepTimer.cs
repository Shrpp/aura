namespace Aura;

/// <summary>Pauses the music after a while. It lasts until Aura closes.</summary>
internal sealed partial class MainWindow
{
    internal const int SleepAfterTrack = -1;

    // The pause is sent a little early, because Spotify takes a moment to apply it.
    private const int SleepLeadMs = 1200;

    internal int SleepMinutes { get; set; }
    private long _sleepAt;
    private string _sleepTrackId = "";

    internal void SetSleepTimer(int minutes)
    {
        SleepMinutes = minutes;
        _sleepAt = minutes > 0 ? NowMs + minutes * 60000L : 0;
        _sleepTrackId = minutes == SleepAfterTrack ? CurrentTrack?.Id ?? "" : "";
        Notices.Show(
            minutes == 0 ? Translate("Sleep timer off.")
                : minutes == SleepAfterTrack ? Translate("Music will pause when this song ends.")
                : string.Format(Translate("Music will pause in {0} minutes."), minutes),
            4
        );
    }

    private bool IsSleepDue =>
        SleepMinutes == SleepAfterTrack
            ? CurrentTrack != null
                && (
                    CurrentTrack.Id != _sleepTrackId
                    || CurrentTrack.Duration - ProgressMs < SleepLeadMs
                )
            : SleepMinutes > 0 && NowMs >= _sleepAt;

    private void CheckSleepTimer()
    {
        // An order on its way finishes first. The next second tries again.
        if (!IsSleepDue || IsSendingCommand || _isResuming || IsWaitingForTrack)
            return;
        SleepMinutes = 0;
        if (!IsPlaying)
            return;
        RunAndReport(TogglePlaybackAsync);
        Notices.Show(Translate("Sleep timer: music paused."));
    }
}
