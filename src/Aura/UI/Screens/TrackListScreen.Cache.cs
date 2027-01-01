namespace Aura;

/// <summary>
/// Remembers the lists already seen, so that opening one again shows it at once. Spotify is
/// asked afterwards, and only a real change replaces what is on screen.
/// </summary>
internal sealed partial class TrackListScreen
{
    private const int MaxTrackLists = 16;
    internal const int TrackListFreshMs = 60000;
    internal long TracksReadAt { get; set; }
    private DateTime _tracksReadOn;

    internal sealed record TrackList(
        List<Song> Tracks,
        int Offset,
        int Total,
        bool HasMore,
        long ReadAt,
        // Only for the playlists of Spotify, which can be from another day.
        DateTime ReadOn = default
    );

    internal Dictionary<string, TrackList> TrackLists { get; } = [];

    internal static string GetListKey(Page page, MediaItem item) => page + ":" + item?.Id;

    internal void Remember()
    {
        if (!MainWindow.IsListPage(Window.Page) || Window.Tracks.Count == 0)
            return;
        if (TrackLists.Count >= MaxTrackLists)
            TrackLists.Remove(TrackLists.MinBy(list => list.Value.ReadAt).Key);
        TrackLists[GetListKey(Window.Page, Window.CurrentItem)] = new(
            Window.Tracks.ToList(),
            Window.TrackOffset,
            TrackTotal,
            Window.HasMoreTracks,
            TracksReadAt,
            _tracksReadOn
        );
    }

    internal bool Restore()
    {
        if (
            !MainWindow.IsListPage(Window.Page)
            || FindTrackList(Window.Page, Window.CurrentItem) is not { } list
        )
            return false;
        Window.Tracks.Clear();
        Window.Tracks.AddRange(list.Tracks);
        Window.TrackOffset = list.Offset;
        TrackTotal = list.Total;
        Window.HasMoreTracks = list.HasMore;
        TracksReadAt = list.ReadAt;
        _tracksReadOn = list.ReadOn;
        return true;
    }

    internal async Task RefreshAsync()
    {
        if (IsSpotifyList || NowMs - TracksReadAt < TrackListFreshMs)
            return;
        int generation = Window.PageGeneration;
        JsonNode result;
        try
        {
            result = await Spotify.SendAsync(Window.GetTrackPagePath(0));
        }
        catch (Exception ex)
            when (ex
                    is InvalidOperationException
                        or HttpRequestException
                        or OperationCanceledException
            )
        {
            // The remembered list stays on screen.
            return;
        }
        if (generation != Window.PageGeneration || IsDisposed || Window.IsLoadingTracks)
            return;
        TracksReadAt = NowMs;
        var firstPage = SpotifyClient.ParseTracks(result).ToList();
        var first = firstPage.Select(track => track.Id).ToList();
        bool isSame =
            GetNumber(result, "total", TrackTotal) == TrackTotal
            && first.SequenceEqual(Window.Tracks.Take(first.Count).Select(track => track.Id));
        if (isSame)
            return;
        int total = GetNumber(result, "total", TrackTotal);
        if (
            Window.Page == Page.Liked
            && LikedSongs.MergeFirstPage(Window.Tracks, TrackTotal, firstPage, total)
                is List<Song> merged
        )
        {
            foreach (var track in firstPage)
                LikedSongs.Remember(track, true);
            Window.TrackOffset += total - TrackTotal;
            TrackTotal = LikedSongs.Total = total;
            Window.Tracks.Clear();
            Window.Tracks.AddRange(merged);
            SaveLiked();
            Invalidate();
            return;
        }
        Window.Tracks.Clear();
        Window.TrackOffset = 0;
        Window.AddTrackPage(result);
        Invalidate();
    }

    /// <summary>The whole list of this PC, the first time that the page opens.</summary>
    internal async Task<bool> RestoreSavedLikedAsync()
    {
        if (Window.Page != Page.Liked || IsTestMode)
            return false;
        int generation = Window.PageGeneration;
        // Otherwise the page would say for a moment that there are no songs.
        Window.IsLoadingTracks = true;
        var saved = await Task.Run(LikedSongs.ReadSaved);
        if (generation != Window.PageGeneration || IsDisposed)
            return false;
        Window.IsLoadingTracks = false;
        if (saved?.Tracks is not { Count: > 0 })
            return false;
        Window.Tracks.Clear();
        Window.Tracks.AddRange(saved.Tracks);
        Window.TrackOffset = Window.Tracks.Count;
        TrackTotal = LikedSongs.Total = saved.Total;
        Window.HasMoreTracks = false;
        // Old enough for the first page to be checked now.
        TracksReadAt = NowMs - TrackListFreshMs;
        Invalidate();
        return true;
    }

    /// <summary>The songs appear as they are read, without scrolling to the end.</summary>
    internal void ShowLikedProgress(LikedReader.Progress progress)
    {
        if (
            Window.Page != Page.Liked
            || Window.IsLoadingTracks
            || progress.Offset <= Window.TrackOffset
        )
            return;
        Window.Tracks.Clear();
        Window.Tracks.AddRange(progress.Tracks);
        Window.TrackOffset = progress.Offset;
        TrackTotal = LikedSongs.Total = progress.Total;
        Window.HasMoreTracks = progress.Offset < progress.Total;
    }

    /// <summary>Saves the list once it is complete.</summary>
    internal void SaveLiked()
    {
        if (Window.Page != Page.Liked || Window.HasMoreTracks || Window.Tracks.Count == 0)
            return;
        int total = TrackTotal;
        var tracks = Window.Tracks.ToList();
        RunAndReport(() => LikedSongs.SaveAsync(total, tracks));
    }
}
