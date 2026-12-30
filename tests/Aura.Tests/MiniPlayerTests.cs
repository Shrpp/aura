namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestMiniLyrics(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window._motion.IsEnabled = false;
        window._isPlaying = true;
        window._songLyrics.Current = Lyrics.Parse(
            """
            [00:05.00]Short line
            [00:10.00]An invented line that is a bit longer than the others
            [00:15.00]And a very long invented line, with so many words that it needs two whole rows and still has a little more to say
            """
        );
        window._songLyrics.TrackId = window._currentTrack.Id;
        window.ToggleMiniPlayer();
        var size = new Size((int)MiniWidth, (int)MiniHeight);
        void DrawAt(int second, string name)
        {
            window._positionMs = second * 1000;
            window._positionUpdatedAt = NowMs;
            SaveReportSnapshot(window, dir, name, size);
        }
        DrawAt(1, "mini-lyrics-before");
        check(
            window.FindMiniLyric() < 0 && window._lyricsTimer.Enabled,
            "the mini player waits for the first line with its controls"
        );
        DrawAt(6, "mini-lyrics-short");
        check(window._lastLyricLine == 0, "the mini player shows the line that is sung");
        DrawAt(11, "mini-lyrics-medium");
        DrawAt(16, "mini-lyrics-long");
        check(
            window._lastLyricLine == 2 && window._widgets.HitAreas.Count > 0,
            "the lyrics move on and the keyboard still finds the controls"
        );
        window._widgets.Pointer = new(120, 30);
        DrawAt(16, "mini-lyrics-pointer");
        check(window.FindMiniLyric() < 0, "the pointer brings the controls of the mini player");
        window._widgets.Pointer = new(-1, -1);
        window._widgets.FocusedArea = 0;
        check(window.FindMiniLyric() < 0, "and so does the keyboard");
        window._widgets.FocusedArea = -1;
        window._isPlaying = false;
        check(window.FindMiniLyric() < 0, "in pause the controls stay");
        window._isPlaying = true;
        window._settings.ShowsMiniLyrics = false;
        check(
            window.FindMiniLyric() < 0 && !window.ShowsLyrics,
            "without the setting the mini player asks for no lyrics"
        );
        window._settings.ShowsMiniLyrics = true;
        window.ChangeSetting(() => window._settings.Theme = Theme.Light);
        DrawAt(11, "mini-lyrics-light");
        window.ChangeSetting(() => window._settings.Theme = Theme.Dark);
        window.ToggleMiniPlayer();
        check(
            !window.ShowsLyrics && !window._lyricsTimer.Enabled,
            "Home needs no lyrics after the mini player"
        );
    }
}
