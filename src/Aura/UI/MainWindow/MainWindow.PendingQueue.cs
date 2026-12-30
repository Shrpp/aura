namespace Aura;

/// <summary>
/// A shuffled or edited queue waits for the song to end. Spotify can only change what follows by
/// loading the current song again, which cuts the sound. Until then, only Aura knows the order.
/// </summary>
internal sealed partial class MainWindow
{
    /// <summary>The main clock ticks once per second, so the change gets ready before its time.</summary>
    private const int PendingQueueLeadMs = 2000;

    private List<Song> _pendingShuffle;
    private int _addedToPendingQueue;
    private bool _isAwaitingTrackEnd;

    private bool HasPendingQueue =>
        _pendingShuffle != null && _currentTrack != null && _currentTrack.Id == _shuffledTrackId;

    private int RemainingMs => _currentTrack.Duration - ProgressMs;

    private async Task HoldQueueAsync(string id, List<Song> order)
    {
        _pendingShuffle = order;
        _addedToPendingQueue = 0;
        ShowShuffledQueue(id, order);
        SaveSession(true);
        if (!_spotifyShuffle)
            return;
        // Otherwise Spotify would shuffle the new order again. This does not cut the sound.
        await SendPlayerCommandAsync("/shuffle?state=false");
        _spotifyShuffle = false;
    }

    /// <summary>Songs added by hand go first, in the order in which they were added.</summary>
    private bool TryAddToPendingQueue(List<Song> tracks)
    {
        if (!HasPendingQueue)
            return false;
        List<Song> order = [.. _pendingShuffle];
        order.InsertRange(Math.Min(_addedToPendingQueue, order.Count), tracks);
        _addedToPendingQueue += tracks.Count;
        _pendingShuffle = order.Take(MaxSentTracks).ToList();
        ShowShuffledQueue(_currentTrack.Id, _pendingShuffle);
        SaveSession(true);
        return true;
    }

    /// <summary>Called every second.</summary>
    private void CheckPendingQueue()
    {
        if (!_isAwaitingTrackEnd && CanSendPendingQueue(PendingQueueLeadMs))
            RunAndReport(SendPendingQueueAtEndAsync);
    }

    private bool CanSendPendingQueue(int leadMs) =>
        HasPendingQueue
        && _isPlaying
        && !_isSendingCommand
        && _currentTrack.Duration > 0
        && RemainingMs <= leadMs
        && _repeatMode != RepeatTrack
        // The music stops at the end of this song, and the queue waits for its return.
        && _sleepMinutes != SleepAfterTrack;

    private async Task SendPendingQueueAtEndAsync()
    {
        _isAwaitingTrackEnd = true;
        try
        {
            await Task.Delay(Math.Max(0, RemainingMs - PlayCommandLatencyMs));
            // The user may have paused or moved the position. The clock tries again.
            if (IsDisposed || !CanSendPendingQueue(2 * PlayCommandLatencyMs))
                return;
            Taste.RecordEnd(_currentTrack, _currentTrack.Duration, DateTimeOffset.UtcNow);
            SaveTaste();
            await PlayPendingQueueAsync();
        }
        finally
        {
            _isAwaitingTrackEnd = false;
        }
    }

    /// <summary>Spotify went on with the old queue before Aura could send the new one.</summary>
    private bool HasMissedTrackEnd(Song current) =>
        HasPendingQueue
        && !IsSameTrack(current, _currentTrack)
        && _currentTrack.Duration > 0
        && FadePositionMs >= _currentTrack.Duration - PendingQueueLeadMs;

    private async Task PlayPendingQueueAsync()
    {
        var order = _pendingShuffle;
        var source = _playbackSource;
        bool isEdited = _isQueueEdited;
        if (order.Count == 0)
        {
            // The user emptied the queue.
            ClearShuffle();
            ShowPlaying(false);
            await SendPlayerCommandAsync("/pause");
            return;
        }
        // The song that ends goes before, so that Previous can return to it.
        await PlaySourceAsync(
            new(
                source?.Name ?? Translate("Shuffle"),
                null,
                [_currentTrack, .. order],
                PastTracks: 1
            ),
            1
        );
        if (IsDisposed || _currentTrack?.Id != order[0].Id)
            return;
        // The whole list stays known, so the next shuffle can choose from all of it.
        _playbackSource = source;
        _isQueueEdited = isEdited;
        ShowShuffledQueue(order[0].Id, order.Skip(1).ToList());
        if (!_isTestMode)
            RunAndReport(() => ConfirmShuffledQueueAsync(_shuffleTicket, order[0].Id));
    }
}
