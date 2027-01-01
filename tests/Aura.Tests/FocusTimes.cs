namespace Aura;

/// <summary>
/// Measures how the window moves while another program has the focus. It needs the real screen,
/// so it is not part of the suite.
/// </summary>
internal sealed partial class MainWindow
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int process);

    /// <summary>A small window of another process that takes the focus until it is closed.</summary>
    internal static void ShowFocusTaker()
    {
        using var window = new Form { Text = "Focus test", ClientSize = new(300, 120) };
        window.StartPosition = FormStartPosition.Manual;
        window.Location = Screen.PrimaryScreen.WorkingArea.Location;
        window.Shown += (s, e) => SetForegroundWindow(window.Handle);
        using var timer = new System.Windows.Forms.Timer { Interval = 20_000 };
        timer.Tick += (s, e) => window.Close();
        timer.Start();
        Application.Run(window);
    }

    internal static void MeasureFocus()
    {
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(new FakeSpotifyServer(), EarlierScopes)
        );
        DemoCovers.AddTo(window.CoverStore.Pictures);
        window.FillWithDemoMusic();
        window.Page = Page.NowPlaying;
        window.StartPosition = FormStartPosition.Manual;
        var screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen;
        window.Location = new(screen.WorkingArea.X + 40, screen.WorkingArea.Y + 40);
        var probe = new PaintProbe();
        async Task Sample(string name)
        {
            await Task.Delay(700);
            probe.TakeReport();
            window.Motion.Animate(2500);
            await Task.Delay(2500);
            Console.WriteLine(
                $"{name, -26} focus: {GetForegroundWindow() == window.Handle, -5} {probe.TakeReport()}"
            );
        }
        window.Shown += async (s, e) =>
        {
            probe.AssignHandle(window.Handle);
            window.Motion.IsEnabled = true;
            for (int round = 0; round < 6; round++)
            {
                window.Activate();
                SetForegroundWindow(window.Handle);
                await Sample("focused");
                AllowSetForegroundWindow(-1);
                using var other = Process.Start(Environment.ProcessPath, "--focus-taker");
                // The order changes, so that what comes first has no advantage.
                foreach (bool isFull in new[] { round % 2 == 0, round % 2 != 0 })
                {
                    ProcessSpeed.SetFull(isFull);
                    await Sample(isFull ? "other program, full speed" : "other program");
                }
                ProcessSpeed.SetFull(false);
                other.Kill();
            }
            window.Close();
        };
        Application.Run(window);
    }
}
