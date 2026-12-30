namespace Aura;

/// <summary>Follows artists and saves albums. Both are the same request for Spotify.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The address of the album or artist in this page, or an empty text.</summary>
    private string PageItemUri =>
        Page is Page.Album or Page.Artist && IsValidId(CurrentItem?.Id)
            ? $"spotify:{GetLinkKind(Page)}:{CurrentItem.Id}"
            : "";

    internal bool IsPageItemSaved => Library.Saved.GetValueOrDefault(PageItemUri);

    internal async Task TogglePageItemAsync()
    {
        string uri = PageItemUri;
        var page = Page;
        var item = CurrentItem;
        if (uri == "" || Library.IsSaving)
            return;
        if (page == Page.Artist ? !Spotify.CanFollow : !Spotify.CanLike)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        bool save = !IsPageItemSaved;
        await Library.SetSavedAsync(uri, item, page == Page.Artist, save);
        if (IsDisposed)
            return;
        Notices.Show(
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
