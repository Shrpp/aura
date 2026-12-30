namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestPalette(Action<bool, string> check, string dir)
    {
        check(
            RankMatch("Canción de verano", "", "cancion") == 0
                && RankMatch("La canción", "", "cancion") == 1
                && RankMatch("Encanto", "", "can") == 2
                && RankMatch("Night Drive", "Luna Park", "luna night") == 3
                && RankMatch("Night Drive", "Luna Park", "sun") == null,
            "the palette ranks names by how they match"
        );
        var server = new FakeSpotifyServer();
        using var window = new MainWindow(true, false, new SpotifyClient(server));
        window.FillWithDemoMusic();
        window._isPlaying = false;
        window._motion.IsEnabled = false;
        var message = new Message();
        void Press(Keys key) => window.ProcessCmdKey(ref message, key);
        string GetSelected() => window._paletteRows[window._paletteIndex].Name;
        void WaitForSongs()
        {
            for (int i = 0; i < 200 && window._paletteSongs.Count == 0; i++)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
        Press(Keys.Control | Keys.K);
        WaitForSongs();
        check(
            window._overlay == Overlay.Palette
                && window._page == Page.Home
                && window._paletteRows.Count == MaxPaletteRows
                && window._paletteSongs.Count > 0,
            "Ctrl K opens the palette over the page, with actions ready"
        );
        SaveReportSnapshot(window, dir, "palette-empty", new(1170, 758));
        check(GetSelected() == "Search Spotify", "Enter on an empty palette opens the search page");
        int requests = server.RequestCount;
        window._inputBox.Text = "a";
        SaveReportSnapshot(window, dir, "palette-results", new(1170, 758));
        SaveReportSnapshot(window, dir, "palette-results-compact", new(880, 610));
        check(
            window._overlayBounds.Bottom <= window._playerTop
                && window._paletteRows.Count == MaxPaletteRows
                && window._paletteRows[^1].Icon == Icons.Search
                && server.RequestCount == requests,
            "the results fit in the smallest window and ask Spotify nothing"
        );
        Press(Keys.Up);
        check(window._paletteIndex == MaxPaletteRows - 1, "the arrows go around the palette");
        window._inputBox.Text = "interface size";
        check(GetSelected() == "Interface size", "the palette finds a setting by its name");
        window.RunPaletteRow(window._paletteIndex);
        check(
            window._overlay == Overlay.None
                && window._page == Page.Settings
                && window._settingsSection == SettingsSection.Appearance
                && window._paletteSongs.Count == 0,
            "a setting opens its section and the palette forgets the songs"
        );
        var playlist = window._library.Playlists.Items[0];
        Press(Keys.Control | Keys.K);
        window._inputBox.Text = playlist.Name;
        window.RunPaletteRow(window._paletteIndex);
        check(
            window._page == Page.Playlist && window._currentItem == playlist,
            "a playlist opens from the palette"
        );
        Press(Keys.Control | Keys.K);
        window._inputBox.Text = "nothing like this";
        check(window._paletteRows.Count == 1, "without matches the search of Spotify is first");
        Press(Keys.Control | Keys.K);
        check(
            window._page == Page.Search && window._searchText == "nothing like this",
            "Ctrl K again takes the text to the search page"
        );
        Press(Keys.Control | Keys.K);
        window._inputBox.Text = "x";
        Press(Keys.Escape);
        check(
            window._overlay == Overlay.None
                && window._page == Page.Search
                && window._inputBox.Text == "nothing like this"
                && window._inputBox.PlaceholderText == "Song, artist or playlist",
            "Esc closes the palette and the page keeps its own text"
        );

        // A long list of liked songs, to know that each key stays quick.
        window._paletteSongs = Enumerable
            .Range(0, 10000)
            .Select(i => new Song("spotify:track:" + i, "Invented song " + i, "Artist " + i, 1000))
            .ToList();
        window._paletteLikedCount = 9000;
        window.ToggleOverlay(Overlay.Palette);
        window._inputBox.Text = "song 8999";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        window.FindInPalette();
        watch.Stop();
        Console.WriteLine($"palette, 10000 songs: {watch.Elapsed.TotalMilliseconds:0.0} ms");
        check(
            window._paletteRows[0].Name == "Invented song 8999" && watch.ElapsedMilliseconds < 250,
            "the palette finds one song among ten thousand"
        );
        window.CloseOverlay();

        window.ChangeSetting(() => window._settings.Theme = Theme.Light);
        SetLanguage("de");
        Press(Keys.Control | Keys.K);
        window._inputBox.Text = "s";
        SaveReportSnapshot(window, dir, "palette-light-de", new(880, 610));
        SetLanguage("en");
        window.ChangeSetting(() => window._settings.Theme = Theme.Dark);
    }

    private static void TestSearchBoxAndKeys(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window._motion.IsEnabled = false;
        SaveReportSnapshot(window, dir, "search-box", new(1170, 758));
        SaveReportSnapshot(window, dir, "search-box-compact", new(880, 610));
        var box = window._widgets.HitAreas[window._widgets.FindHitArea(new(330, 30))];
        window.ExecuteAndReport(box.Action);
        check(
            window._page == Page.Search && window._overlay == Overlay.None,
            "a click on the search box lets the user type at once"
        );
        SaveReportSnapshot(window, dir, "search-box-open", new(1170, 758));
        window._currentItem = window._library.Playlists.Items[0];
        window._page = Page.Playlist;
        window._tracks.AddRange(Enumerable.Repeat(window._demoSongs, 6).SelectMany(songs => songs));
        window._scroll = 8;
        window.SnapScroll();
        SaveReportSnapshot(window, dir, "search-box-list-compact", new(880, 610));
        window._scroll = 0;
        window._page = Page.Settings;
        window.OpenSettings(SettingsSection.Keyboard);
        window._settings.UsesGlobalShortcuts = true;
        SaveReportSnapshot(window, dir, "keyboard", new(1170, 1100));
        SetLanguage("fr");
        SaveReportSnapshot(window, dir, "keyboard-fr-compact", new(880, 610));
        window.ChangeSetting(() => window._settings.Theme = Theme.Light);
        SetLanguage("es");
        SaveReportSnapshot(window, dir, "keyboard-light-es", new(1170, 758));
        SetLanguage("en");
        window.ChangeSetting(() => window._settings.Theme = Theme.Dark);
    }

    private static void TestFullScreen(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window._isPlaying = true;
        window._motion.IsEnabled = false;
        window._songLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 40)
                    .Select(i => $"[00:{i:00}.00]An invented verse, line {i + 1}")
            )
        );
        window._songLyrics.TrackId = window._currentTrack.Id;
        window._positionMs = 9100;
        window._positionUpdatedAt = NowMs;
        // Windows centres the window when it creates it.
        _ = window.Handle;
        var before = window.Bounds;
        var message = new Message();
        void Press(Keys key) => window.ProcessCmdKey(ref message, key);
        Press(Keys.F11);
        check(
            window._isFullScreen
                && window._page == Page.NowPlaying
                && window._restoredBounds == before
                && window.Bounds.Width >= Screen.FromControl(window).Bounds.Width,
            "F11 shows the lyrics on the whole screen"
        );
        SaveReportSnapshot(window, dir, "full-screen-controls", new(1920, 1080));
        int withControls = window._widgets.HitAreas.Count;
        window._controlsUntil = NowMs - 1;
        window.CheckFullScreen(NowMs);
        SaveReportSnapshot(window, dir, "full-screen", new(1920, 1080));
        SaveReportSnapshot(window, dir, "full-screen-small", new(1280, 720));
        check(
            !window._showsControls
                && window._widgets.HitAreas.Count < withControls
                && window._volumeArea == default,
            "the controls leave when the pointer rests"
        );
        Press(Keys.Control | Keys.Q);
        window.CheckFullScreen(NowMs);
        check(window._showsControls, "a panel brings the controls back");
        Press(Keys.Escape);
        check(window._isFullScreen, "Esc closes the panel first");
        Press(Keys.Escape);
        check(
            !window._isFullScreen && window._page == Page.Home && window.Bounds == before,
            "Esc leaves full screen and returns to the earlier page and place"
        );
        window.Navigate(Page.NowPlaying);
        SaveReportSnapshot(window, dir, "full-screen-button", new(1170, 758));
        SaveReportSnapshot(window, dir, "full-screen-button-compact", new(880, 610));
        before = window.Bounds;
        Press(Keys.F11);
        window.Navigate(Page.Settings);
        check(
            !window._isFullScreen && window._page == Page.Settings && window.Bounds == before,
            "another page leaves full screen"
        );
        Press(Keys.F11);
        Press(Keys.Control | Keys.M);
        check(
            window._isMiniPlayer && !window._isFullScreen,
            "the mini player takes the place of full screen"
        );
        Press(Keys.F11);
        check(window._isFullScreen && !window._isMiniPlayer, "and the other way round");
        Press(Keys.F11);
        check(window.Bounds == before, "the window keeps its place through both");
    }
}
