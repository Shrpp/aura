namespace Aura;

/// <summary>
/// Removes and moves songs of the queue. Spotify has no order for that, so the new queue waits
/// for the end of the song and is sent whole.
/// </summary>
internal sealed partial class Player
{
    private const int MaxSentTracks = 78;
    internal bool IsQueueEdited { get; private set; }

    /// <summary>The user is moving a song, so the queue must not change.</summary>
    internal bool IsReordering { get; set; }

    internal bool IsQueueShuffled => ShuffledTrackId != "" && !IsQueueEdited;

    internal void PlayNext(int index)
    {
        if (index <= 0 || index >= Upcoming.Count)
            return;
        var order = Upcoming.ToList();
        var track = order[index];
        order.RemoveAt(index);
        order.Insert(0, track);
        RunAndReport(() => ApplyQueueAsync(order));
    }

    /// <param name="previous">The queue before the change, if it no longer is the shown one.</param>
    internal async Task ApplyQueueAsync(List<Song> order, List<Song> previous = null)
    {
        string id = CurrentTrack?.Id;
        if (id == null)
            return;
        RememberQueue(previous ?? Upcoming);
        order = CompleteWithSource(order);
        _shuffleTicket++;
        IsQueueEdited = true;
        PlaybackSource source = Source;
        if (source != null)
        {
            // Without the address of the playlist, a removed song does not return when the user
            // jumps to another one. The DJ goes on from this same list.
            int current = source.Items.FindIndex(track => track.Id == id);
            Source = source with
            {
                ContextUri = null,
                ListPath = null,
                Items = [.. source.Items.Take(current + 1), .. order],
                FollowsQueue = true,
            };
        }
        await HoldQueueAsync(id, order);
    }

    /// <summary>
    /// Spotify only tells the next 20 songs. Without the rest of the playlist, the music would
    /// stop after them.
    /// </summary>
    private List<Song> CompleteWithSource(List<Song> order)
    {
        int current = Source?.Items.FindIndex(track => track.Id == CurrentTrack.Id) ?? -1;
        if (current >= 0 && ShuffledTrackId == "" && !SpotifyShuffle)
        {
            var visible = Upcoming.Select(track => track.RecordingKey).ToHashSet();
            var hidden = Source
                .Items.Skip(current + 1)
                .Where(track => !visible.Contains(track.RecordingKey));
            order = [.. order, .. hidden];
        }
        return order.Take(MaxSentTracks).ToList();
    }

    internal async Task AddToQueueAsync(List<Song> tracks)
    {
        var added = tracks.Take(TrackListScreen.MaxQueuedAtOnce).ToList();
        if (added.Count == 0)
            return;
        if (!TryAddToPendingQueue(added))
        {
            // Only the last one reads the queue again.
            foreach (var track in added.SkipLast(1))
                await TransmitCommandAsync(GetQueueCommand(track), "POST", null);
            await SendCommandAsync(GetQueueCommand(added[^1]), "POST");
        }
        if (added.Count > 1)
            ShowToast(string.Format(Translate("{0} songs added to the queue."), added.Count), 4);
    }

    private static string GetQueueCommand(Song track) =>
        "/queue?uri=" + Uri.EscapeDataString(track.Id);

    internal async Task AddToQueueAsync(Song track)
    {
        if (TryAddToPendingQueue([track]))
            ShowToast(Translate("Added to the queue."), 4);
        else
            await SendCommandAsync(GetQueueCommand(track), "POST");
    }
}
