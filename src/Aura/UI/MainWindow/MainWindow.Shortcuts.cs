namespace Aura;

internal sealed partial class MainWindow
{
    private const int HotKeyMessage = 0x312;
    private const uint ControlAlt = 0x0001 | 0x0002;
    private const uint IgnoreRepeats = 0x4000;
    private const int ShowShortcut = 1;
    private const int LikeShortcut = 2;

    private bool _hasGlobalShortcuts;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    /// <summary>
    /// Another app may already own a combination, so Aura says when it cannot use it.
    /// </summary>
    private void ApplyGlobalShortcuts()
    {
        if (IsTestMode || !IsHandleCreated || _hasGlobalShortcuts == Settings.UsesGlobalShortcuts)
            return;
        _hasGlobalShortcuts = Settings.UsesGlobalShortcuts;
        (int Id, Keys Letter)[] shortcuts = [(ShowShortcut, Keys.A), (LikeShortcut, Keys.L)];
        foreach (var (id, letter) in shortcuts)
            if (!_hasGlobalShortcuts)
                UnregisterHotKey(Handle, id);
            else if (!RegisterHotKey(Handle, id, ControlAlt | IgnoreRepeats, (uint)letter))
                Notices.Show(
                    string.Format(Translate("Another app already uses Ctrl Alt {0}."), letter)
                );
    }

    private void RunShortcut(int id)
    {
        if (id == LikeShortcut)
        {
            if (Player.CurrentTrack != null)
                RunAndReport(() => ToggleLikeAsync(Player.CurrentTrack));
            return;
        }
        if (Visible && WindowState != FormWindowState.Minimized && ContainsFocus)
        {
            WindowState = FormWindowState.Minimized;
            return;
        }
        ShowFromTray();
    }
}
