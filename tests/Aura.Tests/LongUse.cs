using System.Diagnostics;

namespace Aura;

/// <summary>
/// Measures what the drawing times do not show: how long Aura takes to open and whether its memory
/// grows after a lot of use. Invented music and an empty profile.
/// </summary>
internal sealed partial class MainWindow
{
    private const int GdiObjects = 0;
    private const int UserObjects = 1;

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int kind);

    /// <summary>From the start of the process until the first picture is on the window.</summary>
    internal static void MeasureStartup()
    {
        var startedAt = Process.GetCurrentProcess().StartTime;
        double GetElapsedMs() => (DateTime.Now - startedAt).TotalMilliseconds;
        double entryMs = GetElapsedMs();
        var window = new MainWindow();
        double createdMs = GetElapsedMs();
        window.Shown += (s, e) =>
        {
            // The window adds its own work first, so this comes after all of it.
            window.Update();
            Console.WriteLine(
                $"{System.Runtime.JitInfo.GetCompiledMethodCount()} methods compiled while opening, {System.Runtime.JitInfo.GetCompilationTime().TotalMilliseconds:0} ms; entry {entryMs:0} created {createdMs:0} ready {GetElapsedMs():0} ms"
            );
            window.BeginInvoke(() => Environment.Exit(0));
        };
        Application.Run(window);
    }

    /// <summary>
    /// What Aura does with a library of 6,700 songs in the thread of the window. More than one
    /// frame, 16 ms, is a small stop.
    /// </summary>
    internal static void MeasureStops()
    {
        using var window = new MainWindow();
        using var likes = window.LikedSongs;
        var songs = CreateManySongs(6700);
        Pump(likes.SaveAsync(songs.Count, songs));
        Dj.SaveMusic(
            new(
                DateTime.Today,
                songs.Count,
                [
                    new(songs.Take(150).ToList(), 1.7, IsLiked: true),
                    new(songs.Skip(3000).Take(450).ToList(), 2),
                ],
                Enumerable.Range(0, 20000).Select(i => i * 7919L * 104729).ToHashSet()
            )
        );

        void Measure(string name, Action action)
        {
            long start = Stopwatch.GetTimestamp();
            action();
            double first = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var times = new double[9];
            for (int i = 0; i < times.Length; i++)
            {
                start = Stopwatch.GetTimestamp();
                action();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(times);
            Console.WriteLine($"{name, -34} first {first, 6:0.0} ms, then {times[4], 6:0.0} ms");
        }

        Measure("read the music of the DJ", () => Dj.ReadSavedMusic());
        Measure("read all the Liked Songs", () => likes.ReadSaved());
        Measure("codes of the editions", () => LikedSongs.GetEditions(songs));
        Measure("add the listed songs", () => likes.AddListed(songs));
        Measure("prepare the mix of the day, whole", () =>
            Pump(window.Dj.PrepareDailyMixAsync(() => true))
        );
        Measure("choose a mix", window.Dj.PlanDailyMix);
        var music = Dj.ReadSavedMusic();
        var liked = window.Dj.ReadWholeLiked();
        Measure("fill the mixer", () => window.Dj.CreateMixer(music, false, liked));
    }

    /// <summary>
    /// Memory after reading a long list of Liked Songs three times, as the DJ, the hearts and the
    /// search do, and then with the lyrics open.
    /// </summary>
    internal static void MeasureMemory()
    {
        var window = new MainWindow();
        window.Shown += async (s, e) =>
        {
            void Report(string moment)
            {
                using var process = Process.GetCurrentProcess();
                Console.WriteLine(
                    $"{moment, -24} {process.PrivateMemorySize64 / 1048576.0, 6:0.0} MB private, "
                        + $"{GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576.0, 5:0.0} MB of .NET, "
                        + $"{GC.CollectionCount(2)} full collections"
                );
            }
            await Task.Delay(1500);
            Report("open");
            var songs = CreateManySongs(6700);
            await window.LikedSongs.SaveAsync(songs.Count, songs);
            songs = null;
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
            Report("list saved and cleaned");
            List<Song> kept = null;
            for (int i = 0; i < 3; i++)
                kept = await Task.Run(() => window.LikedSongs.ReadSaved().Tracks);
            Report("read three times");
            window.FillWithDemoMusic();
            window.Player.IsPlaying = true;
            // The guide for new users would cover the page.
            window.OpenOverlay = Overlay.None;
            window.Page = Page.NowPlaying;
            window.Invalidate();
            await Task.Delay(3000);
            Report("lyrics, after 3 s");
            // Aura cleans by itself when nothing moves.
            await Task.Delay(32_000);
            Report("after 35 s");
            GC.KeepAlive(kept);
            Environment.Exit(0);
        };
        Application.Run(window);
    }

    /// <summary>Opens pages, covers and panels again and again, much faster than a person.</summary>
    internal static void MeasureLongUse(int seconds)
    {
        const int reports = 6;
        var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.Canvas.Scale = window.DeviceDpi / 96f;
        window.ClientSize = new(window.Canvas.ToPixels(1170), window.Canvas.ToPixels(758));
        window.CenterToScreen();
        window.FillWithDemoMusic();
        window.Motion.IsEnabled = true;
        window.Shown += async (s, e) =>
        {
            using var process = Process.GetCurrentProcess();
            var clock = Stopwatch.StartNew();
            Page[] pages = [Page.Home, Page.Playlists, Page.Liked, Page.Settings, Page.NowPlaying];
            int visits = 0;
            for (int report = 1; report <= reports; report++)
            {
                while (clock.Elapsed.TotalSeconds < seconds * report / (double)reports)
                {
                    window.Navigate(pages[visits % pages.Length]);
                    // Each visit brings covers that were never seen, as real music does.
                    for (int i = 0; i < 4; i++)
                        window.CoverStore.Pictures["new:" + visits + ":" + i] = DemoCovers.Create(
                            visits + i
                        );
                    window.CoverStore.Trim();
                    window.Notices.Show("Visit " + visits, 1);
                    window.Update();
                    window.ScrollRows(2);
                    await Task.Delay(25);
                    if (visits % 7 == 0)
                    {
                        window.QuickPalette.Open();
                        window.Update();
                        window.CloseOverlay();
                    }
                    visits++;
                }
                process.Refresh();
                double privateMb = process.PrivateMemorySize64 / 1048576.0;
                double managedMb = GC.GetTotalMemory(true) / 1048576.0;
                Console.WriteLine(
                    $"{visits, 5} visits {privateMb, 6:0.0} MB private {managedMb, 5:0.0} MB managed "
                        + $"{GetGuiResources(process.Handle, GdiObjects), 4} GDI "
                        + $"{GetGuiResources(process.Handle, UserObjects), 4} USER "
                        + $"{process.HandleCount, 5} handles {window.History.Count, 4} pages back"
                );
            }
            window.Close();
        };
        Application.Run(window);
    }
}
