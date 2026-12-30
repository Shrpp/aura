namespace Aura;

internal sealed partial class MainWindow
{
    private const int MaxListTracks = 80;

    private PlaybackSource _playbackSource;
    private int _shuffleTicket;
    private bool _isShuffling;
    private bool _queueConfirmed;
    private string _shuffledTrackId = "";
    private long _shuffleGraceUntil;
    private bool _isLoadingQueue;
    private bool _queueMismatchReported;
    private string _queueOwnerId = "";
    private int _queueTicket;
    private HashSet<string> _recommendedIds = [];

    private sealed record PlaybackSource(
        string Name,
        string ContextUri,
        List<Song> Items,
        // The user edited the queue, so its order is the order of the list.
        bool FollowsQueue = false,
        // How many earlier tracks are sent too, for Previous.
        int PastTracks = 0
    );

    private void ClearShuffle()
    {
        _pendingShuffle = null;
        _shuffledTrackId = "";
        _shuffleGraceUntil = 0;
        _shuffleTicket++;
        _isShuffling = false;
        _isQueueEdited = false;
    }

    private async Task PlaySourceAsync(PlaybackSource source, int index)
    {
        if (index < 0 || index >= source.Items.Count)
            return;
        var track = source.Items[index];
        int sessionEpoch = _spotify.SessionEpoch;
        ClearShuffle();
        if (source.ContextUri != null)
            await SendPlayerCommandAsync(
                "/play",
                "PUT",
                new { context_uri = source.ContextUri, offset = new { uri = track.Id } },
                track
            );
        else
            await SendPlayerCommandAsync("/play", "PUT", GetTrackListCommand(source, index), track);
        if (sessionEpoch == _spotify.SessionEpoch && !IsDisposed)
            _playbackSource = source;
    }

    /// <summary>
    /// Plays only the chosen track. Spotify then fills the queue with its own recommendations.
    /// </summary>
    private async Task PlayWithRecommendationsAsync(PlaybackSource source, int index)
    {
        if (index < 0 || index >= source.Items.Count)
            return;
        var track = source.Items[index];
        int sessionEpoch = _spotify.SessionEpoch;
        bool usesRecommendations = false;
        ClearShuffle();
        await SendPlayerCommandAsync("/play", selected: track, transmit: async () =>
        {
            usesRecommendations = await _receiver.TryPlayAsync(track.Id);
            if (!usesRecommendations)
                await TransmitCommandAsync("/play", "PUT", GetTrackListCommand(source, index));
        });
        if (sessionEpoch != _spotify.SessionEpoch || IsDisposed)
            return;
        _playbackSource = usesRecommendations ? null : source;
        if (usesRecommendations && !_isTestMode)
            RunAndReport(() => WaitForRecommendationsAsync(track.Id));
    }

    // Spotify adds the recommendations shortly after the track starts.
    private async Task WaitForRecommendationsAsync(string trackId)
    {
        foreach (int delayMs in new[] { 700, 1500, 3500 })
        {
            await Task.Delay(delayMs);
            if (IsDisposed || _currentTrack?.Id != trackId || _shuffledTrackId != "")
                return;
            // Soloist tells when they arrive. Only then is it worth asking Spotify.
            if ((await ReadRecommendedAsync()).Count == 0)
                continue;
            await ReadQueueAsync(false);
            return;
        }
    }

    private static object GetTrackListCommand(PlaybackSource source, int index)
    {
        // The DJ rewrites its list while it plays, so earlier tracks are sent too for Previous.
        int past = source.Name == DjSourceName ? DjPastTracks : source.PastTracks;
        int start = Math.Max(0, index - past);
        var uris = source.Items.Skip(start).Take(MaxListTracks).Select(track => track.Id).ToArray();
        return start == index
            ? new { uris }
            : new { uris, offset = new { position = index - start } };
    }

    /// <summary>Changes what follows a track while it keeps its position.</summary>
    private object GetContinueCommand(Song current, IReadOnlyList<Song> rest, int positionMs)
    {
        // Spotify ignores the position when the current track comes first in the new list. The
        // earlier track goes before it, which also lets Previous return to it. It must be another
        // track: with two copies of the current one, Spotify would play it again afterwards.
        var before = _previousTrack?.Id != current.Id ? _previousTrack : null;
        before ??= rest.LastOrDefault(track => track.Id != current.Id);
        List<Song> tracks = before == null ? [current, .. rest] : [before, current, .. rest];
        return new
        {
            uris = tracks.Select(track => track.Id).ToArray(),
            offset = new { position = before == null ? 0 : 1 },
            position_ms = positionMs,
        };
    }

    /// <summary>
    /// Spotify returns 20 tracks at most, and fewer right after a change. Only the first ones are
    /// compared because it can replace any track with another edition that has a different id.
    /// </summary>
    private static bool IsStartOf(List<Song> partial, List<Song> known)
    {
        int compared = Math.Min(3, partial.Count);
        return partial.Count < known.Count
            && partial
                .Take(compared)
                .Select(track => track.Id)
                .SequenceEqual(known.Take(compared).Select(track => track.Id));
    }

    /// <summary>
    /// Right after a list starts, Spotify may show only about four tracks. The rest comes from the
    /// list itself, as long as the answer is the start of what follows in it.
    /// </summary>
    private void CompleteQueue(string current, List<Song> result)
    {
        if (_playbackSource == null || current == null || _spotifyShuffle || _shuffledTrackId != "")
            return;
        // Without a playlist or album, Spotify only received the first tracks of a long list.
        bool playsWholeList =
            _playbackSource.ContextUri != null
            || _playbackSource.Name == DjSourceName
            || _playbackSource.Items.Count <= MaxListTracks;
        int index = _playbackSource.Items.FindIndex(track => track.Id == current);
        if (!playsWholeList || index < 0)
            return;
        var tail = _playbackSource.Items.Skip(index + 1).ToList();
        if (IsStartOf(result, tail))
            result.AddRange(tail.Skip(result.Count));
    }

    /// <summary>The tracks of the list can arrive after the queue was read.</summary>
    private void CompleteShownQueue()
    {
        if (_currentTrack != null && _queueOwnerId == _currentTrack.Id)
            CompleteQueue(_currentTrack.Id, _upcoming);
    }

    private bool IsRecommended(Song track) => _recommendedIds.Contains(track.Id);

    /// <summary>Where the recommended tail of the queue starts, or the queue length if none.</summary>
    private int FindRecommendedStart()
    {
        int start = _upcoming.Count;
        while (start > 0 && IsRecommended(_upcoming[start - 1]))
            start--;
        return start;
    }

    private async Task PlayFromQueueAsync(Song track, int queueIndex)
    {
        if (queueIndex < 0 || queueIndex >= _upcoming.Count || _upcoming[queueIndex].Id != track.Id)
            return;
        PlaybackSource source = _playbackSource;
        if (
            (source?.Name == DjSourceName || source?.FollowsQueue == true)
            && source.Items.FindIndex(t => t.Id == track.Id) is int djAt
            && djAt >= 0
        )
        {
            await PlaySourceAsync(source, djAt);
            return;
        }
        var snapshot = _upcoming.Skip(queueIndex).ToList();
        if (
            _shuffledTrackId == ""
            && source?.ContextUri != null
            && source.Items.FindIndex(t => t.Id == track.Id) is int index
            && index >= 0
        )
        {
            await PlaySourceAsync(source, index);
            return;
        }
        await PlaySourceAsync(new(Translate("Queue"), null, snapshot), 0);
    }

    private static List<Song> ShuffleTracks(
        IEnumerable<Song> songs,
        string currentId,
        string avoidFirstId,
        int count = 40
    )
    {
        var pool = songs
            .Where(track => track.Id != currentId)
            .DistinctBy(track => track.Id)
            .ToList();
        var result = new List<Song>();
        while (pool.Count > 0 && result.Count < count)
        {
            int first = Random.Shared.Next(pool.Count);
            int chosen = first;
            for (int step = 0; step < pool.Count; step++)
            {
                int candidate = (first + step) % pool.Count;
                if (
                    result.Count == 0
                        ? pool[candidate].Id != avoidFirstId
                        : pool[candidate].Artist != result[^1].Artist
                )
                {
                    chosen = candidate;
                    break;
                }
            }
            result.Add(pool[chosen]);
            pool.RemoveAt(chosen);
        }
        return result;
    }

    private async Task<List<Song>> LoadShufflePoolAsync(bool favorites, int sessionEpoch)
    {
        var pool = new List<Song>();
        var paths = new List<string> { "me/tracks?limit=50&offset=0" };
        if (!favorites)
            paths.AddRange(
                _library
                    .Playlists.Items.OrderBy(_ => Random.Shared.Next())
                    .Take(3)
                    .Select(item => "playlists/" + item.Id + "/items?limit=50&offset=0")
            );
        foreach (var path in paths)
        {
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                throw new OperationCanceledException();
            try
            {
                pool.AddRange(SpotifyClient.ParseTracks(await _spotify.SendAsync(path)));
            }
            catch (InvalidOperationException) when (path.StartsWith("playlists/")) { }
        }
        return pool;
    }

    private void ShowShuffledQueue(string id, List<Song> order)
    {
        _queueConfirmed = false;
        _queueTicket++;
        _shuffledTrackId = _queueOwnerId = id;
        _shuffleGraceUntil = NowMs + 5000;
        _upcoming.Clear();
        _upcoming.AddRange(order);
        _showingSourceList = false;
        if (!_isQueueEdited)
            _overlayScroll = 0;
        foreach (var track in order.Take(3))
            RequestCover(track.Cover);
        Invalidate();
    }

    private async Task ConfirmShuffledQueueAsync(int ticket, string id)
    {
        foreach (int wait in new[] { 550, 1400, 3400 })
        {
            await Task.Delay(wait);
            if (
                IsDisposed
                || ticket != _shuffleTicket
                || _currentTrack?.Id != id
                || _shuffledTrackId != id
                || _pendingShuffle != null
            )
                return;
            await ReadQueueAsync(false);
            if (_queueConfirmed)
                return;
        }
    }

    private async Task ShuffleQueueAsync()
    {
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        int ticket = ++_shuffleTicket;
        int sessionEpoch = _spotify.SessionEpoch;
        string id = _currentTrack?.Id;
        bool usePage =
            _tracks.Count > 0
            && (
                _page is Page.Playlist or Page.Album or Page.Liked or Page.Artist
                || _page == Page.Search && SearchCategory == 1
            );
        PlaybackSource source = usePage
            ? new PlaybackSource(
                GetPageCaption(),
                null,
                (CanFilterList ? ShownTracks : _tracks).ToList()
            )
            : _playbackSource;
        var pool = source?.Items.Count > 0 ? source.Items.ToList() : _upcoming.ToList();
        var previous = _upcoming.ToList();
        _isShuffling = true;
        _isQueueEdited = false;
        Invalidate();
        try
        {
            if (pool.Count(track => track.Id != id) < 2)
                pool.AddRange(await LoadShufflePoolAsync(false, sessionEpoch));
            if (
                ticket != _shuffleTicket
                || sessionEpoch != _spotify.SessionEpoch
                || IsDisposed
                || _currentTrack?.Id != id
            )
                return;
            var order = ShuffleTracks(pool, id, _upcoming.FirstOrDefault()?.Id);
            if (order.Count == 0)
            {
                ShowToast(Translate("Choose a list with more songs to shuffle."));
                return;
            }
            if (_overlay != Overlay.Queue)
                ToggleOverlay(Overlay.Queue, false);
            if (id == null)
            {
                await PlaySourceAsync(new(Translate("Shuffle"), null, order), 0);
                return;
            }
            await HoldQueueAsync(id, order);
            if (ticket == _shuffleTicket)
                _playbackSource = new(source?.Name ?? Translate("Shuffle"), null, pool);
        }
        catch
        {
            if (ticket != _shuffleTicket || sessionEpoch != _spotify.SessionEpoch)
                return;
            if (_currentTrack?.Id == id)
            {
                _upcoming.Clear();
                _upcoming.AddRange(previous);
                ClearShuffle();
                if (!_isTestMode)
                    RunAndReport(() => ReadQueueAsync(false));
            }
            throw;
        }
        finally
        {
            if (ticket == _shuffleTicket)
                _isShuffling = false;
        }
    }

    private async Task RefreshQueueOverlayAsync()
    {
        _isLoadingQueue = true;
        try
        {
            await ReadQueueAsync(true);
        }
        finally
        {
            _isLoadingQueue = false;
        }
    }

    private void DrawQueueOverlay(float x, float y, float w, int rows)
    {
        PlaybackSource source = _playbackSource;
        if (source == null || source.Items.Count == 0)
        {
            _showingSourceList = false;
            source = null;
        }
        void ShowList(bool sourceList)
        {
            _showingSourceList = sourceList;
            _overlayScroll = 0;
        }
        float tabX = _widgets.DrawTab(
            Translate("Queue"),
            x + 24,
            y + 14,
            !_showingSourceList,
            () => ShowList(false),
            17
        );
        if (source != null)
            _widgets.DrawTab(
                Translate("List"),
                tabX,
                y + 14,
                _showingSourceList,
                () => ShowList(true),
                17
            );
        _widgets.DrawIconButton(
            Icons.Shuffle,
            x + w - 72,
            y + 33,
            () => RunAndReport(ShuffleQueueAsync),
            16,
            _isShuffling || IsQueueShuffled
        );
        var current = _currentTrack;
        if (current != null)
            _widgets.DrawIconButton(Icons.SaveList, x + w - 114, y + 33, SaveQueueAsPlaylist, 16);
        _canvas.DrawRule(x + 1, y + 66, w - 2);
        if (current != null)
        {
            _widgets.AddHitArea(x + 1, y + 67, w - 2, 74, () => RunAndReport(TogglePlaybackAsync));
            DrawCover(current.Cover, x + 24, y + 78, 52);
            DrawSongTitle(
                MarqueeSlot.Overlay,
                current,
                x + 92,
                y + 81,
                w - 160,
                24,
                16,
                AccentColor
            );
            _canvas.DrawLabel(current.Artist, x + 92, y + 105, w - 160, 20, 13, MutedColor);
            DrawEqualizer(x + w - 38, y + 110);
        }
        else
            _canvas.DrawLabel(
                IsWaitingForTrack ? Translate("Switching…") : Translate("Nothing playing"),
                x + 24,
                y + 67,
                w - 66,
                74,
                15,
                MutedColor,
                1
            );
        _canvas.DrawRule(x + 1, y + 141, w - 2);
        var list = _showingSourceList ? source.Items : _upcoming;
        // Extra row that separates the user's queue from Spotify's recommendations.
        int recommendedStart = _showingSourceList ? list.Count : FindRecommendedStart();
        bool hasDivider = recommendedStart > 0 && recommendedStart < list.Count;
        int rowCount = list.Count + (hasDivider ? 1 : 0);
        string section =
            _showingSourceList ? source.Name
            : _pendingShuffle != null ? Translate("When you resume")
            : _isShuffling ? Translate("Shuffling…")
            : _isLoadingQueue && list.Count == 0 ? Translate("Syncing queue…")
            : list.Count > 0 && _overlayScroll >= recommendedStart
                ? Translate("Recommended for you")
            : Translate("Up next");
        _canvas.DrawLabel(section, x + 24, y + 143, w - 104, 33, 13, MutedColor, 1);
        _canvas.DrawLabel(list.Count.ToString(), x + w - 82, y + 143, 56, 33, 13, MutedColor, 0, 2);
        _overlayScrollLimit = Math.Max(0, rowCount - rows);
        _overlayScroll = Math.Clamp(_overlayScroll, 0, _overlayScrollLimit);
        if (list.Count == 0 && !_isLoadingQueue && !_isShuffling)
        {
            _canvas.DrawLabel(
                Translate("Your queue is empty"),
                x + 24,
                y + 188,
                w - 48,
                44,
                24,
                InkColor,
                2
            );
            _widgets.DrawButton(
                Translate("View playlists"),
                x + 24,
                y + 244,
                165,
                () => Navigate(_spotify.Connected ? Page.Playlists : Page.Settings),
                false
            );
        }
        _queueRowsTop = y + 172;
        int lastRow = Math.Min(rowCount, _overlayScroll + rows);
        int draggedRow =
            _draggedQueueRow < 0 || _showingSourceList ? -1
            : hasDivider && _draggedQueueRow >= recommendedStart ? _draggedQueueRow + 1
            : _draggedQueueRow;
        // The dragged row goes last, above the rest.
        var order = Enumerable
            .Range(_overlayScroll, Math.Max(0, lastRow - _overlayScroll))
            .OrderBy(row => row == draggedRow);
        foreach (int i in order)
        {
            float top = y + 172 + 56 * (i - _overlayScroll);
            if (hasDivider && i == recommendedStart)
            {
                _canvas.DrawLabel(
                    Translate("Recommended for you"),
                    x + 24,
                    top + 16,
                    w - 60,
                    33,
                    13,
                    MutedColor,
                    1
                );
                continue;
            }
            int index = hasDivider && i > recommendedStart ? i - 1 : i;
            var track = list[index];
            bool fromList = _showingSourceList;
            bool isDragged = !fromList && index == _draggedQueueRow;
            if (!fromList)
                top += GetRowShift(index);
            if (isDragged)
            {
                top = Math.Clamp(
                    GetDraggedRowTop(top),
                    y + 150,
                    _overlayBounds.Bottom - ScrollStep
                );
                _canvas.FillRoundedRect(
                    x + 12,
                    top,
                    w - 30,
                    ScrollStep,
                    Shade(0x202020),
                    ControlRadius
                );
            }
            bool isHovered = _widgets.AddHitArea(x + 1, top, w - 14, ScrollStep, () =>
            {
                CloseOverlay();
                RunAndReport(() =>
                    fromList ? PlaySourceAsync(source, index) : PlayFromQueueAsync(track, index)
                );
            });
            var row = _widgets.HitAreas[^1].Bounds;
            OfferMenu(track, fromList ? -1 : index);
            float highlight = isDragged ? 2 : _widgets.GetHoverAmount(isHovered);
            _canvas.FillGlass(x + 12, top, w - 30, ScrollStep, .08f * highlight, ControlRadius);
            bool showsTools = !fromList && (isDragged || row.Contains(_widgets.Pointer));
            DrawCover(track.Cover, x + 24, top + 7, 42);
            if (isHovered)
                DrawPlayOverlay(x + 24, top + 7, 42);
            DrawSongTitle(
                MarqueeSlot.HoveredRow,
                track,
                x + 82,
                top + 7,
                w - 170,
                22,
                15,
                fromList && track.Id == current?.Id ? AccentColor : InkColor,
                1,
                isHovered
            );
            _canvas.DrawLabel(track.Artist, x + 82, top + 29, w - 170, 19, 13, MutedColor);
            if (showsTools)
                DrawQueueRowTools(index, x + w - 14, top);
            else
                _canvas.DrawLabel(
                    FormatClock(track.Duration),
                    x + w - 80,
                    top,
                    54,
                    ScrollStep,
                    13,
                    MutedColor,
                    0,
                    2
                );
        }
        if (_overlayScrollLimit > 0)
            DrawOverlayScrollbar(x + w - 9, y + 177, 56 * rows - 10, rows, rowCount);
    }

    private void DrawOverlayScrollbar(float x, float y, float height, int rows, int rowCount)
    {
        float thumbHeight = Math.Max(25, height * rows / rowCount);
        _canvas.FillGlass(
            x,
            y + (height - thumbHeight) * _overlayScroll / _overlayScrollLimit,
            3,
            thumbHeight,
            .35f,
            1.5f
        );
        _widgets.AddHitArea(x - 6, y, 15, height, () =>
        {
            float fraction = (_widgets.Pointer.Y - y - thumbHeight / 2) / (height - thumbHeight);
            _overlayScroll = (int)Math.Round(_overlayScrollLimit * Math.Clamp(fraction, 0, 1));
        });
    }

    private async Task<List<Song>> ReadRecommendedAsync()
    {
        if (!_prefersLocalOutput || !IsReceiverRunning)
            return [];
        try
        {
            return await _receiver.GetRecommendedAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            // Only the section title depends on this. The queue itself is still valid.
            return [];
        }
    }

    /// <summary>Spotify can name with another identifier the same track that Soloist plays.</summary>
    private static bool IsSameTrack(Song first, Song second) =>
        first.Id == second.Id
        || first.Original == second.Id
        || first.Title == second.Title && first.Artist == second.Artist;

    private void AddDetails(Song described)
    {
        if (described == null || _currentTrack.Isrc != "")
            return;
        string otherId = described.Id != _currentTrack.Id ? described.Id : described.Original;
        _currentTrack = _currentTrack with
        {
            Isrc = described.Isrc,
            Original = otherId,
            Year = described.Year,
        };
    }

    private async Task RefreshQueueAsync() => await ReadQueueAsync(true);

    private async Task ReadQueueAsync(bool report)
    {
        if (_isSuspended || _currentTrack == null)
            return;
        int ticket = ++_queueTicket;
        string wanted = _currentTrack?.Id;
        try
        {
            var result = await _spotify.SendAsync("me/player/queue");
            var recommended = await ReadRecommendedAsync();
            if (
                IsDisposed
                || ticket != _queueTicket
                || wanted != _currentTrack?.Id
                || _isSuspended
                || result?["queue"] is not JsonArray
            )
                return;
            var current = Song.Parse(result?["currently_playing"]);
            if (current != null && !IsSameTrack(current, _currentTrack))
                return;
            AddDetails(current);
            var queue = new List<Song>();
            foreach (var row in result?["queue"] as JsonArray ?? new())
                if (Song.Parse(row) is Song track)
                    queue.Add(track);
            if (_pendingShuffle != null || _isShuffling || _draggedQueueRow >= 0)
                return;
            if (_shuffledTrackId == wanted)
            {
                _queueConfirmed = queue
                    .Take(3)
                    .Select(t => t.Id)
                    .SequenceEqual(_upcoming.Take(3).Select(t => t.Id));
                if (!_queueConfirmed && NowMs < _shuffleGraceUntil)
                    return;
                if (!_queueConfirmed && !_isLoadingQueue && !_queueMismatchReported)
                {
                    _queueMismatchReported = true;
                    ShowToast(Translate("Spotify changed the order. This is the device queue."), 4);
                }
            }
            if (_keepsRestoredQueue && _upcoming.Count > 0 && queue.Count == 0)
                return;
            if (current == null && wanted != null)
                return;
            if ((_keepsRestoredQueue || _shuffledTrackId == wanted) && IsStartOf(queue, _upcoming))
                queue.AddRange(_upcoming.Skip(queue.Count));
            else
                _keepsRestoredQueue = false;
            CompleteQueue(wanted, queue);
            _upcoming.Clear();
            _upcoming.AddRange(queue);
            _recommendedIds = recommended.Select(track => track.Id).ToHashSet();
            if (recommended.Count > 0)
            {
                Taste.RecordRelated(_currentTrack, recommended);
                SaveTaste();
            }
            foreach (var t in queue.Take(3))
                RequestCover(t.Cover);
            // Predict the next track only once Spotify has confirmed the exact source.
            _queueOwnerId = current == null ? "" : wanted;
            SaveSession(true);
            if (_page is Page.Queue or Page.Home || _overlay == Overlay.Queue)
                Invalidate();
            if (!_isTestMode && _page == Page.Queue)
                RunAndReport(() => _likedSongs.LoadAsync(queue));
        }
        catch (Exception) when (!report) { }
    }
}
