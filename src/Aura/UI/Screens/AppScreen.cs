namespace Aura;

/// <summary>
/// A page or a panel. It keeps its own state and draws itself, and asks the window for what every
/// page shares: moving to another page, notices and covers.
/// </summary>
internal abstract class AppScreen(MainWindow window)
{
    protected MainWindow Window { get; } = window;

    protected Canvas Canvas => Window.Canvas;
    protected Widgets Widgets => Window.Widgets;
    protected Motion Motion => Window.Motion;
    protected AppSettings Settings => Window.Settings;
    protected SpotifyClient Spotify => Window.Spotify;
    protected Library Library => Window.Library;
    protected LikedSongs LikedSongs => Window.LikedSongs;
    protected Player Player => Window.Player;
    protected Dj Dj => Window.Dj;
    protected AudioOutput Output => Window.Output;
    protected SoloistReceiver Receiver => Window.Receiver;
    protected bool IsTestMode => Window.IsTestMode;
    protected bool IsDisposed => Window.IsDisposed;

    protected float ContentLeft => Window.ContentLeft;
    protected float ContentRight => Window.ContentRight;
    protected float ContentWidth => Window.ContentWidth;

    /// <summary>Where the player starts, which is where every page ends.</summary>
    protected float PlayerTop => Window.PlayerTop;

    /// <summary>Asks for a new drawing.</summary>
    protected void Invalidate() => Window.Invalidate();

    /// <summary>Runs something that takes time, and shows its error if it fails.</summary>
    protected void RunAndReport(Func<Task> action) => Window.RunAndReport(action);

    protected void Navigate(Page page, MediaItem item = null) => Window.Navigate(page, item);

    protected void ShowToast(string message, int seconds = 5) =>
        Window.Notices.Show(message, seconds);

    protected void ShowToast(Toast toast, int seconds = 5) => Window.Notices.Show(toast, seconds);

    protected void DrawCover(
        string url,
        float x,
        float y,
        float size,
        string icon = Icons.MusicNote
    ) => Window.CoverStore.Draw(url, x, y, size, icon);
}
