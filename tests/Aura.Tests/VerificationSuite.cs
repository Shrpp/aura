namespace Aura;

internal sealed partial class MainWindow
{
    internal void RunAll(string dir, bool isSlowPart)
    {
        var report = new List<string>();
        void Save(string file)
        {
            File.WriteAllLines(file, report);
            int failures = report.Count(line => line.StartsWith("FAIL"));
            if (failures > 0)
                throw new Exception(failures + " checks failed. See " + Path.GetFileName(file));
        }
        void Check(bool ok, string name)
        {
            // One run reports every failure.
            bool isCorrect = ok && NativeEngine.GetLastError() == 0;
            report.Add((isCorrect ? "OK   " : "FAIL ") + name);
            if (!isCorrect)
                Console.WriteLine("FAIL " + name);
        }
        void Snapshot(string filename, int width = 1170, int height = 758)
        {
            ClientSize = new Size(width, height);
            using var image = new Bitmap(width, height);
            using (var draw = Graphics.FromImage(image))
                DrawWindow(draw);
            image.Save(Path.Combine(dir, filename + ".png"), ImageFormat.Png);
            Check(
                Widgets.HitAreas.Count > 2 && Widgets.HitAreas.All(t => t.Bounds.Width > 0),
                filename
            );
        }
        void ClickAt(float x, float y)
        {
            Widgets.Pointer = new(x, y);
            int k = Widgets.FindHitArea(Widgets.Pointer);
            if (k < 0)
                throw new Exception("Missing control");
            Widgets.HitAreas[k].Action();
            Widgets.Pointer = new(-1, -1);
        }
        if (isSlowPart)
        {
            TestSelectionAndUpdates(Check, dir);
            TestSmartSearch(Check, dir);
            TestGlobalPalette(Check, dir);
            TestDuplicates(Check, dir);
            TestChangedPlaylists(Check, dir);
            TestSmartPause(Check, dir);
            TestDynamicHome(Check, dir);
            TestFairShuffle(Check);
            Save(SlowTests.GetReportFile(dir));
            return;
        }
        var slowTests = SlowTests.Start(dir);
        Check(NativeEngine.GetProgress(1, 10, 9, true) == 9, "progress stops at the duration");
        Check(
            NativeEngine.ParseTimestamp("02:45.56") == 165560
                && NativeEngine.ParseTimestamp("2:61") == -1,
            "LRC"
        );
        var lyric = Lyrics.Parse("[offset:100]\n[00:01.20][01:20.2]One\n[00:02.300]Two");
        Check(
            lyric.FindLineAt(1099) == -1
                && lyric.FindLineAt(1100) == 0
                && lyric.FindLineAt(2200) == 1
                && lyric.FindLineAt(80100) == 2,
            "synchronised lyric lines"
        );
        Check(Lyrics.Parse("Test\nText").Lines.Length == 2, "plain text lyrics");
        Check(
            SpotifyClient.ReadCallback("GET /callback?code=a&state=test HTTP/1.1", "mismatch")
                == null
                && SpotifyClient.ReadCallback("GET /callback?code=a&state=test HTTP/1.1", "test")
                    == "a",
            "OAuth callback validation"
        );
        var sample = JsonNode.Parse(
            """{"items":[null,{"track":null},{"item":{"uri":"spotify:track:123","name":"Demo","artists":[{"name":"Artist"}],"duration_ms":15000}},{"track":{"uri":"spotify:track:abc","name":"Second"}}]}"""
        );
        Check(SpotifyClient.ParseTracks(sample).Count() == 2, "paged Spotify replies");
        FakeSpotifyServer fixture = new FakeSpotifyServer();
        SpotifyClient mock = new SpotifyClient(fixture);
        var firstPage = mock.GetPlaylistPageAsync(0).GetAwaiter().GetResult();
        var secondPage = mock.GetPlaylistPageAsync(firstPage.Count).GetAwaiter().GetResult();
        Check(
            firstPage.More && !secondPage.More && secondPage.Items[0].Name == "Another list",
            "two simulated playlist pages"
        );
        Check(
            SpotifyClient
                .ParseTracks(
                    mock.SendAsync("playlists/abc/items?limit=50&offset=0").GetAwaiter().GetResult()
                )
                .First()
                .Id == "spotify:track:123",
            "simulated playlist read"
        );
        mock.SendAsync(
                "me/player/play",
                "PUT",
                new
                {
                    context_uri = "spotify:playlist:abc",
                    offset = new { uri = "spotify:track:123" },
                }
            )
            .GetAwaiter()
            .GetResult();
        Check(fixture.Played, "simulated playback request");
        var outputs = mock.SendAsync("me/player/devices")
            .GetAwaiter()
            .GetResult()["devices"]
            .AsArray()
            .Select(x => new MediaItem(GetText(x, "id"), GetText(x, "name")))
            .ToList();
        Check(
            SoloistReceiver.FindDeviceId(outputs) == "testpc"
                && SoloistReceiver.FindDeviceId(outputs.Append(new MediaItem("dup", "Aura PC")))
                    == ""
                && SoloistReceiver.FindDeviceId([]) == "",
            "receiver detection with duplicate and missing names"
        );
        var directed = SoloistReceiver.AppendDeviceId(
            "/play",
            SoloistReceiver.FindDeviceId(outputs)
        );
        mock.SendAsync(
                "me/player" + directed,
                "PUT",
                new
                {
                    context_uri = "spotify:playlist:abc",
                    offset = new { uri = "spotify:track:123" },
                }
            )
            .GetAwaiter()
            .GetResult();
        Check(
            fixture.Played
                && directed == "/play?device_id=testpc"
                && SoloistReceiver.AppendDeviceId("/volume?volume_percent=22", "a b")
                    == "/volume?volume_percent=22&device_id=a%20b",
            "playback directed to the simulated PC"
        );
        Check(
            !SoloistReceiver.IsValidKey("")
                && !SoloistReceiver.IsValidKey("a\nb")
                && !SoloistReceiver.IsValidKey("a b")
                && !SoloistReceiver.IsValidKey(new string('x', 4097)),
            "local key validation"
        );
        using (
            SoloistReceiver isolated = new SoloistReceiver(
                Path.GetFullPath(Path.Combine(dir, "simulated"))
            )
        )
        {
            var start = isolated.CreateStartInfo(false);
            var save = isolated.CreateStartInfo(true);
            Check(
                save.RedirectStandardInput
                    && save.ArgumentList.First() == "setup-api-key"
                    && !start.ArgumentList.Contains("--api-key")
                    && start.ArgumentList.SkipWhile(a => a != "--ws").ElementAtOrDefault(1)
                        == "127.0.0.1:0"
                    && start.CreateNoWindow,
                "key setup through standard input, control port limited to this PC"
            );
            if (isolated.Installed)
            {
                Task.Run(() => isolated.ConfigureAsync("AURA-OFFLINE-TEST"))
                    .GetAwaiter()
                    .GetResult();
                Check(
                    isolated.Configured && isolated.Preferred && !isolated.Running,
                    "the real Soloist stored the test key in an isolated folder"
                );
                isolated.SetPreferred(false);
                Check(!isolated.Preferred, "startup preference");
            }
        }
        Artwork.WriteIcon(Path.Combine(dir, "Aura.ico"));
        DemoCovers.AddTo(CoverStore.Pictures);
        Snapshot("home");
        GuideScreen.OpenWelcome();
        Snapshot("welcome");
        Snapshot("welcome-compact", 880, 610);
        GuideScreen.StartGuide();
        Check(
            GuideScreen.IsGuideAt(GuideScreen.GuideStep.Account),
            "the guide explains the permissions before asking"
        );
        GuideScreen.FillClientId("not a Client ID");
        bool ignoresOthers = InputBox.Text == "";
        GuideScreen.FillClientId("0123456789abcdef0123456789abcdef");
        Check(
            ignoresOthers && InputBox.Text.Length == 32,
            "the guide fills in the Client ID that was copied, and nothing else"
        );
        Snapshot("guide-1-account-filled");
        InputBox.Text = "";
        Notices.Hide();
        Snapshot("guide-1-account");
        Snapshot("guide-1-account-compact", 880, 610);
        CloseOverlay();
        float sent = -1;
        using (var image = new Bitmap(1170, 758))
        {
            using var draw = Graphics.FromImage(image);
            Canvas.Graphics = draw;
            Widgets.Clear();
            Widgets.DrawSlider(100, 60, 200, .4f, f => sent = f);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 130, 60, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, 250, 60, 0));
            Check(
                Math.Abs(Widgets.DragValue - .75f) < .001 && sent == -1,
                "dragging previews without sending commands"
            );
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 260, 60, 0));
            Check(
                Math.Abs(sent - .8f) < .001 && !Widgets.IsDragging,
                "releasing the slider commits the value"
            );
            Check(
                BlendRgb(0, 0xffffff, 1) == 0xffffff
                    && EaseOut(0) == 0
                    && EaseOut(1) == 1
                    && !Motion.IsRunning,
                "no animation timer while idle"
            );
        }
        Widgets.Pointer = new(-1, -1);
        Navigate(Page.LocalAudio);
        Output.ReceiverRunning = SoloistScreen.ReceiverConfigured = false;
        SoloistScreen.ReceiverInstalled = false;
        Snapshot("soloist-missing", 880, 610);
        SoloistScreen.IsInstallingReceiver = true;
        SoloistScreen.SoloistProgress = .45f;
        Snapshot("soloist-downloading", 880, 610);
        SoloistScreen.IsInstallingReceiver = false;
        SoloistScreen.ReceiverInstalled = true;
        Snapshot("soloist");
        Snapshot("soloist-compact", 880, 610);
        // Cover the connection transitions even on computers without Soloist.
        var originalUi = Canvas.Scale;
        Output.ReceiverRunning =
            SoloistScreen.ReceiverConfigured =
            Output.PrefersLocalOutput =
                true;
        foreach (var factor in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            Canvas.Scale = factor;
            ClientSize = new Size(Canvas.ToPixels(916), Canvas.ToPixels(654));
            using var canvas = new Bitmap(ClientSize.Width, ClientSize.Height);
            using var dc = Graphics.FromImage(canvas);
            foreach (bool animate in new[] { false, true })
            {
                Motion.IsEnabled = animate;
                foreach (
                    int elapsed in new[]
                    {
                        0,
                        16,
                        99,
                        100,
                        158,
                        250,
                        311,
                        410,
                        559,
                        578,
                        579,
                        580,
                        600,
                    }
                )
                {
                    Output.IsScanning = elapsed < 250;
                    Output.ReceiverDeviceId = "";
                    using var paint = new PaintEventArgs(dc, ClientRectangle);
                    OnPaint(paint);
                    if (_paintRecoveries != 0)
                        throw new Exception("GDI+ error during detection");
                }
                Output.ReceiverDeviceId = "test";
                DrawWindow(dc);
                SoloistScreen.IsEditingReceiverKey = true;
                DrawWindow(dc);
                SoloistScreen.IsEditingReceiverKey = false;
                Output.ReceiverRunning = false;
                SoloistScreen.ReceiverFailed = true;
                DrawWindow(dc);
                SoloistScreen.ReceiverFailed = false;
                Output.ReceiverRunning = true;
            }
            Check(
                _paintRecoveries == 0 && Canvas.Graphics != null,
                "Soloist page at " + (factor * 100) + " % with and without animation"
            );
        }
        Motion.IsEnabled = false;
        Output.ReceiverDeviceId = "";
        Output.PrefersLocalOutput = false;
        Canvas.Scale = originalUi;
        Output.IsScanning = false;
        Snapshot("soloist-waiting", 880, 610);
        Output.ReceiverDeviceId = "test";
        Output.PrefersLocalOutput = true;
        Snapshot("soloist-linked", 880, 610);
        Output.ReceiverDeviceId = "";
        Output.PrefersLocalOutput = false;
        SoloistScreen.ReadReceiverState();
        SoloistScreen.ReceiverKeyBox.Text = "valor-ficticio";
        Navigate(Page.Home);
        Check(SoloistScreen.ReceiverKeyBox.Text == "", "the private field is cleared on leaving");
        Snapshot("home-again");
        ClickAt(316, 30);
        Check(Page == Page.Search, "navigate to search");
        Snapshot("search-empty");
        Navigate(Page.Home);
        Snapshot("home-compact", 880, 610);
        Navigate(Page.Settings);
        Snapshot("settings");
        Navigate(Page.Queue);
        for (int i = 0; i < 100; i++)
            Player.Upcoming.Add(
                new(
                    "spotify:track:test" + i,
                    "Test track " + (i + 1),
                    "Artist",
                    180000,
                    DemoCovers.GetUrl(i)
                )
            );
        Snapshot("queue-page");
        ScrollRows(9999);
        Check(ScrollTarget > 80 && ScrollTarget == ScrollLimit, "long scroll");
        Player.CurrentTrack = Player.Upcoming[0];
        Player.PositionMs = 68500;
        Navigate(Page.NowPlaying);
        NowPlayingScreen.SongLyrics.State = LyricsState.Loading;
        Snapshot("lyrics-loading");
        NowPlayingScreen.SongLyrics.State = LyricsState.Empty;
        NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 24)
                    .Select(i => $"[{i / 6:00}:{i % 6 * 10:00}.00] Test line {i + 1}")
            )
        );
        Snapshot("lyrics");
        Snapshot("lyrics-compact", 880, 610);
        Library.Playlists.Items.AddRange(
            new[]
            {
                new MediaItem("one", "Quiet mornings", DemoCovers.GetUrl(0), "Moon", 84),
                new MediaItem("two", "Night ideas", DemoCovers.GetUrl(1), "Moon", 132),
                new MediaItem("three", "On the road", DemoCovers.GetUrl(5), "Moon", 57),
            }
        );
        Player.Upcoming.RemoveAt(0);
        LikedSongs.Remember(Player.CurrentTrack, true);
        Navigate(Page.Home);
        Snapshot("library");
        Snapshot("library-compact", 880, 610);
        Player.Source = new("Quiet mornings", "spotify:playlist:one", Player.Upcoming.ToList());
        ClickAt(694, PlayerTop + 38);
        Check(OpenOverlay == Overlay.Queue, "queue button in the player bar");
        Snapshot("queue-panel");
        Snapshot("queue-panel-compact", 880, 610);
        ScrollRows(500);
        Check(
            QueuePanel.Scroll == QueuePanel.ScrollLimit
                && QueuePanel.ScrollLimit > 80
                && ScrollTarget == 0,
            "the panel scrolls independently"
        );
        ClickAt(OverlayBounds.X + 105, OverlayBounds.Y + 30);
        Snapshot("source-panel");
        Check(QueuePanel.ShowingSourceList && QueuePanel.Scroll == 0, "source list tab");
        Motion.IsEnabled = true;
        _overlayOpenedAt = NowMs - 35;
        Snapshot("panel-transition");
        Motion.IsEnabled = false;
        Message key = default;
        ProcessCmdKey(ref key, Keys.Escape);
        Check(OpenOverlay == Overlay.None && Page == Page.Home, "Esc closes only the panel");
        Snapshot("panel-closed");
        ClickAt(876, PlayerTop + 38);
        Snapshot("dj-panel");
        Check(OpenOverlay == Overlay.Dj, "DJ entry point");
        ClickAt(OverlayBounds.Right - 50, OverlayBounds.Y + 222);
        bool isDiscovering = Dj.Taste.Level == DjLevel.Discover;
        ClickAt(OverlayBounds.X + 40, OverlayBounds.Y + 240);
        Check(
            isDiscovering && Dj.Taste.Level == DjLevel.Familiar && OpenOverlay == Overlay.Dj,
            "the DJ level changes on the line and on its names"
        );
        DjPanel.SetLevel(DjLevel.Balanced);
        OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 30, 310, 0));
        Check(
            OpenOverlay == Overlay.None && Page == Page.Home,
            "clicking outside does not navigate"
        );
        Snapshot("home-restored");
        Check(HandleFocusKeys(Keys.Tab) && Widgets.FocusedArea >= 0, "keyboard focus");
        IsMiniPlayer = true;
        MinimumSize = Size.Empty;
        Snapshot("mini-player", 418, 76);
        TestPlayback(Check);
        TestShuffleAndLikes(dir, Check);
        TestLibrary(dir, Check);
        TestScrolling(Check, dir);
        TestSession(dir, Check);
        TestSearch(Check);
        TestLiveSearchAndLyrics(Check, dir);
        TestRecommendations(Check, dir);
        TestDj(Check, dir);
        TestMediaKeys(Check);
        TestRedesign(Check, dir);
        TestSpeedAndLists(Check);
        TestRasters(Check);
        TestRequests(Check);
        TestLikedReader(Check);
        TestLimits(Check, dir);
        TestConveniences(Check);
        TestListEditing(Check);
        TestTransitions(Check, dir);
        TestFadeAndCredits(Check, dir);
        IsMiniPlayer = false;
        Widgets.Pointer = new(-1, -1);
        Navigate(Page.Artist, new("a0", "April Moon"));
        var names = new[]
        {
            "River of glass",
            "Another city",
            "One more day",
            "Half the sky",
            "Soft tide",
            "Pause",
            "Southern wind",
            "On the sand",
            "North",
            "Empty house",
        };
        DemoCovers.AddTo(CoverStore.Pictures);
        ArtistScreen.PortraitUrl = "demo";
        CoverStore.Pictures[ArtistScreen.PortraitUrl] = DemoCovers.Create(2, 640);
        for (int i = 0; i < names.Length; i++)
        {
            var track = new Song(
                "spotify:track:demo" + i,
                names[i],
                "April Moon",
                176000 + 12000 * i,
                Album: names[(i + 2) % names.Length],
                ArtistId: "a0",
                Cover: DemoCovers.GetUrl(i)
            );
            Tracks.Add(track);
            if (i % 3 == 1)
                LikedSongs.Remember(track, true);
            ArtistScreen.Releases.Add(
                new(
                    "album" + i,
                    names[(i + 2) % names.Length],
                    DemoCovers.GetUrl(i + 3),
                    (2026 - i) + "   ·   Album"
                )
            );
        }
        Player.CurrentTrack = Tracks[1];
        Snapshot("artist");
        Snapshot("artist-compact", 880, 610);
        ChangeSetting(() => Settings.Theme = Theme.Light);
        Snapshot("artist-light");
        ChangeSetting(() => Settings.Theme = Theme.Dark);
        ArtistScreen.PortraitUrl = "demo2";
        CoverStore.Pictures[ArtistScreen.PortraitUrl] = DemoCovers.Create(0, 640);
        Snapshot("artist-warm");
        ScrollTarget = 7;
        Snapshot("albums");
        Snapshot("albums-compact", 880, 610);
        Navigate(Page.Search);
        Snapshot("search-empty-compact", 880, 610);
        InputBox.Text = "Moon";
        SearchScreen.SubmittedQuery = SearchScreen.SearchText;
        SearchScreen.Filter = SearchScreen.SearchFilter.All;
        Tracks.AddRange(
            names.Select(
                (name, i) =>
                    new Song(
                        "spotify:track:demo" + i,
                        name,
                        "April Moon",
                        176000 + 12000 * i,
                        Album: names[(i + 2) % names.Length],
                        ArtistId: "a0"
                    )
            )
        );
        SearchScreen.FoundArtists.AddRange([
            new("a0", "April Moon", "demo", "Artist"),
            new("a1", "Moon Azul", "demo2", "Artist"),
            new("a2", "Moon", "demo", "Artist"),
        ]);
        SearchScreen.FoundPlaylists.AddRange([
            new("a3", "Under the moon", "demo2", "By Sol"),
            new("a4", "Summer night", "demo", "By Mia"),
        ]);
        SearchScreen.FoundArtists.AddRange(
            names.Take(6).Select((name, i) => new MediaItem("x" + i, name, "demo", "Artist"))
        );
        SearchScreen.FoundPlaylists.AddRange(
            names.Take(7).Select((name, i) => new MediaItem("y" + i, name, "demo2", "By Sol"))
        );
        Snapshot("search");
        Snapshot("search-compact", 880, 610);
        SearchScreen.SetSearchFilter(SearchScreen.SearchFilter.Playlists);
        Snapshot("search-playlists");
        SearchScreen.SetSearchFilter(SearchScreen.SearchFilter.Artists);
        Snapshot("search-artists");
        SearchScreen.SetSearchFilter(SearchScreen.SearchFilter.Songs);
        Snapshot("search-tracks");
        report.AddRange(SlowTests.Finish(slowTests, dir));
        report.Add("Offline checks with simulated replies. No music was played.");
        Save(Path.Combine(dir, "report.txt"));
    }
}
