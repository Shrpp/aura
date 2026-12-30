namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestPalette(Action<bool, string> check, string dir)
    {
        check(
            QuickPalette.RankMatch("Canción de verano", "", "cancion") == 0
                && QuickPalette.RankMatch("La canción", "", "cancion") == 1
                && QuickPalette.RankMatch("Encanto", "", "can") == 2
                && QuickPalette.RankMatch("Night Drive", "Luna Park", "luna night") == 3
                && QuickPalette.RankMatch("Night Drive", "Luna Park", "sun") == null,
            "the palette ranks names by how they match"
        );
        FakeSpotifyServer server = new FakeSpotifyServer();
        using var window = new MainWindow(true, false, new SpotifyClient(server));
        window.FillWithDemoMusic();
        window.Player.IsPlaying = false;
        window.Motion.IsEnabled = false;
        var message = new Message();
        void Press(Keys key) => window.ProcessCmdKey(ref message, key);
        string GetSelected() =>
            window.QuickPalette.PaletteRows[window.QuickPalette.PaletteIndex].Name;
        void WaitForSongs()
        {
            for (int i = 0; i < 200 && window.QuickPalette.PaletteSongs.Count == 0; i++)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
        Press(Keys.Control | Keys.K);
        WaitForSongs();
        check(
            window.OpenOverlay == Overlay.Palette
                && window.Page == Page.Home
                && window.QuickPalette.PaletteRows.Count == QuickPalette.MaxPaletteRows
                && window.QuickPalette.PaletteSongs.Count > 0,
            "Ctrl K opens the palette over the page, with actions ready"
        );
        SaveReportSnapshot(window, dir, "palette-empty", new(1170, 758));
        check(GetSelected() == "Search Spotify", "Enter on an empty palette opens the search page");
        int requests = server.RequestCount;
        window.InputBox.Text = "a";
        SaveReportSnapshot(window, dir, "palette-results", new(1170, 758));
        SaveReportSnapshot(window, dir, "palette-results-compact", new(880, 610));
        check(
            window.OverlayBounds.Bottom <= window.PlayerTop
                && window.QuickPalette.PaletteRows.Count == QuickPalette.MaxPaletteRows
                && window.QuickPalette.PaletteRows[^1].Icon == Icons.Search
                && server.RequestCount == requests,
            "the results fit in the smallest window and ask Spotify nothing"
        );
        Press(Keys.Up);
        check(
            window.QuickPalette.PaletteIndex == QuickPalette.MaxPaletteRows - 1,
            "the arrows go around the palette"
        );
        window.InputBox.Text = "interface size";
        check(GetSelected() == "Interface size", "the palette finds a setting by its name");
        window.QuickPalette.RunPaletteRow(window.QuickPalette.PaletteIndex);
        check(
            window.OpenOverlay == Overlay.None
                && window.Page == Page.Settings
                && window.SettingsScreen.Section == SettingsScreen.SettingsSection.Appearance
                && window.QuickPalette.PaletteSongs.Count == 0,
            "a setting opens its section and the palette forgets the songs"
        );
        var playlist = window.Library.Playlists.Items[0];
        Press(Keys.Control | Keys.K);
        window.InputBox.Text = playlist.Name;
        window.QuickPalette.RunPaletteRow(window.QuickPalette.PaletteIndex);
        check(
            window.Page == Page.Playlist && window.CurrentItem == playlist,
            "a playlist opens from the palette"
        );
        Press(Keys.Control | Keys.K);
        window.InputBox.Text = "nothing like this";
        check(
            window.QuickPalette.PaletteRows.Count == 1,
            "without matches the search of Spotify is first"
        );
        Press(Keys.Control | Keys.K);
        check(
            window.Page == Page.Search && window.SearchScreen.SearchText == "nothing like this",
            "Ctrl K again takes the text to the search page"
        );
        Press(Keys.Control | Keys.K);
        window.InputBox.Text = "x";
        Press(Keys.Escape);
        check(
            window.OpenOverlay == Overlay.None
                && window.Page == Page.Search
                && window.InputBox.Text == "nothing like this"
                && window.InputBox.PlaceholderText == "Song, artist or playlist",
            "Esc closes the palette and the page keeps its own text"
        );

        // A long list of liked songs, to know that each key stays quick.
        window.QuickPalette.PaletteSongs = Enumerable
            .Range(0, 10000)
            .Select(i => new Song("spotify:track:" + i, "Invented song " + i, "Artist " + i, 1000))
            .ToList();
        window.QuickPalette.PaletteLikedCount = 9000;
        window.ToggleOverlay(Overlay.Palette);
        window.InputBox.Text = "song 8999";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        window.QuickPalette.FindInPalette();
        watch.Stop();
        Console.WriteLine($"palette, 10000 songs: {watch.Elapsed.TotalMilliseconds:0.0} ms");
        check(
            window.QuickPalette.PaletteRows[0].Name == "Invented song 8999"
                && watch.ElapsedMilliseconds < 250,
            "the palette finds one song among ten thousand"
        );
        window.CloseOverlay();

        window.ChangeSetting(() => window.Settings.Theme = Theme.Light);
        SetLanguage("de");
        Press(Keys.Control | Keys.K);
        window.InputBox.Text = "s";
        SaveReportSnapshot(window, dir, "palette-light-de", new(880, 610));
        SetLanguage("en");
        window.ChangeSetting(() => window.Settings.Theme = Theme.Dark);
    }

    private static void TestSearchBoxAndKeys(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window.Motion.IsEnabled = false;
        SaveReportSnapshot(window, dir, "search-box", new(1170, 758));
        SaveReportSnapshot(window, dir, "search-box-compact", new(880, 610));
        var box = window.Widgets.HitAreas[window.Widgets.FindHitArea(new(330, 30))];
        window.ExecuteAndReport(box.Action);
        check(
            window.Page == Page.Search && window.OpenOverlay == Overlay.None,
            "a click on the search box lets the user type at once"
        );
        SaveReportSnapshot(window, dir, "search-box-open", new(1170, 758));
        window.CurrentItem = window.Library.Playlists.Items[0];
        window.Page = Page.Playlist;
        window.Tracks.AddRange(Enumerable.Repeat(window._demoSongs, 6).SelectMany(songs => songs));
        window.ScrollTarget = 8;
        window.SnapScroll();
        SaveReportSnapshot(window, dir, "search-box-list-compact", new(880, 610));
        window.ScrollTarget = 0;
        window.Page = Page.Settings;
        window.SettingsScreen.Open(SettingsScreen.SettingsSection.Keyboard);
        window.Settings.UsesGlobalShortcuts = true;
        SaveReportSnapshot(window, dir, "keyboard", new(1170, 1100));
        SetLanguage("fr");
        SaveReportSnapshot(window, dir, "keyboard-fr-compact", new(880, 610));
        window.ChangeSetting(() => window.Settings.Theme = Theme.Light);
        SetLanguage("es");
        SaveReportSnapshot(window, dir, "keyboard-light-es", new(1170, 758));
        SetLanguage("en");
        window.ChangeSetting(() => window.Settings.Theme = Theme.Dark);
    }

    private static void TestFullScreen(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window.Player.IsPlaying = true;
        window.Motion.IsEnabled = false;
        window.NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 40)
                    .Select(i => $"[00:{i:00}.00]An invented verse, line {i + 1}")
            )
        );
        window.NowPlayingScreen.SongLyrics.TrackId = window.Player.CurrentTrack.Id;
        window.Player.PositionMs = 9100;
        window.Player.PositionUpdatedAt = NowMs;
        // Windows centres the window when it creates it.
        _ = window.Handle;
        var before = window.Bounds;
        var message = new Message();
        void Press(Keys key) => window.ProcessCmdKey(ref message, key);
        Press(Keys.F11);
        check(
            window.IsFullScreen
                && window.Page == Page.NowPlaying
                && window.RestoredBounds == before
                && window.Bounds.Width >= Screen.FromControl(window).Bounds.Width,
            "F11 shows the lyrics on the whole screen"
        );
        SaveReportSnapshot(window, dir, "full-screen-controls", new(1920, 1080));
        int withControls = window.Widgets.HitAreas.Count;
        window._controlsUntil = NowMs - 1;
        window.CheckFullScreen(NowMs);
        SaveReportSnapshot(window, dir, "full-screen", new(1920, 1080));
        SaveReportSnapshot(window, dir, "full-screen-small", new(1280, 720));
        check(
            !window._showsControls
                && window.Widgets.HitAreas.Count < withControls
                && window.PlayerBar.VolumeArea == default,
            "the controls leave when the pointer rests"
        );
        Press(Keys.Control | Keys.Q);
        window.CheckFullScreen(NowMs);
        check(window._showsControls, "a panel brings the controls back");
        Press(Keys.Escape);
        check(window.IsFullScreen, "Esc closes the panel first");
        Press(Keys.Escape);
        check(
            !window.IsFullScreen && window.Page == Page.Home && window.Bounds == before,
            "Esc leaves full screen and returns to the earlier page and place"
        );
        window.Navigate(Page.NowPlaying);
        SaveReportSnapshot(window, dir, "full-screen-button", new(1170, 758));
        SaveReportSnapshot(window, dir, "full-screen-button-compact", new(880, 610));
        before = window.Bounds;
        Press(Keys.F11);
        window.Navigate(Page.Settings);
        check(
            !window.IsFullScreen && window.Page == Page.Settings && window.Bounds == before,
            "another page leaves full screen"
        );
        Press(Keys.F11);
        Press(Keys.Control | Keys.M);
        check(
            window.IsMiniPlayer && !window.IsFullScreen,
            "the mini player takes the place of full screen"
        );
        Press(Keys.F11);
        check(window.IsFullScreen && !window.IsMiniPlayer, "and the other way round");
        Press(Keys.F11);
        check(window.Bounds == before, "the window keeps its place through both");
    }
}
