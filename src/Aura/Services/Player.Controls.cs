namespace Aura;

internal sealed partial class Player
{
    internal const int VolumeStep = 5;
    internal const int RepeatTrack = 2;

    /// <summary>After this time, Previous returns to the start of the same song.</summary>
    private const int RestartTrackMs = 2500;
    private int _volumeTicket;
    private int _wantedVolume = -1;
    internal Task VolumeFollower { get; set; } = Task.CompletedTask;
    internal int RepeatMode { get; set; }

    internal int Volume { get; set; } = 70;

    internal int LastVolume { get; set; } = 70;

    internal bool SpotifyShuffle { get; set; }

    internal async Task SkipTrackAsync(int direction)
    {
        if (IsSuspended)
        {
            if (direction > 0 && Upcoming.Count > 0)
                await PlaySourceAsync(new(Translate("Last session"), null, Upcoming.ToList()), 0);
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
        var skipped = CurrentTrack;
        int skippedAtMs = ProgressMs;
        if (direction > 0 && skipped != null)
        {
            TrackSkipped?.Invoke(skipped, skippedAtMs);
            if (HasPendingQueue)
            {
                await PlayPendingQueueAsync();
                return;
            }
            if (
                skippedAtMs < ListeningTaste.EarlySkipMs
                && ReplanAfterSkip != null
                && await ReplanAfterSkip(skipped)
            )
                return;
        }
        ClearShuffle();
        await SendCommandAsync(direction < 0 ? "/previous" : "/next", "POST");
    }

    internal async Task TogglePlaybackAsync()
    {
        if (!Spotify.Connected)
        {
            Host.AskToSignIn();
            return;
        }
        if (IsSendingCommand || _isResuming || IsWaitingForTrack)
            return;
        if (CurrentTrack == null && !ShowSession())
        {
            Host.AskForMusic();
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
            await SendCommandAsync(wasPlaying ? "/pause" : "/play");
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

    /// <summary>Waits for an order on its way, instead of being ignored like a second click.</summary>
    internal async Task PauseAsync()
    {
        if (!IsPlaying)
            return;
        ShowPlaying(false);
        try
        {
            await SendCommandAsync("/pause");
            // The order that was on its way may have started another song.
            ShowPlaying(false);
        }
        catch
        {
            ShowPlaying(true);
            throw;
        }
        SaveSession(true);
    }

    private void ShowPlaying(bool isPlaying)
    {
        PositionMs = ProgressMs;
        PositionUpdatedAt = NowMs;
        IsPlaying = isPlaying;
        Invalidate();
    }

    internal async Task SeekAsync(int targetMs)
    {
        if (CurrentTrack == null)
            return;
        targetMs = Math.Clamp(targetMs, 0, Math.Max(0, CurrentTrack.Duration - 1));
        int previousMs = ProgressMs;
        PositionMs = targetMs;
        PositionUpdatedAt = NowMs;
        Invalidate();
        try
        {
            if (!IsSuspended)
                await SendCommandAsync("/seek?position_ms=" + targetMs);
        }
        catch
        {
            PositionMs = previousMs;
            PositionUpdatedAt = NowMs;
            throw;
        }
        Sought?.Invoke();
        SaveSession(true);
    }

    /// <summary>
    /// The wheel sends many small changes, so Spotify only receives the last one.
    /// </summary>
    internal async Task ChangeVolumeAsync(int change)
    {
        if (!Spotify.Connected)
            return;
        int target = Math.Clamp(Volume + change, 0, 100);
        Volume = target;
        Invalidate();
        int ticket = ++_volumeTicket;
        await Task.Delay(180);
        if (ticket == _volumeTicket && !IsClosed)
            await SetVolumeAsync(target);
    }

    /// <summary>
    /// Changes the volume while the slider moves. Only on this PC, because on other devices every
    /// step would spend a request to Spotify.
    /// </summary>
    internal void FollowVolume(int percent)
    {
        if (!CanControlLocally || percent == Volume && VolumeFollower.IsCompleted)
            return;
        _wantedVolume = percent;
        if (VolumeFollower.IsCompleted)
            VolumeFollower = FollowVolumeAsync();
    }

    /// <summary>
    /// One order at a time. The values in between are skipped if Soloist is slower.
    /// </summary>
    private async Task FollowVolumeAsync()
    {
        try
        {
            while (_wantedVolume >= 0 && _wantedVolume != Volume && !IsClosed)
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
        await VolumeFollower;
        percent = Math.Clamp(percent, 0, 100);
        if (!Spotify.Connected)
        {
            Host.AskToSignIn();
            return;
        }
        int previous = Volume;
        Volume = percent;
        Invalidate();
        try
        {
            await SendCommandAsync("/volume?volume_percent=" + percent);
        }
        catch
        {
            Volume = previous;
            throw;
        }
        RememberVolume(Output.Name == SoloistReceiver.DeviceName);
    }

    /// <summary>The slider is right before Soloist says its volume.</summary>
    internal void ShowReceiverVolume()
    {
        Volume = Math.Clamp(Settings.ReceiverVolume, 0, 100);
        RememberVolume(false);
    }

    private void RememberVolume(bool isReceiver)
    {
        if (Volume > 0)
            LastVolume = Volume;
        // The settings reach the disk when the window closes.
        if (isReceiver)
            Settings.ReceiverVolume = Volume;
    }

    internal async Task CycleRepeatModeAsync()
    {
        int nextMode = (RepeatMode + 1) % 3;
        if (!Spotify.Connected)
        {
            Host.AskToSignIn();
            return;
        }
        int previousMode = RepeatMode;
        RepeatMode = nextMode;
        Invalidate();
        try
        {
            await SendCommandAsync(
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
