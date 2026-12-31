namespace Aura;

/// <summary>
/// Closing the window while music plays on this PC leaves Aura next to the clock. Without music
/// it closes completely, so that nothing keeps using memory.
/// </summary>
internal sealed partial class MainWindow
{
    private NotifyIcon _trayIcon;
    private bool _isExiting;

    private bool StaysOpenOnClose(CloseReason reason) =>
        Settings.KeepsPlayingOnClose
        && !_isExiting
        && reason == CloseReason.UserClosing
        && Player.IsPlaying
        && Player.CanControlLocally;

    private void HideToTray()
    {
        if (OpenOverlay != Overlay.None)
            CloseOverlay();
        OpenMenu?.Close();
        _trayIcon ??= CreateTrayIcon();
        _trayIcon.Visible = true;
        Hide();
        ReleaseDrawings();
        if (Settings.KnowsTray)
            return;
        ChangeSetting(() => Settings.KnowsTray = true);
        _trayIcon.ShowBalloonTip(
            6000,
            Translate("The music goes on"),
            Translate("Aura is next to the clock. Click it to return, or use the right button."),
            ToolTipIcon.None
        );
    }

    private NotifyIcon CreateTrayIcon()
    {
        var menu = CreateMenu();
        // The texts are set each time because the language and the music change.
        menu.Opening += (s, e) =>
        {
            FillMenu(
                menu,
                [
                    new(Translate("Open Aura"), ShowFromTray, Icons.Forward),
                    MenuEntry.Separator,
                    new(
                        Player.IsPlaying ? Translate("Pause") : Translate("Play"),
                        () => RunAndReport(Player.TogglePlaybackAsync),
                        Player.IsPlaying ? Icons.Pause : Icons.Play
                    ),
                    new(
                        Translate("Next"),
                        () => RunAndReport(() => Player.SkipTrackAsync(1)),
                        Icons.Next
                    ),
                    MenuEntry.Separator,
                    new(Translate("Exit"), ExitCompletely, Icons.Exit),
                ]
            );
            e.Cancel = false;
        };
        var icon = new NotifyIcon
        {
            Icon = Icon,
            Text = "Aura",
            ContextMenuStrip = menu,
        };
        icon.MouseClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowFromTray();
        };
        return icon;
    }

    internal void ShowFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        if (_trayIcon != null)
            _trayIcon.Visible = false;
        Activate();
        Invalidate();
    }

    internal void ExitCompletely()
    {
        _isExiting = true;
        Close();
    }

    private void DisposeTray()
    {
        if (_trayIcon == null)
            return;
        // Without this, Windows keeps the icon until the pointer passes over it.
        _trayIcon.Visible = false;
        _trayIcon.ContextMenuStrip.Dispose();
        _trayIcon.Dispose();
    }
}
