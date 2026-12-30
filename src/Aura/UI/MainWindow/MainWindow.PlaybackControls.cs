namespace Aura;

internal sealed partial class MainWindow
{
    private const int VolumeStep = 5;
    private const int RepeatTrack = 2;

    /// <summary>After this time, Previous returns to the start of the same song.</summary>
    private const int RestartTrackMs = 2500;

    internal int RepeatMode { get; set; }
    internal int Volume { get; set; } = 70;
    internal int LastVolume { get; set; } = 70;
    private int _volumeTicket;
    internal RectangleF VolumeArea { get; set; }
    internal bool SpotifyShuffle { get; set; }

    internal async Task PlayFromListAsync(Song track, List<Song> source, int index)
    {
        if (source == Upcoming)
        {
            await PlayFromQueueAsync(track, index);
            return;
        }
        SearchScreen.Remember();
        string context = Page is Page.Playlist or Page.Album
            ? "spotify:" + (Page == Page.Playlist ? "playlist" : "album") + ":" + CurrentItem.Id
            : null;
        PlaybackSource playback = new PlaybackSource(
            TopBar.GetPageCaption(),
            context,
            source.ToList()
        );
        if (
            Settings.ContinuesWithRecommendations
            && Page is Page.Search or Page.Artist
            && SoloistScreen.PrefersLocalOutput
            && DevicesScreen.IsReceiverRunning
        )
            await PlayWithRecommendationsAsync(playback, index);
        else
            await PlaySourceAsync(playback, index);
    }

    internal async Task SkipTrackAsync(int direction)
    {
        if (IsSuspended)
        {
            if (direction > 0 && Upcoming.Count > 0)
                await PlaySourceAsync(new(Translate("Last session"), null, Upcoming.ToList()), 0);
            else if (direction < 0)
                await SeekAsync(0);
            else
                Notices.Show(Translate("No songs left in the saved queue."));
            return;
        }
        if (direction < 0 && HasPendingQueue && ProgressMs >= RestartTrackMs)
        {
            // Spotify would do the same, but Aura would forget the order that waits.
            await SeekAsync(0);
            return;
        }
        var skipped = CurrentTrack;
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

    internal async Task TogglePlaybackAsync()
    {
        if (!Spotify.Connected)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        if (IsSendingCommand || _isResuming || IsWaitingForTrack)
            return;
        if (CurrentTrack == null && !ShowSession())
        {
            Navigate(Page.Playlists);
            return;
        }
        if (IsSuspended)
        {
            await ResumeSessionAsync();
            return;
        }
        bool wasPlaying = IsPlaying;
        // The button answers at once. Spotify takes a moment to confirm.
        ShowPlaying(!wasPlaying);
        try
        {
            await SendPlayerCommandAsync(wasPlaying ? "/pause" : "/play");
        }
        catch (PlaybackDeniedException) when (!wasPlaying && CurrentTrack != null)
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
        IsPlaying = isPlaying;
        Invalidate();
    }

    internal async Task SeekAsync(int targetMs)
    {
        if (CurrentTrack == null)
            return;
        targetMs = Math.Clamp(targetMs, 0, Math.Max(0, CurrentTrack.Duration - 1));
        int previousMs = ProgressMs;
        _positionMs = targetMs;
        _positionUpdatedAt = NowMs;
        Invalidate();
        try
        {
            if (!IsSuspended)
                await SendPlayerCommandAsync("/seek?position_ms=" + targetMs);
        }
        catch
        {
            _positionMs = previousMs;
            _positionUpdatedAt = NowMs;
            throw;
        }
        NowPlayingScreen.ResumeLyricsFollow();
        SaveSession(true);
    }

    /// <summary>The wheel sends many small changes, so Spotify only receives the last one.</summary>
    private async Task ChangeVolumeAsync(int change)
    {
        if (!Spotify.Connected)
            return;
        int target = Math.Clamp(Volume + change, 0, 100);
        Volume = target;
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
    internal void FollowVolume(int percent)
    {
        if (!CanControlLocally || percent == Volume && _volumeFollower.IsCompleted)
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
            while (_wantedVolume >= 0 && _wantedVolume != Volume && !IsDisposed)
            {
                int percent = _wantedVolume;
                if (!await Receiver.TryControlActiveAsync("/volume?volume_percent=" + percent))
                    return;
                Volume = percent;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            // The order sent on release explains what happens.
        }
    }

    internal async Task SetVolumeAsync(int percent)
    {
        // An older value must not arrive after this one.
        _wantedVolume = -1;
        await _volumeFollower;
        percent = Math.Clamp(percent, 0, 100);
        if (!Spotify.Connected)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        int previous = Volume;
        Volume = percent;
        Invalidate();
        try
        {
            await SendPlayerCommandAsync("/volume?volume_percent=" + percent);
        }
        catch
        {
            Volume = previous;
            throw;
        }
        if (percent > 0)
            LastVolume = percent;
    }

    internal async Task CycleRepeatModeAsync()
    {
        int nextMode = (RepeatMode + 1) % 3;
        if (!Spotify.Connected)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        int previousMode = RepeatMode;
        RepeatMode = nextMode;
        Invalidate();
        try
        {
            await SendPlayerCommandAsync(
                "/repeat?state=" + new[] { "off", "context", "track" }[nextMode]
            );
        }
        catch
        {
            RepeatMode = previousMode;
            throw;
        }
    }
}
