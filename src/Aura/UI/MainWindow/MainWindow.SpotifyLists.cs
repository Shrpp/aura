namespace Aura;

internal sealed partial class MainWindow
{
    internal bool IsSpotifyList =>
        Page == Page.Playlist && SpotifyLists.IsOwnedBySpotify(CurrentItem.Id);

    /// <summary>
    /// Plays the whole playlist without knowing its tracks. Spotify reveals them in the queue
    /// once it sounds, and then Aura can list them.
    /// </summary>
    internal async Task PlayWholeListAsync(MediaItem item, Page page)
    {
        string uri = $"spotify:{GetLinkKind(page)}:{item.Id}";
        int sessionEpoch = Spotify.SessionEpoch;
        bool usesLocalConnection = false;
        ClearShuffle();
        await SendPlayerCommandAsync("/play", startsList: true, transmit: async () =>
        {
            usesLocalConnection =
                SoloistScreen.PrefersLocalOutput
                && DevicesScreen.IsReceiverRunning
                && await Receiver.TryPlayAsync(uri);
            if (!usesLocalConnection)
                await TransmitCommandAsync("/play", "PUT", new { context_uri = uri });
        });
        if (IsDisposed || sessionEpoch != Spotify.SessionEpoch || !Spotify.Connected)
            return;
        PlaybackSource source = new PlaybackSource(item.Name, uri, []);
        Source = source;
        if (IsTestMode || page != Page.Playlist)
            return;
        if (SpotifyLists.IsOwnedBySpotify(item.Id))
            RunAndReport(() => RevealTracksAsync(source, item, usesLocalConnection));
        else
            RunAndReport(() => LoadSourceTracksAsync(source, item.Id));
    }

    private async Task RevealTracksAsync(
        PlaybackSource source,
        MediaItem item,
        bool usesLocalConnection
    )
    {
        // The first answers can hold only a few tracks, so every one is read and the longest stays.
        int[] delaysMs = [900, 1500, 3000, 5000];
        for (int attempt = 0; attempt < delaysMs.Length; attempt++)
        {
            await Task.Delay(delaysMs[attempt]);
            if (IsDisposed || Source != source)
                return;
            if (CurrentTrack == null)
                continue;
            List<Song> next = usesLocalConnection ? await ReadContextTracksAsync() : [];
            if (IsDisposed || Source != source || CurrentTrack == null)
                return;
            if (next.Count == 0)
            {
                // Without Soloist only the Web API knows. One more read is enough and saves quota.
                if (attempt == 1)
                    await ReadQueueAsync(false);
                if (IsDisposed || Source != source || CurrentTrack == null)
                    return;
                if (_queueOwnerId == CurrentTrack.Id)
                    next = Upcoming.ToList();
            }
            if (next.Count > 0)
                AddRevealedTracks(source, item, next, attempt == delaysMs.Length - 1);
        }
    }

    /// <summary>
    /// Keeps the longest answer, because an early one can be incomplete. A list already known
    /// stays on screen until the new one is whole.
    /// </summary>
    private void AddRevealedTracks(
        PlaybackSource source,
        MediaItem item,
        List<Song> next,
        bool isLastAnswer = false
    )
    {
        // The user may have skipped tracks since the previous answer.
        int index = Math.Max(0, source.Items.FindIndex(track => track.Id == CurrentTrack.Id));
        List<Song> tracks = [.. source.Items.Take(index), CurrentTrack, .. next];
        if (tracks.Count < source.Items.Count)
            tracks = source.Items.ToList();
        bool isNew = !HaveSameTracks(tracks, source.Items);
        if (isNew)
        {
            source.Items.Clear();
            source.Items.AddRange(tracks);
            CompleteShownQueue();
        }
        List<Song> known = TrackListScreen.FindTrackList(Page.Playlist, item)?.Tracks ?? [];
        // A chart can lose some songs, but one that lost most of them is a partial answer.
        bool isWhole =
            tracks.Count >= known.Count || isLastAnswer && tracks.Count > known.Count / 2;
        if (isWhole && (isNew || !HaveSameTracks(tracks, known)))
            ShowRevealedTracks(item, tracks);
    }

    private static bool HaveSameTracks(List<Song> first, List<Song> second) =>
        first.Select(track => track.Id).SequenceEqual(second.Select(track => track.Id));

    private async Task<List<Song>> ReadContextTracksAsync()
    {
        try
        {
            return await Receiver.GetContextTracksAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            // The queue of the Web API is shorter but still useful.
            return [];
        }
    }

    private void ShowRevealedTracks(MediaItem item, List<Song> tracks)
    {
        TrackListScreen.SaveChart(item.Id, tracks);
        TrackListScreen.TrackLists[TrackListScreen.GetListKey(Page.Playlist, item)] = new(
            tracks,
            tracks.Count,
            tracks.Count,
            false,
            NowMs,
            DateTime.Now
        );
        if (Page == Page.Playlist && CurrentItem.Id == item.Id)
        {
            TrackListScreen.Restore();
            RunAndReport(() => LikedSongs.LoadAsync(tracks.Take(50).ToList()));
        }
        Invalidate();
    }
}
