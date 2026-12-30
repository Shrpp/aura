namespace Aura;

/// <summary>Follows artists and saves albums. Both are the same request for Spotify.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The address of the album or artist in this page, or an empty text.</summary>
    private string PageItemUri =>
        _page is Page.Album or Page.Artist && IsValidId(_currentItem?.Id)
            ? $"spotify:{GetLinkKind(_page)}:{_currentItem.Id}"
            : "";

    private bool IsPageItemSaved => _library.Saved.GetValueOrDefault(PageItemUri);

    private async Task TogglePageItemAsync()
    {
        string uri = PageItemUri;
        var page = _page;
        var item = _currentItem;
        if (uri == "" || _library.IsSaving)
            return;
        if (page == Page.Artist ? !_spotify.CanFollow : !_spotify.CanLike)
        {
            OpenWelcome();
            return;
        }
        bool save = !IsPageItemSaved;
        await _library.SetSavedAsync(uri, item, page == Page.Artist, save);
        if (IsDisposed)
            return;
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
}
