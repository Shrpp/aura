namespace Aura;

/// <summary>What the right button offers for songs, playlists, albums and artists.</summary>
internal sealed partial class MainWindow
{
    /// <summary>What was drawn in each place, to know what the right button is over.</summary>
    internal List<(RectangleF Bounds, MenuTarget Target)> MenuTargets { get; } = [];
    internal ContextMenuStrip OpenMenu { get; set; }
    private PointF _menuPlace;

    /// <summary>A song, or an item of the catalogue with the page that shows it.</summary>
    internal sealed record MenuTarget(
        Song Track,
        MediaItem Item = null,
        Page Page = Page.Home,
        int QueueIndex = -1
    );

    /// <summary>Gives a menu to the area registered last.</summary>
    /// <param name="queueIndex">Place in the queue, when the song is shown there.</param>
    internal void OfferMenu(Song track, int queueIndex = -1)
    {
        if (track != null)
            MenuTargets.Add((Widgets.HitAreas[^1].Bounds, new(track, QueueIndex: queueIndex)));
    }

    internal void OfferMenu(MediaItem item, Page page)
    {
        if (IsValidId(item.Id))
            MenuTargets.Add((Widgets.HitAreas[^1].Bounds, new(null, item, page)));
    }

    private MenuTarget FindMenuTarget(PointF point) =>
        MenuTargets.FindLast(entry => entry.Bounds.Contains(point)).Target;

    private bool ShowMenu(PointF point)
    {
        MenuTarget target = FindMenuTarget(point);
        if (target == null)
            return false;
        _menuPlace = point;
        Activate();
        ShowMenuAt(point, GetMenuActions(target), GetMenuHeader(target));
        return true;
    }

    /// <summary>The same menu of the right button, for those who do not know it.</summary>
    internal void ShowItemMenu(MediaItem item, Page page, PointF place)
    {
        _menuPlace = place;
        var target = new MenuTarget(null, item, page);
        ShowMenuAt(place, GetMenuActions(target), GetMenuHeader(target));
    }

    internal void ShowMenuAt(PointF point, List<MenuEntry> entries, MenuHeader header = null)
    {
        OpenMenu?.Dispose();
        OpenMenu = null;
        // Some menus wait for Spotify. Windows only closes by itself a menu that opened in the
        // active window, so one that arrives late would stay over the other programs.
        if (GetForegroundWindow() != Handle)
            return;
        OpenMenu = CreateMenu();
        FillMenu(OpenMenu, entries, header);
        OpenMenu.Show(this, new Point(Canvas.ToPixels(point.X), Canvas.ToPixels(point.Y)));
    }

    /// <summary>Closes the menu when the user is already in another program.</summary>
    private void CloseForgottenMenu()
    {
        if (OpenMenu is not { IsDisposed: false, Visible: true })
            return;
        IntPtr active = GetForegroundWindow();
        if (active != Handle && active != OpenMenu.Handle)
            OpenMenu.Close();
    }

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    private static MenuHeader GetMenuHeader(MenuTarget target) =>
        target.Track != null
            ? new(target.Track.Title, target.Track.Artist, target.Track.Cover, Icons.MusicNote)
            : new(
                target.Item.Name,
                target.Item.Info,
                target.Item.Cover,
                target.Page == Page.Artist ? Icons.Person : Icons.MusicNote
            );

    private List<MenuEntry> GetMenuActions(MenuTarget target) =>
        target.Track != null
            ? GetSongActions(target.Track, target.QueueIndex)
            : GetItemActions(target.Item, target.Page);

    /// <summary>
    /// What to do with the song, then what changes this list or queue, and then where to go.
    /// </summary>
    private List<MenuEntry> GetSongActions(Song track, int queueIndex)
    {
        bool isLiked = FindSavedEdition(track) != null;
        List<MenuEntry> actions =
        [
            new(
                Translate("Add to queue"),
                () => RunAndReport(() => Player.AddToQueueAsync(track)),
                Icons.Queue
            ),
            new(
                Translate("DJ mix from this song"),
                () => RunAndReport(() => Dj.StartFromAsync(track)),
                Icons.MusicNote
            ),
            new(
                isLiked ? Translate("Remove from Liked Songs") : Translate("Add to Liked Songs"),
                () => RunAndReport(() => ToggleLikeAsync(track)),
                isLiked ? Icons.HeartFilled : Icons.Heart
            ),
            // This menu must close before the next one opens.
            new(
                Translate("Add to a playlist…"),
                () => BeginInvoke(() => PlaylistEditor.OfferPlaylists([track], _menuPlace)),
                Icons.SaveList
            ),
        ];
        List<MenuEntry> changes = GetListChanges(track, queueIndex);
        if (changes.Count > 0)
            actions.AddRange([MenuEntry.Separator, .. changes]);
        actions.Add(MenuEntry.Separator);
        if (IsValidId(track.ArtistId))
            actions.Add(
                new(
                    Translate("Go to artist"),
                    () => OpenArtist(new(track.ArtistId, track.PrimaryArtist)),
                    Icons.Person
                )
            );
        if (IsValidId(track.AlbumId))
            actions.Add(
                new(
                    Translate("Go to album"),
                    () =>
                        Navigate(
                            Page.Album,
                            new(track.AlbumId, track.Album, track.Cover, track.Artist)
                        ),
                    Icons.Album
                )
            );
        actions.Add(new(Translate("Show credits"), () => CreditsPanel.Open(track), Icons.List));
        actions.Add(
            new(
                Translate("Copy link"),
                () => CopyLink("track", track.Id.Split(':')[^1]),
                Icons.Link
            )
        );
        return actions;
    }

    private List<MenuEntry> GetListChanges(Song track, int queueIndex)
    {
        List<MenuEntry> changes = [];
        if (
            queueIndex < 0
            && TrackListScreen.CanFilterList
            && TrackListScreen.ShownTracks.Contains(track)
        )
            changes.Add(
                new(
                    Translate("Select"),
                    () =>
                        TrackListScreen.ClickShownTrack(
                            TrackListScreen.ShownTracks.ToList().IndexOf(track),
                            Keys.Control
                        ),
                    Icons.CheckMark
                )
            );
        if (PlaylistEditor.IsEditablePlaylistPage && Tracks.Contains(track))
        {
            var playlist = CurrentItem;
            int index = Tracks.IndexOf(track);
            if (TrackListScreen.CanReorder && index > 0)
                changes.Add(
                    new(
                        Translate("Move up"),
                        () => TrackListScreen.MoveTrackBy(track, -1),
                        Icons.MoveUp
                    )
                );
            if (TrackListScreen.CanReorder && index < Tracks.Count - 1)
                changes.Add(
                    new(
                        Translate("Move down"),
                        () => TrackListScreen.MoveTrackBy(track, 1),
                        Icons.MoveDown
                    )
                );
            changes.Add(
                new(
                    Translate("Remove from this playlist"),
                    () =>
                        RunAndReport(() =>
                            PlaylistEditor.RemoveFromPlaylistAsync(playlist, [track])
                        ),
                    Icons.Remove
                )
            );
        }
        if (queueIndex > 0)
            changes.Add(
                new(Translate("Play next"), () => Player.PlayNext(queueIndex), Icons.MoveUp)
            );
        if (queueIndex >= 0)
            changes.Add(
                new(
                    Translate("Remove from queue"),
                    () => QueuePanel.Remove(queueIndex),
                    Icons.Remove
                )
            );
        return changes;
    }

    private List<MenuEntry> GetItemActions(MediaItem item, Page page)
    {
        List<MenuEntry> actions = [];
        if (page is Page.Playlist or Page.Album)
            actions.Add(
                new(
                    Translate("Play"),
                    () => RunAndReport(() => TrackListScreen.PlayWholeListAsync(item, page)),
                    Icons.Play
                )
            );
        if (page == Page.Artist)
            actions.Add(
                new(
                    Translate("DJ mix from this artist"),
                    () => RunAndReport(() => Dj.StartFromAsync(item)),
                    Icons.MusicNote
                )
            );
        actions.Add(
            new(
                Translate("Open"),
                () =>
                {
                    if (page == Page.Artist)
                        OpenArtist(item);
                    else
                        Navigate(page, item);
                },
                Icons.Forward
            )
        );
        if (page == Page.Playlist && PlaylistDetails.FindOwn(item) is MediaItem own)
            actions.Add(
                // This menu must close before the panel takes the keyboard.
                new(
                    Translate("Edit details"),
                    () => BeginInvoke(() => PlaylistDetails.Open(own)),
                    Icons.Edit
                )
            );
        if (page == Page.Playlist && FindEditable(item) is MediaItem editable)
            actions.Add(
                new(
                    Translate("Find repeated songs"),
                    () => DuplicatesScreen.Open(editable),
                    Icons.Search
                )
            );
        if (page == Page.Playlist && CanSaveItem(item, page))
        {
            bool isSaved = IsItemSaved(item, page);
            actions.Add(
                new(
                    isSaved
                        ? Translate("Remove from your collection")
                        : Translate("Save to your collection"),
                    () => RunAndReport(() => ToggleItemAsync(item, page)),
                    isSaved ? Icons.HeartFilled : Icons.Heart
                )
            );
        }
        actions.Add(
            new(Translate("Copy link"), () => CopyLink(GetLinkKind(page), item.Id), Icons.Link)
        );
        if (page == Page.Playlist && PlaylistDetails.FindOwn(item) is MediaItem deletable)
            actions.AddRange([
                MenuEntry.Separator,
                new(
                    Translate("Delete playlist"),
                    () => BeginInvoke(() => DeletePlaylistPanel.Open(deletable)),
                    Icons.Delete
                ),
            ]);
        return actions;
    }

    /// <summary>The playlist of the library, if the user can change it.</summary>
    internal MediaItem FindEditable(MediaItem playlist) =>
        Library.Playlists.Items.Find(known =>
            known.Id == playlist?.Id && PlaylistEditor.CanEdit(known)
        );

    internal static string GetLinkKind(Page page) => page.ToString().ToLowerInvariant();

    private void CopyLink(string kind, string id)
    {
        Clipboard.SetText($"https://open.spotify.com/{kind}/{id}");
        Notices.Show(Translate("Link copied."), 3);
    }
}
