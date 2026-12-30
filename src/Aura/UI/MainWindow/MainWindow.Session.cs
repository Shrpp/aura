namespace Aura;

internal sealed partial class MainWindow
{
    private SavedPlayback _checkpoint;
    private bool _isSuspended;
    private bool _keepsRestoredQueue;
    private bool _isResuming;
    private bool _saveFailureReported;
    private long _sessionSavedAt;

    private void SaveSession(bool force = false)
    {
        if (
            !_spotify.Connected
            || _pendingChange != null
            || !SavedPlayback.IsValidTrack(_currentTrack)
            || (!force && NowMs - _sessionSavedAt < 15000)
        )
            return;
        var queue =
            _pendingShuffle != null && _shuffledTrackId == _currentTrack.Id
                ? _pendingShuffle
                : _upcoming;
        if (_queueOwnerId != "" && _queueOwnerId != _currentTrack.Id)
            return;
        _checkpoint = SavedPlayback.Create(_currentTrack, ProgressMs, queue, _playbackSource?.Name);
        _sessionSavedAt = NowMs;
        if (_isTestMode || _checkpoint == null)
            return;
        try
        {
            _checkpoint.Save(_spotify.ClientId, SavedPlayback.DefaultFile);
        }
        catch (Exception)
        {
            if (!_saveFailureReported && !IsDisposed)
                ShowToast(Translate("Couldn't save the last playback on this PC."));
            _saveFailureReported = true;
        }
    }

    private void ForgetSession()
    {
        _checkpoint = null;
        _isSuspended = _keepsRestoredQueue = false;
        _sessionSavedAt = 0;
        if (!_isTestMode)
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

    private void RestoreSession()
    {
        if (_isTestMode || !_spotify.Connected)
            return;
        _checkpoint = SavedPlayback.Load(_spotify.ClientId, SavedPlayback.DefaultFile);
        if (ShowSession())
            RunAndReport(() => _likedSongs.LoadAsync([_currentTrack]));
    }

    private bool ShowSession()
    {
        if (_checkpoint == null || !_spotify.Connected)
            return false;
        var state = _checkpoint;
        InvalidatePlayback();
        _pendingChange = null;
        ClearShuffle();
        _previousTrack = null;
        _isSuspended = _keepsRestoredQueue = true;
        _upcoming.Clear();
        _upcoming.AddRange(state.Next);
        _queueOwnerId = state.Track.Id;
        _playbackSource = new(
            string.IsNullOrEmpty(state.Source) ? Translate("Last session") : state.Source,
            null,
            [state.Track, .. state.Next]
        );
        SetPlaybackState(state.Track, state.PositionMs, false);
        foreach (var track in state.Next.Take(3))
            RequestCover(track.Cover);
        return true;
    }

    private void SuspendSession()
    {
        if (_isSuspended)
            return;
        if (_pendingChange == null && _currentTrack != null)
            SaveSession(true);
        _pendingChange = null;
        if (!ShowSession())
        {
            SetPlaybackState(null, 0, false);
            _upcoming.Clear();
            _queueOwnerId = "";
        }
    }

    private async Task ResumeSessionAsync()
    {
        if (_isResuming || _isSendingCommand || _currentTrack == null)
            return;
        _isResuming = true;
        int sessionEpoch = _spotify.SessionEpoch;
        try
        {
            var track = _currentTrack;
            var tail = _upcoming.Take(SavedPlayback.MaxQueuedTracks).ToList();
            int start = ProgressMs;
            if (track.Duration > 0 && track.Duration - start < 1000)
                start = 0;
            await SendPlayerCommandAsync("/play", "PUT", GetContinueCommand(track, tail, start));
            if (
                IsDisposed
                || sessionEpoch != _spotify.SessionEpoch
                || _currentTrack?.Id != track.Id
            )
                return;
            _isSuspended = false;
            _keepsRestoredQueue = true;
            _pendingShuffle = null;
            _queueOwnerId = track.Id;
            SetPlaybackState(track, start, true);
            _confirmedAt = NowMs;
            _nextPollAt = NowMs + 850;
        }
        finally
        {
            _isResuming = false;
        }
    }
}
