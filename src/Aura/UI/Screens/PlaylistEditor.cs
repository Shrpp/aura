namespace Aura;

/// <summary>
/// Adds songs to the playlists of the user, removes them and creates new playlists.
/// </summary>
internal sealed partial class PlaylistEditor(MainWindow window) : AppScreen(window)
{
    internal const float NewPlaylistHeight = 196;
    private const int MaxPlaylistChoices = 40;
    private const int TracksPerRequest = 100;
    private const int TracksPerPage = 50;
    internal string OwnUserId
    {
        get => Library.UserId;
        set => Library.UserId = value;
    }

    /// <summary>The name comes from this PC, so the account still has to be read.</summary>
    internal bool IsUserFromDisk { get; set; }
    internal List<Song> NewPlaylistTracks { get; set; } = [];

    internal bool CanEdit(MediaItem playlist) =>
        playlist.IsCollaborative || OwnUserId != "" && playlist.OwnerId == OwnUserId;

    internal async Task ReadOwnUserAsync()
    {
        if (OwnUserId != "" && !IsUserFromDisk)
            return;
        var account = await Spotify.TrySendAsync("me");
        if (account == null)
            return;
        IsUserFromDisk = false;
        OwnUserId = GetText(account, "id");
        Window.ReadAccountPicture(account);
    }

    /// <summary>
    /// True when the playlist in this page belongs to the user or to a group of theirs.
    /// </summary>
    internal bool IsEditablePlaylistPage =>
        Window.Page == Page.Playlist
        && Library.Playlists.Items.Find(item => item.Id == Window.CurrentItem?.Id)
            is MediaItem known
        && CanEdit(known);

    /// <returns>False after asking for the permission, so that the user can try again.</returns>
    internal bool HasPlaylistPermission()
    {
        if (Spotify.CanEditPlaylists)
            return true;
        Window.GuideScreen.OpenWelcome();
        return false;
    }

    internal void OfferPlaylists(List<Song> tracks, PointF place)
    {
        if (!HasPlaylistPermission())
            return;
        RunAndReport(async () =>
        {
            await ReadOwnUserAsync();
            if (IsDisposed)
                return;
            List<MainWindow.MenuEntry> choices =
            [
                new(Translate("New playlist…"), () => OpenNewPlaylist(tracks), Icons.Add),
                MainWindow.MenuEntry.Separator,
            ];
            foreach (
                var playlist in Library.Playlists.Items.Where(CanEdit).Take(MaxPlaylistChoices)
            )
                choices.Add(
                    new(
                        playlist.Name,
                        () => RunAndReport(() => AddToPlaylistAsync(playlist, tracks)),
                        Icons.MusicNote,
                        playlist.Cover ?? ""
                    )
                );
            Window.ShowMenuAt(place, choices);
        });
    }

    internal async Task AddToPlaylistAsync(
        MediaItem playlist,
        List<Song> tracks,
        bool allowsCopies = false
    )
    {
        var added = tracks;
        if (!allowsCopies)
        {
            // Another release of the same recording is a copy too.
            var known = (await ReadKnownTracksAsync(playlist))
                .SelectMany(track => new[] { track.Id, track.RecordingKey })
                .ToHashSet();
            if (IsDisposed)
                return;
            added = tracks
                .Where(track => !known.Contains(track.Id) && !known.Contains(track.RecordingKey))
                .ToList();
        }
        if (added.Count == 0)
        {
            ShowPlaylistToast("Already in {0}", playlist, tracks, Translate("Add anyway"), () =>
                AddToPlaylistAsync(playlist, tracks, true)
            );
            return;
        }
        foreach (var group in added.Chunk(TracksPerRequest))
        {
            await Spotify.SendAsync(GetItemsPath(playlist), "POST", new { uris = GetIds(group) });
            if (IsDisposed)
                return;
            ForgetPlaylistTracks(playlist, group.Length);
        }
        Window.TrackListScreen.ClearSelection();
        ShowPlaylistToast("Added to {0}", playlist, added);
    }

    /// <summary>
    /// What Aura already has in memory. A short playlist that was not opened takes one request, and
    /// a long one is not read only for this.
    /// </summary>
    private async Task<List<Song>> ReadKnownTracksAsync(MediaItem playlist)
    {
        if (
            Window.TrackListScreen.TrackLists.TryGetValue(
                TrackListScreen.GetListKey(Page.Playlist, playlist),
                out TrackListScreen.TrackList list
            )
        )
            return list.Tracks;
        if (playlist.Count is 0 or > TracksPerPage)
            return [];
        var page = await Spotify.TrySendAsync(GetItemsPath(playlist) + "?limit=" + TracksPerPage);
        return SpotifyClient.ParseTracks(page).ToList();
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
                tracks.Count == 1 ? tracks[0].Title : MainWindow.FormatTrackCount(tracks.Count),
                tracks[0].Cover,
                actionLabel,
                action == null ? null : () => RunAndReport(action)
            ),
            action == null ? 4 : 7
        );

    internal async Task RemoveFromPlaylistAsync(MediaItem playlist, List<Song> tracks)
    {
        if (!HasPlaylistPermission() || tracks.Count == 0)
            return;
        int generation = Window.PageGeneration;
        var ids = GetIds(tracks).ToHashSet();
        // Spotify removes every copy of a song, so all their places are kept to undo it.
        var removed = Window
            .Tracks.Select((track, position) => (Track: track, Position: position))
            .Where(row => ids.Contains(row.Track.Id))
            .ToList();
        foreach (var group in ids.Chunk(TracksPerRequest))
            await Spotify.SendAsync(
                GetItemsPath(playlist),
                "DELETE",
                new { items = group.Select(id => new { uri = id }).ToArray() }
            );
        if (IsDisposed)
            return;
        if (generation == Window.PageGeneration)
        {
            Window.StartCrossfade();
            int count = Window.Tracks.RemoveAll(track => ids.Contains(track.Id));
            Window.TrackOffset = Math.Max(0, Window.TrackOffset - count);
            Window.TrackListScreen.TrackTotal = Math.Max(
                0,
                Window.TrackListScreen.TrackTotal - count
            );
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
            await Spotify.SendAsync(
                GetItemsPath(playlist),
                "POST",
                new { uris = GetIds(group), position = start }
            );
            if (IsDisposed)
                return;
            next += group.Count;
            ForgetPlaylistTracks(playlist, group.Count);
            if (Window.Page != Page.Playlist || Window.CurrentItem?.Id != playlist.Id)
                continue;
            Window.Tracks.InsertRange(Math.Min(start, Window.Tracks.Count), group);
            Window.TrackOffset += group.Count;
            Window.TrackListScreen.TrackTotal += group.Count;
            Invalidate();
        }
    }

    internal static string GetItemsPath(MediaItem playlist) =>
        "playlists/" + playlist.Id + "/items";

    /// <summary>The songs of the playlist are read again the next time it opens.</summary>
    internal void ForgetPlaylistTracks(MediaItem playlist, int change)
    {
        Window.TrackListScreen.TrackLists.Remove(
            TrackListScreen.GetListKey(Page.Playlist, playlist)
        );
        Library.Versions.ExpectOwnChange(Library.FindPlaylist(playlist));
        int index = Library.Playlists.Items.FindIndex(item => item.Id == playlist.Id);
        if (index >= 0)
            Library.Playlists.Items[index] = Library.Playlists.Items[index] with
            {
                Count = Math.Max(0, Library.Playlists.Items[index].Count + change),
            };
        Invalidate();
    }

    internal RectangleF NewPlaylistField
    {
        get
        {
            float panelX =
                Window.ClientSize.Width / Canvas.Scale
                - MainWindow.OverlayWidth
                - MainWindow.FloatingMargin;
            float panelBottom =
                Window.ClientSize.Height / Canvas.Scale
                - MainWindow.PlayerHeight
                - MainWindow.FloatingMargin;
            float panelY = panelBottom - NewPlaylistHeight;
            return new(panelX + 24, panelY + 70, MainWindow.OverlayWidth - 48, 44);
        }
    }

    internal void OpenNewPlaylist(List<Song> tracks = null, string name = "")
    {
        if (!HasPlaylistPermission())
            return;
        NewPlaylistTracks = tracks ?? [];
        Window.ToggleOverlay(MainWindow.Overlay.NewPlaylist);
        Window.InputBox.PlaceholderText = Translate("Name");
        Window.InputBox.Text = name;
        Window.LayoutInputs();
        Window.InputBox.Focus();
        Window.InputBox.SelectAll();
    }

    /// <summary>What plays and what follows, or the whole list of the other tab.</summary>
    internal void SaveQueueAsPlaylist()
    {
        var tracks = Window.QueuePanel.ShowingSourceList
            ? Player.Source.Items.ToList()
            : new[] { Player.CurrentTrack }.Concat(Player.Upcoming).OfType<Song>().ToList();
        SaveAsPlaylist(tracks);
    }

    internal void SaveAsPlaylist(IEnumerable<Song> tracks)
    {
        string name = Player.Source?.Name ?? Translate("Queue");
        string day = DateTime.Today.ToString("d MMM", CurrentCulture);
        OpenNewPlaylist(tracks.DistinctBy(track => track.Id).ToList(), $"{name} · {day}");
    }

    internal void DrawNewPlaylistOverlay(float x, float y)
    {
        Canvas.DrawLabel(Translate("New playlist"), x + 24, y + 16, 380, 36, 21, InkColor, 1);
        var field = NewPlaylistField;
        Window.DrawField(Window.InputBox, field.X, field.Y, field.Width, field.Height);
        Widgets.DrawButton(Translate("Create"), x + 24, y + 134, 120, () =>
            RunAndReport(CreatePlaylistAsync)
        );
        Canvas.DrawLabel(
            NewPlaylistTracks.Count switch
            {
                0 => Translate("It will be private"),
                1 => string.Format(Translate("Private, with “{0}”"), NewPlaylistTracks[0].Title),
                _ => string.Format(
                    Translate("Private, with {0}"),
                    MainWindow.FormatTrackCount(NewPlaylistTracks.Count)
                ),
            },
            x + 160,
            y + 134,
            MainWindow.OverlayWidth - 184,
            40,
            13,
            MutedColor
        );
    }

    internal async Task CreatePlaylistAsync()
    {
        string name = Window.InputBox.Text.Trim();
        if (name == "")
        {
            ShowToast(Translate("Write a name for the playlist."));
            return;
        }
        var tracks = NewPlaylistTracks;
        Window.CloseOverlay();
        var answer = await Spotify.SendAsync(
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
            OwnerId: GetText(answer["owner"], "id"),
            IsPublic: false
        );
        Library.Playlists.Insert(playlist);
        if (tracks.Count > 0)
            await AddToPlaylistAsync(playlist, tracks);
        else
            ShowToast(Translate("Playlist created."), 4);
        Invalidate();
    }
}
