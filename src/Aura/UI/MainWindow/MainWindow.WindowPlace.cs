namespace Aura;

/// <summary>Opens the window where it was, unless that screen is no longer there.</summary>
internal sealed partial class MainWindow
{
    private void RestoreWindowPlace()
    {
        int[] saved = Settings.WindowBounds;
        if (IsTestMode || saved?.Length != 4)
            return;
        var bounds = new Rectangle(saved[0], saved[1], saved[2], saved[3]);
        if (!IsReachable(bounds, Screen.AllScreens.Select(screen => screen.WorkingArea)))
            return;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        if (Settings.IsMaximized)
            WindowState = FormWindowState.Maximized;
    }

    /// <summary>The top bar must be on a screen, because the window is moved from there.</summary>
    internal static bool IsReachable(Rectangle bounds, IEnumerable<Rectangle> screens)
    {
        const int minVisible = 200;
        var topBar = new Rectangle(bounds.X, bounds.Y, bounds.Width, (int)TopBarHeight);
        return screens.Any(screen =>
        {
            var visible = Rectangle.Intersect(screen, topBar);
            return visible.Width >= minVisible && visible.Height >= topBar.Height / 2;
        });
    }

    private void SaveWindowPlace()
    {
        if (IsTestMode)
            return;
        var bounds =
            IsMiniPlayer || IsFullScreen ? RestoredBounds
            : WindowState == FormWindowState.Normal ? Bounds
            : RestoreBounds;
        Settings.WindowBounds = [bounds.X, bounds.Y, bounds.Width, bounds.Height];
        Settings.IsMaximized = IsFullScreen
            ? _wasMaximized
            : WindowState == FormWindowState.Maximized;
        try
        {
            Settings.Save(AppSettings.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The window simply opens in the middle next time.
        }
    }
}
