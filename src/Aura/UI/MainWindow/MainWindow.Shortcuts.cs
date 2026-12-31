namespace Aura;

/// <summary>The shortcuts that work with another app in front.</summary>
internal sealed partial class MainWindow
{
    private const int HotKeyMessage = 0x312;
    private const uint IgnoreRepeats = 0x4000;
    private const int ShowShortcut = 1;
    private const int LikeShortcut = 2;
    private const int PaletteShortcut = 3;

    /// <summary>What was asked to Windows, also when another app had it before.</summary>
    private readonly Dictionary<int, Keys> _askedShortcuts = [];

    /// <summary>The palette over the other apps, or null when it is closed.</summary>
    internal GlobalPalette GlobalPalette { get; private set; }

    /// <summary>Another app has the keys of the palette, so they do nothing.</summary>
    internal bool IsPaletteShortcutTaken { get; private set; }

    /// <summary>Asks Windows for some keys. The tests never take keys from the user.</summary>
    internal Func<int, Keys, bool> RegisterShortcut { get; set; }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    private bool RegisterWithWindows(int id, Keys keys)
    {
        uint modifiers =
            IgnoreRepeats
            | (keys.HasFlag(Keys.Alt) ? 1u : 0)
            | (keys.HasFlag(Keys.Control) ? 2u : 0)
            | (keys.HasFlag(Keys.Shift) ? 4u : 0);
        return RegisterHotKey(Handle, id, modifiers, (uint)(keys & Keys.KeyCode));
    }

    /// <summary>
    /// Another app may already own a combination, so Aura says when it cannot use it.
    /// </summary>
    internal void ApplyGlobalShortcuts()
    {
        if (!IsHandleCreated || IsTestMode && RegisterShortcut == null)
            return;
        Dictionary<int, Keys> wanted = [];
        if (Settings.UsesGlobalShortcuts)
        {
            wanted[ShowShortcut] = Keys.Control | Keys.Alt | Keys.A;
            wanted[LikeShortcut] = Keys.Control | Keys.Alt | Keys.L;
        }
        if (Settings.UsesGlobalPalette)
            wanted[PaletteShortcut] = (Keys)Settings.PaletteKeys;
        foreach (var (id, keys) in _askedShortcuts.ToArray())
            if (wanted.GetValueOrDefault(id) != keys)
            {
                if (!IsTestMode)
                    UnregisterHotKey(Handle, id);
                _askedShortcuts.Remove(id);
            }
        foreach (var (id, keys) in wanted)
        {
            if (!_askedShortcuts.TryAdd(id, keys))
                continue;
            bool isFree = (RegisterShortcut ?? RegisterWithWindows)(id, keys);
            if (id == PaletteShortcut)
                IsPaletteShortcutTaken = !isFree;
            if (!isFree)
                Notices.Show(
                    string.Format(
                        Translate("Another app already uses {0}."),
                        ShortcutKeys.Describe(keys)
                    )
                );
        }
    }

    private void RunShortcut(int id)
    {
        if (id == PaletteShortcut)
        {
            ToggleGlobalPalette();
            return;
        }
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

    private void ToggleGlobalPalette()
    {
        // The user pressed the same keys while choosing new ones.
        if (SettingsScreen.IsChoosingKeys)
        {
            SettingsScreen.StopChoosingKeys();
            return;
        }
        if (GlobalPalette != null)
        {
            GlobalPalette.Dismiss();
            return;
        }
        if (!Spotify.Connected)
        {
            ShowFromTray();
            GuideScreen.OpenWelcome();
            return;
        }
        var palette = GlobalPalette = new GlobalPalette(this, GetForegroundWindow());
        palette.FormClosed += (s, e) => ForgetGlobalPalette();
        palette.Show();
        palette.Activate();
        palette.Box.Focus();
        RunAndReport(palette.LoadSongsAsync);
    }

    private void ForgetGlobalPalette()
    {
        GlobalPalette = null;
        if (IsDisposed || Visible && WindowState != FormWindowState.Minimized)
            return;
        // Nobody sees the covers that the palette showed.
        CoverStore.VisibleCovers.Clear();
        ReleaseDrawings();
    }
}
