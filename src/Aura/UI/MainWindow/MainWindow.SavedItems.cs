namespace Aura;

/// <summary>
/// Follows artists and saves albums and playlists. All are the same request for Spotify.
/// </summary>
internal sealed partial class MainWindow
{
    /// <summary>
    /// The address of what this page can save: an album, an artist or a playlist of somebody else.
    /// Empty for the rest.
    /// </summary>
    private string PageItemUri => CanSaveItem(CurrentItem, Page) ? GetUri(CurrentItem, Page) : "";

    private static string GetUri(MediaItem item, Page page) =>
        $"spotify:{GetLinkKind(page)}:{item.Id}";

    internal bool IsPageItemSaved => IsItemSaved(CurrentItem, Page);

    /// <summary>
    /// For Spotify, to stop following a playlist of one's own is to delete it. So the owner has to
    /// be known, and has to be another person.
    /// </summary>
    internal bool CanSaveItem(MediaItem item, Page page)
    {
        if (!IsValidId(item?.Id))
            return false;
        if (page != Page.Playlist)
            return page is Page.Album or Page.Artist;
        if (SpotifyLists.IsOwnedBySpotify(item.Id))
            return true;
        string owner = Library.Playlists.Items.Find(known => known.Id == item.Id)?.OwnerId;
        if (string.IsNullOrEmpty(owner))
            owner = item.OwnerId;
        string user = PlaylistEditor.OwnUserId;
        return owner != "" && user != "" && owner != user;
    }

    /// <summary>A playlist in the library is saved, without asking Spotify.</summary>
    internal bool IsItemSaved(MediaItem item, Page page) =>
        IsValidId(item?.Id)
        && (
            Library.Saved.TryGetValue(GetUri(item, page), out bool isSaved)
                ? isSaved
                : page == Page.Playlist
                    && Library.Playlists.Items.Exists(known => known.Id == item.Id)
        );

    private void CheckPageItem()
    {
        if (PageItemUri != "" && !IsPageItemSaved)
            RunAndReport(() => Library.CheckSavedAsync(PageItemUri));
    }

    internal Task TogglePageItemAsync() => ToggleItemAsync(CurrentItem, Page);

    internal async Task ToggleItemAsync(MediaItem item, Page page)
    {
        if (!CanSaveItem(item, page) || Library.IsSaving)
            return;
        bool isAllowed = page switch
        {
            Page.Artist => Spotify.CanFollow,
            Page.Playlist => Spotify.CanEditPlaylists,
            _ => Spotify.CanLike,
        };
        if (!isAllowed)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        bool save = !IsItemSaved(item, page);
        var list = page switch
        {
            Page.Artist => Library.Artists,
            Page.Playlist => Library.Playlists,
            _ => Library.Albums,
        };
        // The library knows more than a search, such as the owner. Undo brings that back.
        item = list.Items.Find(known => known.Id == item.Id) ?? item;
        await Library.SetSavedAsync(GetUri(item, page), item, list, save);
        if (IsDisposed)
            return;
        bool canUndo = page == Page.Playlist && !save;
        Notices.Show(
            new Toast(
                (page, save) switch
                {
                    (Page.Artist, true) => Translate("You now follow this artist"),
                    (Page.Artist, false) => Translate("You no longer follow this artist"),
                    (Page.Playlist, true) => Translate("Playlist saved"),
                    (Page.Playlist, false) => Translate("Playlist removed from your collection"),
                    (_, true) => Translate("Album saved"),
                    _ => Translate("Album removed from your collection"),
                },
                item.Name,
                item.Cover ?? "",
                canUndo ? Translate("Undo") : "",
                canUndo ? () => RunAndReport(() => ToggleItemAsync(item, page)) : null
            ),
            canUndo ? 7 : 4
        );
    }
}
