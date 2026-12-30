namespace Aura;

/// <summary>
/// Remembers the lists already seen, so that opening one again shows it at once. Spotify is
/// asked afterwards, and only a real change replaces what is on screen.
/// </summary>
internal sealed partial class MainWindow
{
    private const int MaxTrackLists = 16;
    private const int TrackListFreshMs = 60000;

    private sealed record TrackList(
        List<Song> Tracks,
        int Offset,
        int Total,
        bool HasMore,
        long ReadAt,
        // Only for the playlists of Spotify, which can be from another day.
        DateTime ReadOn = default
    );

    private readonly Dictionary<string, TrackList> _trackLists = [];
    private long _tracksReadAt;
    private DateTime _tracksReadOn;

    private static string GetListKey(Page page, MediaItem item) => page + ":" + item?.Id;

    private void RememberTrackList()
    {
        if (!IsListPage(_page) || _tracks.Count == 0)
            return;
        if (_trackLists.Count >= MaxTrackLists)
            _trackLists.Remove(_trackLists.MinBy(list => list.Value.ReadAt).Key);
        _trackLists[GetListKey(_page, _currentItem)] = new(
            _tracks.ToList(),
            _trackOffset,
            _trackTotal,
            _hasMoreTracks,
            _tracksReadAt,
            _tracksReadOn
        );
    }

    private bool RestoreTrackList()
    {
        if (!IsListPage(_page) || FindTrackList(_page, _currentItem) is not { } list)
            return false;
        _tracks.Clear();
        _tracks.AddRange(list.Tracks);
        _trackOffset = list.Offset;
        _trackTotal = list.Total;
        _hasMoreTracks = list.HasMore;
        _tracksReadAt = list.ReadAt;
        _tracksReadOn = list.ReadOn;
        return true;
    }

    private async Task RefreshTrackListAsync()
    {
        if (IsSpotifyList || NowMs - _tracksReadAt < TrackListFreshMs)
            return;
        int generation = _pageGeneration;
        JsonNode result;
        try
        {
            result = await _spotify.SendAsync(GetTrackPagePath(0));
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
        if (generation != _pageGeneration || IsDisposed || _isLoadingTracks)
            return;
        _tracksReadAt = NowMs;
        var firstPage = SpotifyClient.ParseTracks(result).ToList();
        var first = firstPage.Select(track => track.Id).ToList();
        bool isSame =
            GetNumber(result, "total", _trackTotal) == _trackTotal
            && first.SequenceEqual(_tracks.Take(first.Count).Select(track => track.Id));
        if (isSame)
            return;
        int total = GetNumber(result, "total", _trackTotal);
        if (
            _page == Page.Liked
            && LikedSongs.MergeFirstPage(_tracks, _trackTotal, firstPage, total)
                is List<Song> merged
        )
        {
            foreach (var track in firstPage)
                _likedSongs.Remember(track, true);
            _trackOffset += total - _trackTotal;
            _trackTotal = _likedSongs.Total = total;
            _tracks.Clear();
            _tracks.AddRange(merged);
            SaveLiked();
            Invalidate();
            return;
        }
        _tracks.Clear();
        _trackOffset = 0;
        AddTrackPage(result);
        Invalidate();
    }

    private bool RestoreSavedLiked()
    {
        if (_page != Page.Liked)
            return false;
        var saved = _likedSongs.ReadSaved();
        if (saved?.Tracks is not { Count: > 0 })
            return false;
        _tracks.Clear();
        _tracks.AddRange(saved.Tracks);
        _trackOffset = _tracks.Count;
        _trackTotal = _likedSongs.Total = saved.Total;
        _hasMoreTracks = false;
        // Old enough for the first page to be checked now.
        _tracksReadAt = NowMs - TrackListFreshMs;
        return true;
    }

    /// <summary>Saves the list once it is complete.</summary>
    private void SaveLiked()
    {
        if (_page == Page.Liked && !_hasMoreTracks && _tracks.Count > 0)
            _likedSongs.Save(_trackTotal, _tracks.ToList());
    }
}
