using System.Diagnostics;

namespace Aura;

/// <summary>
/// Measures real frames in a real window, with demo music and no account. It answers how smooth
/// the interface feels, which the drawing time alone cannot show.
/// </summary>
internal sealed partial class MainWindow
{
    private sealed class PaintProbe : NativeWindow
    {
        private readonly List<double> _startedAtMs = [];
        private readonly List<double> _durationsMs = [];

        protected override void WndProc(ref Message m)
        {
            const int paintMessage = 0xf;
            long start = Stopwatch.GetTimestamp();
            base.WndProc(ref m);
            if (m.Msg != paintMessage)
                return;
            _startedAtMs.Add(start * 1000.0 / Stopwatch.Frequency);
            _durationsMs.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        internal string TakeReport()
        {
            if (_startedAtMs.Count < 3)
                return "no frames";
            var gaps = _startedAtMs.Zip(_startedAtMs.Skip(1), (a, b) => b - a).Order().ToList();
            var paints = _durationsMs.Order().ToList();
            string report =
                $"{1000 / gaps.Average(), 5:0} fps, gap median {gaps[gaps.Count / 2]:0.0} "
                + $"worst {gaps[^1]:0.0} ms, paint median {paints[paints.Count / 2]:0.0} "
                + $"p95 {paints[paints.Count * 95 / 100]:0.0} ms";
            _startedAtMs.Clear();
            _durationsMs.Clear();
            return report;
        }
    }

    internal static void MeasureFrames()
    {
        var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.Canvas.Scale = window.DeviceDpi / 96f;
        window.ClientSize = new(window.Canvas.ToPixels(1170), window.Canvas.ToPixels(758));
        window.CenterToScreen();
        window.FillWithDemoMusic();
        window.NowPlayingScreen.SongLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        for (int i = 0; i < 12; i++)
            window.Tracks.AddRange(window._demoSongs);
        window.CurrentItem = window.Library.Playlists.Items[0];
        window.Motion.IsEnabled = true;
        PaintProbe probe = new PaintProbe();
        window.Shown += async (s, e) =>
        {
            probe.AssignHandle(window.Handle);
            async Task Measure(string name, Action action, int times = 6)
            {
                await Task.Delay(400);
                probe.TakeReport();
                for (int i = 0; i < times; i++)
                {
                    action();
                    await Task.Delay(120);
                }
                Console.WriteLine($"{name, -22} {probe.TakeReport()}");
            }
            foreach (var page in new[] { Page.Home, Page.Playlist, Page.Settings, Page.Search })
            {
                window.Page = page;
                long start = Stopwatch.GetTimestamp();
                window.Invalidate();
                window.Update();
                double firstMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                Console.WriteLine($"{page, -22} first paint {firstMs:0} ms");
                await Task.Delay(100);
            }
            window.Page = Page.Home;
            window.Invalidate();
            await Measure("Home, scrolling", () => window.ScrollRows(1));
            window.Page = Page.Playlist;
            window.PageGeneration++;
            window.Invalidate();
            await Measure("Playlist, scrolling", () => window.ScrollRows(3), 12);
            await Measure(
                "Change of light",
                () =>
                {
                    window.Backdrop.LightChangedAt = NowMs;
                    window.Backdrop.PreviousLight ??= (Bitmap)window.Backdrop.Light?.Clone();
                    window.Motion.Animate(Backdrop.ColorChangeMs);
                },
                1
            );
            window.Library.Playlists.Items.AddRange(window.Library.Playlists.Items.ToArray());
            var pages = new[] { Page.Playlists, Page.Home, Page.Settings };
            int turn = 0;
            await Measure("Change of page", () =>
            {
                window.StartCrossfade();
                window._pageShownAt = NowMs;
                window.Page = pages[turn++ % pages.Length];
                window.PageGeneration++;
                window.Invalidate();
            });
            window.Page = Page.NowPlaying;
            window.Invalidate();
            await Measure("Lyrics", () => window.Motion.Animate(400));
            static void ReportMemory(string state)
            {
                using var process = Process.GetCurrentProcess();
                double committedMb = process.PrivateMemorySize64 / 1048576.0;
                Console.WriteLine(
                    $"{state, -22} {committedMb:0.0} MB private, {GC.CollectionCount(0)} collections"
                );
            }
            ReportMemory("After using it");
            for (int frame = 0; frame < 4000; frame++)
            {
                window.ScrollTarget = frame / 40 % 60;
                window.Page = frame % 800 < 400 ? Page.Playlist : Page.Home;
                window.Refresh();
            }
            ReportMemory("After 4000 frames");
            window.WindowState = FormWindowState.Minimized;
            await Task.Delay(500);
            ReportMemory("Minimized");
            window.WindowState = FormWindowState.Normal;
            await Task.Delay(500);
            ReportMemory("Restored");
            window.Close();
        };
        Application.Run(window);
    }
}
