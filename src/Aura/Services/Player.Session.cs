namespace Aura;

internal sealed partial class Player
{
    private bool _keepsRestoredQueue;
    private bool _isResuming;
    private bool _saveFailureReported;
    private long _sessionSavedAt;
    internal SavedPlayback Checkpoint { get; set; }

    internal bool IsSuspended { get; set; }

    internal void SaveSession(bool force = false)
    {
        if (
            !Spotify.Connected
            || PendingChange != null
            || !SavedPlayback.IsValidTrack(CurrentTrack)
            || (!force && NowMs - _sessionSavedAt < 15000)
        )
            return;
        var queue =
            PendingShuffle != null && ShuffledTrackId == CurrentTrack.Id
                ? PendingShuffle
                : Upcoming;
        if (QueueOwnerId != "" && QueueOwnerId != CurrentTrack.Id)
            return;
        Checkpoint = SavedPlayback.Create(
            CurrentTrack,
            ProgressMs,
            queue,
            Source?.Name,
            Source?.GetListPath()
        );
        _sessionSavedAt = NowMs;
        if (IsTestMode || Checkpoint == null)
            return;
        try
        {
            Checkpoint.Save(Spotify.ClientId, SavedPlayback.DefaultFile);
        }
        catch (Exception)
        {
            if (!_saveFailureReported && !IsClosed)
                ShowToast(Translate("Couldn't save the last playback on this PC."));
            _saveFailureReported = true;
        }
    }

    internal void ForgetSession()
    {
        Checkpoint = null;
        IsSuspended = _keepsRestoredQueue = false;
        _sessionSavedAt = 0;
        if (!IsTestMode)
        {
            try
            {
                File.Delete(SavedPlayback.DefaultFile);
                File.Delete(SavedPlayback.DefaultFile + ".tmp");
            }
            catch (Exception)
            {
                ShowToast(Translate("Windows couldn't delete the last playback."));
            }
        }
    }

    internal void RestoreSession()
    {
        if (IsTestMode || !Spotify.Connected)
            return;
        Checkpoint = SavedPlayback.Load(Spotify.ClientId, SavedPlayback.DefaultFile);
        if (ShowSession())
            RunAndReport(() => LikedSongs.LoadAsync([CurrentTrack]));
    }

    internal bool ShowSession()
    {
        if (Checkpoint == null || !Spotify.Connected)
            return false;
        var state = Checkpoint;
        InvalidatePlayback();
        PendingChange = null;
        ClearShuffle();
        PreviousTrack = null;
        IsSuspended = _keepsRestoredQueue = true;
        Upcoming.Clear();
        Upcoming.AddRange(state.Next);
        QueueOwnerId = state.Track.Id;
        Source = new(
            string.IsNullOrEmpty(state.Source) ? Translate("Last session") : state.Source,
            null,
            [state.Track, .. state.Next],
            ListPath: state.ListPath
        );
        SetPlaybackState(state.Track, state.PositionMs, false);
        Host.PrepareCovers(state.Next.Take(3));
        return true;
    }

    internal void SuspendSession()
    {
        if (IsSuspended)
            return;
        if (PendingChange == null && CurrentTrack != null)
            SaveSession(true);
        PendingChange = null;
        if (!ShowSession())
        {
            SetPlaybackState(null, 0, false);
            Upcoming.Clear();
            QueueOwnerId = "";
        }
    }

    private async Task ResumeSessionAsync()
    {
        if (_isResuming || IsSendingCommand || CurrentTrack == null)
            return;
        _isResuming = true;
        int sessionEpoch = Spotify.SessionEpoch;
        try
        {
            var track = CurrentTrack;
            var tail = Upcoming.Take(SavedPlayback.MaxQueuedTracks).ToList();
            int start = ProgressMs;
            if (track.Duration > 0 && track.Duration - start < 1000)
                start = 0;
            await SendCommandAsync("/play", "PUT", GetContinueCommand(track, tail, start));
            if (IsClosed || sessionEpoch != Spotify.SessionEpoch || CurrentTrack?.Id != track.Id)
                return;
            IsSuspended = false;
            _keepsRestoredQueue = true;
            PendingShuffle = null;
            QueueOwnerId = track.Id;
            SetPlaybackState(track, start, true);
            ConfirmedAt = NowMs;
            NextPollAt = NowMs + 850;
        }
        finally
        {
            _isResuming = false;
        }
    }
}
