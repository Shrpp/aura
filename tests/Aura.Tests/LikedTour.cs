namespace Aura;

/// <summary>
/// Liked Songs in a real window, with invented music that arrives little by little, or the page
/// of the lyrics.
/// </summary>
internal sealed partial class MainWindow
{
    internal static void ShowLikedTour(string language, bool showsLyrics, bool showsSongChange)
    {
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(new FakeSpotifyServer(), EarlierScopes)
        );
        DemoCovers.AddTo(window.CoverStore.Pictures);
        window.ChangeSetting(() => window.Settings.Language = language);
        window.Canvas.Scale = window.DeviceDpi / 96f;
        window.ClientSize = new(window.Canvas.ToPixels(1170), window.Canvas.ToPixels(758));
        window.FillWithDemoMusic();
        window.NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 40)
                    .Select(i => $"[{i / 15:00}:{i * 4 % 60:00}.00]Test verse {i}")
            )
        );
        window.NowPlayingScreen.SongLyrics.TrackId = window.Player.CurrentTrack.Id;
        window.Page = showsLyrics || showsSongChange ? Page.NowPlaying : Page.Liked;
        window.TrackListScreen.TrackTotal = 300;
        window.HasMoreTracks = window.LikedReader.IsRunning = true;
        using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (s, e) =>
        {
            window.Tracks.AddRange(window._demoSongs);
            if (window.Tracks.Count >= window.TrackListScreen.TrackTotal)
            {
                window.HasMoreTracks = window.LikedReader.IsRunning = false;
                timer.Stop();
            }
            window.Invalidate();
        };
        // Each song starts 14 seconds before its end, and the next one follows it.
        using var songs = new System.Windows.Forms.Timer { Interval = 50 };
        songs.Tick += (s, e) =>
        {
            var player = window.Player;
            if (player.ProgressMs < player.CurrentTrack.Duration || player.Upcoming.Count == 0)
                return;
            var next = player.Upcoming[0];
            player.Upcoming.RemoveAt(0);
            player.SetPlaybackState(next, next.Duration - 14000, true);
            Console.WriteLine($"next song, {player.Upcoming.Count} left");
        };
        var probe = new PaintProbe();
        using var reports = new System.Windows.Forms.Timer { Interval = 4000 };
        reports.Tick += (s, e) => Console.WriteLine(probe.TakeReport());
        window.Shown += (s, e) =>
        {
            // The tests keep everything still.
            window.Motion.IsEnabled = true;
            timer.Start();
            if (showsSongChange)
            {
                var song = window.Player.CurrentTrack;
                window.Player.Upcoming.Clear();
                window.Player.Upcoming.AddRange(
                    window._demoSongs.Where(next => next.Id != song.Id)
                );
                window.Player.SetPlaybackState(song, song.Duration - 14000, true);
                songs.Start();
            }
            probe.AssignHandle(window.Handle);
            reports.Start();
        };
        Application.Run(window);
    }
}
