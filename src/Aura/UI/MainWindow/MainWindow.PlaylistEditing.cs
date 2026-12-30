namespace Aura;

/// <summary>Adds songs to the playlists of the user, removes them and creates new playlists.</summary>
internal sealed partial class MainWindow
{
    private const float NewPlaylistHeight = 196;
    private const int MaxPlaylistChoices = 40;
    private const int TracksPerRequest = 100;

    private string _ownUserId = "";
    private List<Song> _newPlaylistTracks = [];

    private bool CanEdit(MediaItem playlist) =>
        playlist.IsCollaborative || _ownUserId != "" && playlist.OwnerId == _ownUserId;

    private async Task ReadOwnUserAsync()
    {
        if (_ownUserId != "")
            return;
        var account = await _spotify.TrySendAsync("me");
        _ownUserId = GetText(account, "id");
        ReadAccountPicture(account);
    }

    /// <summary>True when the playlist in this page belongs to the user or to a group of theirs.</summary>
    private bool IsEditablePlaylistPage =>
        _page == Page.Playlist
        && _library.Playlists.Items.Find(item => item.Id == _currentItem?.Id) is MediaItem known
        && CanEdit(known);

    /// <returns>False after asking for the permission, so that the user can try again.</returns>
    private bool HasPlaylistPermission()
    {
        if (_spotify.CanEditPlaylists)
            return true;
        OpenWelcome();
        return false;
    }

    private void OfferPlaylists(List<Song> tracks, PointF place)
    {
        if (!HasPlaylistPermission())
            return;
        RunAndReport(async () =>
        {
            await ReadOwnUserAsync();
            if (IsDisposed)
                return;
            List<MenuEntry> choices =
            [
                new(Translate("New playlist…"), () => OpenNewPlaylist(tracks), Icons.Add),
                MenuEntry.Separator,
            ];
            foreach (
                var playlist in _library.Playlists.Items.Where(CanEdit).Take(MaxPlaylistChoices)
            )
                choices.Add(
                    new(
                        playlist.Name,
                        () => RunAndReport(() => AddToPlaylistAsync(playlist, tracks)),
                        Icons.MusicNote,
                        playlist.Cover ?? ""
                    )
                );
            ShowMenuAt(place, choices);
        });
    }

    private async Task AddToPlaylistAsync(
        MediaItem playlist,
        List<Song> tracks,
        bool allowsCopies = false
    )
    {
        var known = _trackLists.TryGetValue(GetListKey(Page.Playlist, playlist), out var list)
            ? list.Tracks.Select(track => track.Id).ToHashSet()
            : [];
        var added = allowsCopies
            ? tracks
            : tracks.Where(track => !known.Contains(track.Id)).ToList();
        if (added.Count == 0)
        {
            ShowPlaylistToast("Already in {0}", playlist, tracks, Translate("Add anyway"), () =>
                AddToPlaylistAsync(playlist, tracks, true)
            );
            return;
        }
        foreach (var group in added.Chunk(TracksPerRequest))
        {
            await _spotify.SendAsync(GetItemsPath(playlist), "POST", new { uris = GetIds(group) });
            if (IsDisposed)
                return;
            ForgetPlaylistTracks(playlist, group.Length);
        }
        ClearSelection();
        ShowPlaylistToast("Added to {0}", playlist, added);
    }

    private static string[] GetIds(IEnumerable<Song> tracks) =>
        tracks.Select(track => track.Id).ToArray();

    /// <param name="text">With a place for the name of the playlist.</param>
    private void ShowPlaylistToast(
        string text,
        MediaItem playlist,
        List<Song> tracks,
        string actionLabel = "",
        Func<Task> action = null
    ) =>
        ShowToast(
            new Toast(
                string.Format(Translate(text), playlist.Name),
                tracks.Count == 1 ? tracks[0].Title : FormatTrackCount(tracks.Count),
                tracks[0].Cover,
                actionLabel,
                action == null ? null : () => RunAndReport(action)
            ),
            action == null ? 4 : 7
        );

    private async Task RemoveFromPlaylistAsync(MediaItem playlist, List<Song> tracks)
    {
        if (!HasPlaylistPermission() || tracks.Count == 0)
            return;
        int generation = _pageGeneration;
        var ids = GetIds(tracks).ToHashSet();
        // Spotify removes every copy of a song, so all their places are kept to undo it.
        var removed = _tracks
            .Select((track, position) => (Track: track, Position: position))
            .Where(row => ids.Contains(row.Track.Id))
            .ToList();
        foreach (var group in ids.Chunk(TracksPerRequest))
            await _spotify.SendAsync(
                GetItemsPath(playlist),
                "DELETE",
                new { items = group.Select(id => new { uri = id }).ToArray() }
            );
        if (IsDisposed)
            return;
        if (generation == _pageGeneration)
        {
            StartCrossfade();
            int count = _tracks.RemoveAll(track => ids.Contains(track.Id));
            _trackOffset = Math.Max(0, _trackOffset - count);
            _trackTotal = Math.Max(0, _trackTotal - count);
        }
        ForgetPlaylistTracks(playlist, -removed.Count);
        ShowPlaylistToast("Removed from {0}", playlist, tracks, Translate("Undo"), () =>
            ReturnToPlaylistAsync(playlist, removed)
        );
    }

    /// <param name="removed">From the first place to the last, which keeps the places right.</param>
    private async Task ReturnToPlaylistAsync(
        MediaItem playlist,
        List<(Song Track, int Position)> removed
    )
    {
        int next = 0;
        while (next < removed.Count)
        {
            // Songs that were together return in one request.
            int start = removed[next].Position;
            var group = removed
                .Skip(next)
                .Take(TracksPerRequest)
                .TakeWhile((row, i) => row.Position == start + i)
                .Select(row => row.Track)
                .ToList();
            await _spotify.SendAsync(
                GetItemsPath(playlist),
                "POST",
                new { uris = GetIds(group), position = start }
            );
            if (IsDisposed)
                return;
            next += group.Count;
            ForgetPlaylistTracks(playlist, group.Count);
            if (_page != Page.Playlist || _currentItem?.Id != playlist.Id)
                continue;
            _tracks.InsertRange(Math.Min(start, _tracks.Count), group);
            _trackOffset += group.Count;
            _trackTotal += group.Count;
            Invalidate();
        }
    }

    private static string GetItemsPath(MediaItem playlist) => "playlists/" + playlist.Id + "/items";

    /// <summary>The songs of the playlist are read again the next time it opens.</summary>
    private void ForgetPlaylistTracks(MediaItem playlist, int change)
    {
        _trackLists.Remove(GetListKey(Page.Playlist, playlist));
        int index = _library.Playlists.Items.FindIndex(item => item.Id == playlist.Id);
        if (index >= 0)
            _library.Playlists.Items[index] = _library.Playlists.Items[index] with
            {
                Count = Math.Max(0, _library.Playlists.Items[index].Count + change),
            };
        Invalidate();
    }

    private RectangleF NewPlaylistField
    {
        get
        {
            float panelX = ClientSize.Width / _canvas.Scale - OverlayWidth - FloatingMargin;
            float panelBottom = ClientSize.Height / _canvas.Scale - PlayerHeight - FloatingMargin;
            float panelY = panelBottom - NewPlaylistHeight;
            return new(panelX + 24, panelY + 70, OverlayWidth - 48, 44);
        }
    }

    private void OpenNewPlaylist(List<Song> tracks = null, string name = "")
    {
        if (!HasPlaylistPermission())
            return;
        _newPlaylistTracks = tracks ?? [];
        ToggleOverlay(Overlay.NewPlaylist);
        _inputBox.PlaceholderText = Translate("Name");
        _inputBox.Text = name;
        LayoutInputs();
        _inputBox.Focus();
        _inputBox.SelectAll();
    }

    /// <summary>What plays and what follows, or the whole list of the other tab.</summary>
    private void SaveQueueAsPlaylist()
    {
        var tracks = _showingSourceList
            ? _playbackSource.Items.ToList()
            : new[] { _currentTrack }.Concat(_upcoming).OfType<Song>().ToList();
        string name = _playbackSource?.Name ?? Translate("Queue");
        string day = DateTime.Today.ToString("d MMM", CurrentCulture);
        OpenNewPlaylist(tracks.DistinctBy(track => track.Id).ToList(), $"{name} · {day}");
    }

    private void DrawNewPlaylistOverlay(float x, float y)
    {
        _canvas.DrawLabel(Translate("New playlist"), x + 24, y + 16, 380, 36, 21, InkColor, 1);
        var field = NewPlaylistField;
        DrawField(_inputBox, field.X, field.Y, field.Width, field.Height);
        _widgets.DrawButton(Translate("Create"), x + 24, y + 134, 120, () =>
            RunAndReport(CreatePlaylistAsync)
        );
        _canvas.DrawLabel(
            _newPlaylistTracks.Count switch
            {
                0 => Translate("It will be private"),
                1 => string.Format(Translate("Private, with “{0}”"), _newPlaylistTracks[0].Title),
                _ => string.Format(
                    Translate("Private, with {0}"),
                    FormatTrackCount(_newPlaylistTracks.Count)
                ),
            },
            x + 160,
            y + 134,
            OverlayWidth - 184,
            40,
            13,
            MutedColor
        );
    }

    private async Task CreatePlaylistAsync()
    {
        string name = _inputBox.Text.Trim();
        if (name == "")
        {
            ShowToast(Translate("Write a name for the playlist."));
            return;
        }
        var tracks = _newPlaylistTracks;
        CloseOverlay();
        var answer = await _spotify.SendAsync(
            "me/playlists",
            "POST",
            new Dictionary<string, object> { ["name"] = name, ["public"] = false }
        );
        string id = GetText(answer, "id");
        if (IsDisposed || !IsValidId(id))
            return;
        var playlist = new MediaItem(
            id,
            name,
            Info: GetText(answer["owner"], "display_name"),
            OwnerId: GetText(answer["owner"], "id")
        );
        _library.Playlists.Insert(playlist);
        if (tracks.Count > 0)
            await AddToPlaylistAsync(playlist, tracks);
        else
            ShowToast(Translate("Playlist created."), 4);
        Invalidate();
    }
}
