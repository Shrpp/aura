namespace Aura;

/// <summary>What the right button offers for songs, playlists, albums and artists.</summary>
internal sealed partial class MainWindow
{
    /// <summary>What was drawn in each place, to know what the right button is over.</summary>
    private readonly List<(RectangleF Bounds, MenuTarget Target)> _menuTargets = [];
    private ContextMenuStrip _menu;
    private PointF _menuPlace;

    /// <summary>A song, or an item of the catalogue with the page that shows it.</summary>
    private sealed record MenuTarget(
        Song Track,
        MediaItem Item = null,
        Page Page = Page.Home,
        int QueueIndex = -1
    );

    /// <summary>Gives a menu to the area registered last.</summary>
    /// <param name="queueIndex">Place in the queue, when the song is shown there.</param>
    private void OfferMenu(Song track, int queueIndex = -1)
    {
        if (track != null)
            _menuTargets.Add((_widgets.HitAreas[^1].Bounds, new(track, QueueIndex: queueIndex)));
    }

    private void OfferMenu(MediaItem item, Page page)
    {
        if (IsValidId(item.Id))
            _menuTargets.Add((_widgets.HitAreas[^1].Bounds, new(null, item, page)));
    }

    private MenuTarget FindMenuTarget(PointF point) =>
        _menuTargets.FindLast(entry => entry.Bounds.Contains(point)).Target;

    private bool ShowMenu(PointF point)
    {
        var target = FindMenuTarget(point);
        if (target == null)
            return false;
        _menuPlace = point;
        Activate();
        ShowMenuAt(point, GetMenuActions(target), GetMenuHeader(target));
        return true;
    }

    private void ShowMenuAt(PointF point, List<MenuEntry> entries, MenuHeader header = null)
    {
        _menu?.Dispose();
        _menu = null;
        // Some menus wait for Spotify. Windows only closes by itself a menu that opened in the
        // active window, so one that arrives late would stay over the other programs.
        if (GetForegroundWindow() != Handle)
            return;
        _menu = CreateMenu();
        FillMenu(_menu, entries, header);
        _menu.Show(this, new Point(_canvas.ToPixels(point.X), _canvas.ToPixels(point.Y)));
    }

    /// <summary>Closes the menu when the user is already in another program.</summary>
    private void CloseForgottenMenu()
    {
        if (_menu is not { IsDisposed: false, Visible: true })
            return;
        IntPtr active = GetForegroundWindow();
        if (active != Handle && active != _menu.Handle)
            _menu.Close();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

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
                () => RunAndReport(() => AddToQueueAsync(track)),
                Icons.Queue
            ),
            new(
                isLiked ? Translate("Remove from Liked Songs") : Translate("Add to Liked Songs"),
                () => RunAndReport(() => ToggleLikeAsync(track)),
                isLiked ? Icons.HeartFilled : Icons.Heart
            ),
            // This menu must close before the next one opens.
            new(
                Translate("Add to a playlist…"),
                () => BeginInvoke(() => OfferPlaylists([track], _menuPlace)),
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
        actions.Add(new(Translate("Show credits"), () => OpenCredits(track), Icons.List));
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
        if (queueIndex < 0 && CanFilterList && ShownTracks.Contains(track))
            changes.Add(
                new(
                    Translate("Select"),
                    () => ClickShownTrack(ShownTracks.ToList().IndexOf(track), Keys.Control),
                    Icons.CheckMark
                )
            );
        if (IsEditablePlaylistPage && _tracks.Contains(track))
        {
            var playlist = _currentItem;
            int index = _tracks.IndexOf(track);
            if (CanReorder && index > 0)
                changes.Add(new(Translate("Move up"), () => MoveTrackBy(track, -1), Icons.MoveUp));
            if (CanReorder && index < _tracks.Count - 1)
                changes.Add(
                    new(Translate("Move down"), () => MoveTrackBy(track, 1), Icons.MoveDown)
                );
            changes.Add(
                new(
                    Translate("Remove from this playlist"),
                    () => RunAndReport(() => RemoveFromPlaylistAsync(playlist, [track])),
                    Icons.Remove
                )
            );
        }
        if (queueIndex > 0)
            changes.Add(new(Translate("Play next"), () => PlayNext(queueIndex), Icons.MoveUp));
        if (queueIndex >= 0)
            changes.Add(
                new(Translate("Remove from queue"), () => RemoveFromQueue(queueIndex), Icons.Remove)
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
                    () => RunAndReport(() => PlayWholeListAsync(item, page)),
                    Icons.Play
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
        actions.Add(
            new(Translate("Copy link"), () => CopyLink(GetLinkKind(page), item.Id), Icons.Link)
        );
        return actions;
    }

    private static string GetLinkKind(Page page) => page.ToString().ToLowerInvariant();

    private void CopyLink(string kind, string id)
    {
        Clipboard.SetText($"https://open.spotify.com/{kind}/{id}");
        ShowToast(Translate("Link copied."), 3);
    }
}
