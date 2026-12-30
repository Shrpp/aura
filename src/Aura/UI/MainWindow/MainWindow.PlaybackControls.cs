namespace Aura;

internal sealed partial class MainWindow
{
    private const int VolumeStep = 5;
    private const int RepeatTrack = 2;

    /// <summary>After this time, Previous returns to the start of the same song.</summary>
    private const int RestartTrackMs = 2500;

    private int _repeatMode;
    private int _volume = 70;
    private int _lastVolume = 70;
    private int _volumeTicket;
    private RectangleF _volumeArea;
    private bool _spotifyShuffle;

    private async Task PlayFromListAsync(Song track, List<Song> source, int index)
    {
        if (source == _upcoming)
        {
            await PlayFromQueueAsync(track, index);
            return;
        }
        RememberSearch();
        string context = _page is Page.Playlist or Page.Album
            ? "spotify:" + (_page == Page.Playlist ? "playlist" : "album") + ":" + _currentItem.Id
            : null;
        PlaybackSource playback = new PlaybackSource(GetPageCaption(), context, source.ToList());
        if (
            _settings.ContinuesWithRecommendations
            && _page is Page.Search or Page.Artist
            && _prefersLocalOutput
            && IsReceiverRunning
        )
            await PlayWithRecommendationsAsync(playback, index);
        else
            await PlaySourceAsync(playback, index);
    }

    private async Task SkipTrackAsync(int direction)
    {
        if (_isSuspended)
        {
            if (direction > 0 && _upcoming.Count > 0)
                await PlaySourceAsync(new(Translate("Last session"), null, _upcoming.ToList()), 0);
            else if (direction < 0)
                await SeekAsync(0);
            else
                ShowToast(Translate("No songs left in the saved queue."));
            return;
        }
        if (direction < 0 && HasPendingQueue && ProgressMs >= RestartTrackMs)
        {
            // Spotify would do the same, but Aura would forget the order that waits.
            await SeekAsync(0);
            return;
        }
        var skipped = _currentTrack;
        int skippedAtMs = ProgressMs;
        if (direction > 0 && skipped != null)
        {
            Taste.RecordSkip(skipped, skippedAtMs, DateTimeOffset.UtcNow);
            SaveTaste();
            if (HasPendingQueue)
            {
                await PlayPendingQueueAsync();
                return;
            }
            if (skippedAtMs < ListeningTaste.EarlySkipMs && await TryReplanDjAsync(skipped))
                return;
        }
        ClearShuffle();
        await SendPlayerCommandAsync(direction < 0 ? "/previous" : "/next", "POST");
    }

    private async Task TogglePlaybackAsync()
    {
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        if (_isSendingCommand || _isResuming || IsWaitingForTrack)
            return;
        if (_currentTrack == null && !ShowSession())
        {
            Navigate(Page.Playlists);
            return;
        }
        if (_isSuspended)
        {
            await ResumeSessionAsync();
            return;
        }
        bool wasPlaying = _isPlaying;
        // The button answers at once. Spotify takes a moment to confirm.
        ShowPlaying(!wasPlaying);
        try
        {
            await SendPlayerCommandAsync(wasPlaying ? "/pause" : "/play");
        }
        catch (PlaybackDeniedException) when (!wasPlaying && _currentTrack != null)
        {
            ShowPlaying(false);
            SuspendSession();
            await ResumeSessionAsync();
            return;
        }
        catch
        {
            ShowPlaying(wasPlaying);
            throw;
        }
        SaveSession(true);
    }

    private void ShowPlaying(bool isPlaying)
    {
        _positionMs = ProgressMs;
        _positionUpdatedAt = NowMs;
        _isPlaying = isPlaying;
        Invalidate();
    }

    private async Task SeekAsync(int targetMs)
    {
        if (_currentTrack == null)
            return;
        targetMs = Math.Clamp(targetMs, 0, Math.Max(0, _currentTrack.Duration - 1));
        int previousMs = ProgressMs;
        _positionMs = targetMs;
        _positionUpdatedAt = NowMs;
        Invalidate();
        try
        {
            if (!_isSuspended)
                await SendPlayerCommandAsync("/seek?position_ms=" + targetMs);
        }
        catch
        {
            _positionMs = previousMs;
            _positionUpdatedAt = NowMs;
            throw;
        }
        ResumeLyricsFollow();
        SaveSession(true);
    }

    /// <summary>The wheel sends many small changes, so Spotify only receives the last one.</summary>
    private async Task ChangeVolumeAsync(int change)
    {
        if (!_spotify.Connected)
            return;
        int target = Math.Clamp(_volume + change, 0, 100);
        _volume = target;
        Invalidate();
        int ticket = ++_volumeTicket;
        await Task.Delay(180);
        if (ticket == _volumeTicket && !IsDisposed)
            await SetVolumeAsync(target);
    }

    private int _wantedVolume = -1;
    private Task _volumeFollower = Task.CompletedTask;

    /// <summary>
    /// Changes the volume while the slider moves. Only on this PC, because on other devices every
    /// step would spend a request to Spotify.
    /// </summary>
    private void FollowVolume(int percent)
    {
        if (!CanControlLocally || percent == _volume && _volumeFollower.IsCompleted)
            return;
        _wantedVolume = percent;
        if (_volumeFollower.IsCompleted)
            _volumeFollower = FollowVolumeAsync();
    }

    /// <summary>One order at a time. The values in between are skipped if Soloist is slower.</summary>
    private async Task FollowVolumeAsync()
    {
        try
        {
            while (_wantedVolume >= 0 && _wantedVolume != _volume && !IsDisposed)
            {
                int percent = _wantedVolume;
                if (!await _receiver.TryControlActiveAsync("/volume?volume_percent=" + percent))
                    return;
                _volume = percent;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            // The order sent on release explains what happens.
        }
    }

    private async Task SetVolumeAsync(int percent)
    {
        // An older value must not arrive after this one.
        _wantedVolume = -1;
        await _volumeFollower;
        percent = Math.Clamp(percent, 0, 100);
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        int previous = _volume;
        _volume = percent;
        Invalidate();
        try
        {
            await SendPlayerCommandAsync("/volume?volume_percent=" + percent);
        }
        catch
        {
            _volume = previous;
            throw;
        }
        if (percent > 0)
            _lastVolume = percent;
    }

    private async Task CycleRepeatModeAsync()
    {
        int nextMode = (_repeatMode + 1) % 3;
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        int previousMode = _repeatMode;
        _repeatMode = nextMode;
        Invalidate();
        try
        {
            await SendPlayerCommandAsync(
                "/repeat?state=" + new[] { "off", "context", "track" }[nextMode]
            );
        }
        catch
        {
            _repeatMode = previousMode;
            throw;
        }
    }
}
