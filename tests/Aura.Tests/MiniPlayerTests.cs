namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestMiniLyrics(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window.Motion.IsEnabled = false;
        window.Player.IsPlaying = true;
        window.NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(
            """
            [00:05.00]Short line
            [00:10.00]An invented line that is a bit longer than the others
            [00:15.00]And a very long invented line, with so many words that it needs two whole rows and still has a little more to say
            """
        );
        window.NowPlayingScreen.SongLyrics.TrackId = window.Player.CurrentTrack.Id;
        window.MiniPlayer.Toggle();
        var size = new Size((int)MiniPlayer.MiniWidth, (int)MiniPlayer.MiniHeight);
        void DrawAt(int second, string name)
        {
            window.Player.PositionMs = second * 1000;
            window.Player.PositionUpdatedAt = NowMs;
            SaveReportSnapshot(window, dir, name, size);
        }
        DrawAt(1, "mini-lyrics-before");
        check(
            window.MiniPlayer.FindMiniLyric() < 0 && window.NowPlayingScreen.LyricsTimer.Enabled,
            "the mini player waits for the first line with its controls"
        );
        DrawAt(6, "mini-lyrics-short");
        check(
            window.NowPlayingScreen.LastLyricLine == 0,
            "the mini player shows the line that is sung"
        );
        DrawAt(11, "mini-lyrics-medium");
        DrawAt(16, "mini-lyrics-long");
        check(
            window.NowPlayingScreen.LastLyricLine == 2 && window.Widgets.HitAreas.Count > 0,
            "the lyrics move on and the keyboard still finds the controls"
        );
        window.Widgets.Pointer = new(120, 30);
        DrawAt(16, "mini-lyrics-pointer");
        check(
            window.MiniPlayer.FindMiniLyric() < 0,
            "the pointer brings the controls of the mini player"
        );
        window.Widgets.Pointer = new(-1, -1);
        window.Widgets.FocusedArea = 0;
        check(window.MiniPlayer.FindMiniLyric() < 0, "and so does the keyboard");
        window.Widgets.FocusedArea = -1;
        window.Player.IsPlaying = false;
        check(window.MiniPlayer.FindMiniLyric() < 0, "in pause the controls stay");
        window.Player.IsPlaying = true;
        window.Settings.ShowsMiniLyrics = false;
        check(
            window.MiniPlayer.FindMiniLyric() < 0 && !window.NowPlayingScreen.ShowsLyrics,
            "without the setting the mini player asks for no lyrics"
        );
        window.Settings.ShowsMiniLyrics = true;
        window.ChangeSetting(() => window.Settings.Theme = Theme.Light);
        DrawAt(11, "mini-lyrics-light");
        window.ChangeSetting(() => window.Settings.Theme = Theme.Dark);
        window.MiniPlayer.Toggle();
        check(
            !window.NowPlayingScreen.ShowsLyrics && !window.NowPlayingScreen.LyricsTimer.Enabled,
            "Home needs no lyrics after the mini player"
        );
    }
}
