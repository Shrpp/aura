namespace Aura;

internal sealed partial class MainWindow
{
    internal static bool IsLikedShortcut(MediaItem item) => item.Id == "";

    internal static string FormatTrackCount(int count) =>
        count == 1
            ? Translate("1 song")
            : count.ToString("N0", CurrentCulture) + " " + Translate("songs");

    internal void OpenItem(MediaItem item)
    {
        if (IsLikedShortcut(item))
            Navigate(Page.Liked);
        else if (Page == Page.FollowedArtists)
            OpenArtist(item);
        else
            Navigate(CollectionScreen.GetItemPage(), item);
    }

    internal void DrawSignInPrompt() =>
        DrawEmptyState(
            Translate("Connect your account"),
            Translate("Sign in to Spotify to see your library and devices."),
            Translate("Connect Spotify"),
            () => GuideScreen.OpenWelcome()
        );
}
