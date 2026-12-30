namespace Aura;

/// <summary>Follows artists and saves albums. Both are the same request for Spotify.</summary>
internal sealed partial class MainWindow
{
    private readonly Dictionary<string, bool> _savedItems = [];
    private bool _isSavingItem;

    /// <summary>The address of the album or artist in this page, or an empty text.</summary>
    private string PageItemUri =>
        _page is Page.Album or Page.Artist && IsValidId(_currentItem?.Id)
            ? $"spotify:{GetLinkKind(_page)}:{_currentItem.Id}"
            : "";

    private bool IsPageItemSaved => _savedItems.GetValueOrDefault(PageItemUri);

    private async Task CheckPageItemAsync()
    {
        string uri = PageItemUri;
        if (uri == "" || _savedItems.ContainsKey(uri))
            return;
        // Without an answer the button offers to save, which does no harm if it already was.
        var answer = await TryReadAsync("me/library/contains?uris=" + Uri.EscapeDataString(uri));
        if (answer is not JsonArray { Count: 1 } values || IsDisposed)
            return;
        _savedItems[uri] = values[0].GetValue<bool>();
        Invalidate();
    }

    private async Task TogglePageItemAsync()
    {
        string uri = PageItemUri;
        var page = _page;
        var item = _currentItem;
        if (uri == "" || _isSavingItem)
            return;
        if (page == Page.Artist ? !_spotify.CanFollow : !_spotify.CanLike)
        {
            OpenWelcome();
            return;
        }
        bool save = !IsPageItemSaved;
        _isSavingItem = true;
        try
        {
            await _spotify.SetSavedAsync(uri, save);
            if (IsDisposed)
                return;
            _savedItems[uri] = save;
            var list = page == Page.Artist ? _followedArtists : _savedAlbums;
            list.RemoveAll(known => known.Id == item.Id);
            if (save && list.Count > 0)
                list.Insert(0, item);
            ShowToast(
                new Toast(
                    (page, save) switch
                    {
                        (Page.Artist, true) => Translate("You now follow this artist"),
                        (Page.Artist, false) => Translate("You no longer follow this artist"),
                        (_, true) => Translate("Album saved"),
                        _ => Translate("Album removed from your collection"),
                    },
                    item.Name,
                    item.Cover ?? ""
                ),
                4
            );
        }
        finally
        {
            _isSavingItem = false;
        }
    }
}
