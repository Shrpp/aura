namespace Aura;

/// <summary>
/// A shuffled or edited queue waits for the song to end. Spotify can only change what follows by
/// loading the current song again, which cuts the sound. Until then, only Aura knows the order.
/// </summary>
internal sealed partial class Player
{
    /// <summary>
    /// The main clock ticks once per second, so the change gets ready before its time.
    /// </summary>
    private const int PendingQueueLeadMs = 2000;
    internal List<Song> PendingShuffle { get; set; }
    private int _addedToPendingQueue;
    internal bool IsAwaitingTrackEnd { get; set; }
    private bool HasPendingQueue =>
        PendingShuffle != null && CurrentTrack != null && CurrentTrack.Id == ShuffledTrackId;

    private int RemainingMs => CurrentTrack.Duration - ProgressMs;

    private async Task HoldQueueAsync(string id, List<Song> order)
    {
        PendingShuffle = order;
        _addedToPendingQueue = 0;
        ShowShuffledQueue(id, order);
        SaveSession(true);
        if (!SpotifyShuffle)
            return;
        // Otherwise Spotify would shuffle the new order again. This does not cut the sound.
        await SendCommandAsync("/shuffle?state=false");
        SpotifyShuffle = false;
    }

    /// <summary>Songs added by hand go first, in the order in which they were added.</summary>
    internal bool TryAddToPendingQueue(List<Song> tracks)
    {
        if (!HasPendingQueue)
            return false;
        RememberQueue(Upcoming);
        List<Song> order = [.. PendingShuffle];
        order.InsertRange(Math.Min(_addedToPendingQueue, order.Count), tracks);
        _addedToPendingQueue += tracks.Count;
        PendingShuffle = order.Take(MaxSentTracks).ToList();
        ShowShuffledQueue(CurrentTrack.Id, PendingShuffle);
        SaveSession(true);
        return true;
    }

    /// <summary>Called every second.</summary>
    internal void CheckPendingQueue()
    {
        if (!IsAwaitingTrackEnd && CanSendPendingQueue(PendingQueueLeadMs))
            RunAndReport(SendPendingQueueAtEndAsync);
    }

    private bool CanSendPendingQueue(int leadMs) =>
        HasPendingQueue
        && IsPlaying
        && !IsSendingCommand
        && CurrentTrack.Duration > 0
        && RemainingMs <= leadMs
        && RepeatMode != RepeatTrack
        // The music stops at the end of this song, and the queue waits for its return.
        && SleepMinutes != SleepAfterTrack;

    private async Task SendPendingQueueAtEndAsync()
    {
        IsAwaitingTrackEnd = true;
        try
        {
            await Task.Delay(Math.Max(0, RemainingMs - PlayCommandLatencyMs));
            // The user may have paused or moved the position. The clock tries again.
            if (IsClosed || !CanSendPendingQueue(2 * PlayCommandLatencyMs))
                return;
            TrackEnded?.Invoke(CurrentTrack, CurrentTrack.Duration);
            await PlayPendingQueueAsync();
        }
        finally
        {
            IsAwaitingTrackEnd = false;
        }
    }

    /// <summary>Spotify went on with the old queue before Aura could send the new one.</summary>
    internal bool HasMissedTrackEnd(Song current) =>
        HasPendingQueue
        && !IsSameTrack(current, CurrentTrack)
        && CurrentTrack.Duration > 0
        && RunningPositionMs >= CurrentTrack.Duration - PendingQueueLeadMs;

    private async Task PlayPendingQueueAsync()
    {
        var order = PendingShuffle;
        PlaybackSource source = Source;
        bool isEdited = IsQueueEdited;
        if (order.Count == 0)
        {
            // The user emptied the queue.
            ClearShuffle();
            ShowPlaying(false);
            await SendCommandAsync("/pause");
            return;
        }
        // The song that ends goes before, so that Previous can return to it.
        await PlaySourceAsync(
            new(
                source?.Name ?? Translate("Shuffle"),
                null,
                [CurrentTrack, .. order],
                PastTracks: 1
            ),
            1
        );
        if (IsClosed || CurrentTrack?.Id != order[0].Id)
            return;
        // The whole list stays known, so the next shuffle can choose from all of it.
        Source = source;
        IsQueueEdited = isEdited;
        ShowShuffledQueue(order[0].Id, order.Skip(1).ToList());
        if (!IsTestMode)
            RunAndReport(() => ConfirmShuffledQueueAsync(_shuffleTicket, order[0].Id));
    }
}
