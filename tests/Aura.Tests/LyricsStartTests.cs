namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>The lyrics start at the top and wait there for the line that is sung.</summary>
    private static void TestLyricsStart(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window.Player.IsPlaying = false;
        window.Motion.IsEnabled = false;
        window.Navigate(Page.NowPlaying);
        window.NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(
            string.Join("\n", Enumerable.Range(0, 40).Select(i => $"[00:{i:00}.00]Verse {i + 1}"))
        );
        window.NowPlayingScreen.SongLyrics.TrackId = window.Player.CurrentTrack.Id;
        var size = new Size(1170, 758);
        float DrawAt(int second, string name = null)
        {
            window.Player.PositionMs = second * 1000 + 100;
            window.Player.PositionUpdatedAt = NowMs;
            window.ClientSize = size;
            using var image = new Bitmap(size.Width, size.Height);
            using (var graphics = Graphics.FromImage(image))
                window.DrawWindow(graphics);
            if (name != null)
                image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            return window.NowPlayingScreen.LyricOffset;
        }
        float start = DrawAt(0, "lyrics-start");
        check(
            start < 0 && DrawAt(1) == start && window.NowPlayingScreen.LastLyricLine == 1,
            "the first lines light up without moving the lyrics"
        );
        float later = DrawAt(10, "lyrics-moving");
        check(
            later > start && DrawAt(11) > later,
            "the lyrics move once the line reaches its usual height"
        );
        DrawAt(0);
        window.ScrollRows(1);
        check(DrawAt(0) > start, "the wheel moves the lyrics at once from the start");
    }
}
