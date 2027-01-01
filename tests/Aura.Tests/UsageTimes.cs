namespace Aura;

internal sealed partial class MainWindow
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);

    /// <summary>
    /// Work of the whole process in each situation, with a real window. It counts cycles, because
    /// the processor time of Windows goes in steps of 16 ms and misses most of the short frames.
    /// </summary>
    internal static void MeasureUsage()
    {
        const int seconds = 4;
        var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        DemoCovers.AddTo(window.CoverStore.Pictures);
        window.Canvas.Scale = window.DeviceDpi / 96f;
        window.ClientSize = new(window.Canvas.ToPixels(1170), window.Canvas.ToPixels(758));
        window.FillWithDemoMusic();
        window.Tracks.AddRange(window._demoSongs);
        var timedWords = LyricsFile.Parse(TimedLyricsFile);
        var probe = new PaintProbe();

        async Task Measure(string name, Action prepare)
        {
            prepare();
            window.Invalidate();
            await Task.Delay(700);
            probe.TakeReport();
            QueryProcessCycleTime(GetCurrentProcess(), out ulong before);
            long start = Stopwatch.GetTimestamp();
            await Task.Delay(seconds * 1000);
            QueryProcessCycleTime(GetCurrentProcess(), out ulong after);
            double used = (after - before) / 1e6;
            double wall = Stopwatch.GetElapsedTime(start).TotalSeconds;
            Console.WriteLine(
                $"{name, -30} {used / wall, 5:0} million cycles/s  {probe.TakeReport()}"
            );
        }

        window.Shown += async (s, e) =>
        {
            probe.AssignHandle(window.Handle);
            window.Motion.IsEnabled = true;
            await Task.Delay(1500);
            await Measure("Home, paused", () =>
            {
                window.Page = Page.Home;
                window.Player.IsPlaying = false;
            });
            await Measure("Home, playing", () => window.Player.IsPlaying = true);
            await Measure("Home, playing, DJ with photo", () =>
                window.Settings.ShowsCoverOnDj = true
            );
            await Measure("Liked Songs, playing", () =>
            {
                window.Settings.ShowsCoverOnDj = false;
                window.Page = Page.Liked;
            });
            await Measure("Lyrics, no light", () =>
            {
                window.Settings.UsesCoverLight = false;
                window.Page = Page.NowPlaying;
            });
            await Measure("Lyrics, clouds", () => window.Settings.UsesCoverLight = true);
            await Measure("Lyrics, clouds and words", () =>
            {
                window.NowPlayingScreen.SongLyrics.Current = timedWords;
                window.Player.PositionMs = 0;
                window.Player.PositionUpdatedAt = NowMs;
            });
            await Measure("Lyrics, paused", () => window.Player.IsPlaying = false);
            await Measure("Minimised, playing", () =>
            {
                window.Player.IsPlaying = true;
                window.WindowState = FormWindowState.Minimized;
            });
            window.Close();
        };
        Application.Run(window);
    }
}
