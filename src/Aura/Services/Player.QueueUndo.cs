namespace Aura;

/// <summary>
/// Takes back the changes to the queue. They last as long as the song that plays, because the
/// next one starts with the new queue already in Spotify.
/// </summary>
internal sealed partial class Player
{
    private sealed record QueueState(
        List<Song> Upcoming,
        List<Song> Pending,
        int AddedToPending,
        PlaybackSource Source,
        string ShuffledTrackId,
        bool IsEdited,
        bool WasSpotifyShuffling
    );

    private readonly Stack<QueueState> _queueChanges = new();

    private void RememberQueue(List<Song> upcoming)
    {
        // Its button would now undo this change and not the one it describes.
        Host.HideToast();
        _queueChanges.Push(
            new(
                [.. upcoming],
                PendingShuffle,
                _addedToPendingQueue,
                Source,
                ShuffledTrackId,
                IsQueueEdited,
                SpotifyShuffle
            )
        );
    }

    /// <returns>False when there is nothing to undo.</returns>
    internal bool UndoQueueChange()
    {
        if (IsReordering || CurrentTrack == null || !_queueChanges.TryPop(out var state))
            return false;
        _shuffleTicket++;
        ShowShuffledQueue(CurrentTrack.Id, state.Upcoming);
        Source = state.Source;
        _addedToPendingQueue = state.AddedToPending;
        if (state.Pending == null && state.WasSpotifyShuffling)
            // The change turned off Spotify's shuffle, so only Aura knows this order now.
            PendingShuffle = state.Upcoming;
        else
        {
            PendingShuffle = state.Pending;
            ShuffledTrackId = state.ShuffledTrackId;
            IsQueueEdited = state.IsEdited;
        }
        SaveSession(true);
        return true;
    }
}
