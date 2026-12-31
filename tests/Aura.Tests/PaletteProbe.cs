namespace Aura;

/// <summary>
/// Opens the palette over the other apps for real, to see who has the keyboard and how much memory
/// it takes. It has invented music and an empty profile, and lasts two seconds.
/// </summary>
internal sealed partial class MainWindow
{
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);

    internal static void ProbePalette()
    {
        const uint up = 2;
        // Keys that no app is likely to have, only while this runs.
        Keys[] keys = [Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.F23];
        using var window = new MainWindow(
            true,
            testApi: new SpotifyClient(new FakeSpotifyServer())
        );
        window.FillWithDemoMusic();
        window.StartPosition = FormStartPosition.Manual;
        window.WindowState = FormWindowState.Minimized;
        window.ShowInTaskbar = false;
        _ = window.Handle;
        window.Settings.UsesGlobalPalette = true;
        window.Settings.PaletteKeys = (int)(Keys.Control | Keys.Alt | Keys.Shift | Keys.F23);
        window.RegisterShortcut = window.RegisterWithWindows;
        window.ApplyGlobalShortcuts();
        void Wait(int durationMs)
        {
            for (long end = NowMs + durationMs; NowMs < end; Thread.Sleep(5))
                Application.DoEvents();
        }
        long ReadMemory()
        {
            using var self = Process.GetCurrentProcess();
            return self.PrivateMemorySize64 >> 20;
        }
        void PressShortcut()
        {
            foreach (var key in keys)
                keybd_event((byte)key, 0, 0, 0);
            foreach (var key in keys.Reverse())
                keybd_event((byte)key, 0, up, 0);
        }
        Wait(200);
        IntPtr before = GetForegroundWindow();
        long memoryBefore = ReadMemory();
        long pressedAt = NowMs;
        PressShortcut();
        while (window.GlobalPalette?.Visible != true && NowMs - pressedAt < 1500)
            Application.DoEvents();
        long openedMs = NowMs - pressedAt;
        Wait(500);
        var palette = window.GlobalPalette;
        Console.WriteLine(
            $"opened {palette != null} in {openedMs} ms, taken {window.IsPaletteShortcutTaken}"
        );
        if (palette != null)
        {
            var area = Screen.FromControl(palette).WorkingArea;
            Console.WriteLine(
                $"keyboard {GetForegroundWindow() == palette.Handle && palette.Box.Focused}, "
                    + $"bounds {palette.Bounds} in {area}, dpi {palette.DeviceDpi}, "
                    + $"main window {window.WindowState}, memory {memoryBefore} -> {ReadMemory()} MB"
            );
            palette.HandleKey(Keys.Escape);
        }
        Wait(400);
        Console.WriteLine(
            $"returned {GetForegroundWindow() == before}, closed {window.GlobalPalette == null}, "
                + $"main window {window.WindowState}, memory {ReadMemory()} MB"
        );
        UnregisterHotKey(window.Handle, PaletteShortcut);
    }
}
