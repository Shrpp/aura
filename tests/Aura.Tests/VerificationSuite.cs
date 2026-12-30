namespace Aura;

internal sealed partial class MainWindow
{
    internal void RunAll(string dir)
    {
        var report = new List<string>();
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
                _widgets.HitAreas.Count > 2 && _widgets.HitAreas.All(t => t.Bounds.Width > 0),
                filename
            );
        }
        void ClickAt(float x, float y)
        {
            _widgets.Pointer = new(x, y);
            int k = _widgets.FindHitArea(_widgets.Pointer);
            if (k < 0)
                throw new Exception("Missing control");
            _widgets.HitAreas[k].Action();
            _widgets.Pointer = new(-1, -1);
        }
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
        DemoCovers.AddTo(_covers);
        Snapshot("home");
        OpenWelcome();
        Snapshot("welcome");
        Snapshot("welcome-compact", 880, 610);
        StartGuide();
        Check(IsGuideAt(GuideStep.Account), "the guide explains the permissions before asking");
        Snapshot("guide-1-account");
        Snapshot("guide-1-account-compact", 880, 610);
        CloseOverlay();
        float sent = -1;
        using (var image = new Bitmap(1170, 758))
        {
            using var draw = Graphics.FromImage(image);
            _canvas.Graphics = draw;
            _widgets.Clear();
            _widgets.DrawSlider(100, 60, 200, .4f, f => sent = f);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 130, 60, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, 250, 60, 0));
            Check(
                Math.Abs(_widgets.DragValue - .75f) < .001 && sent == -1,
                "dragging previews without sending commands"
            );
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 260, 60, 0));
            Check(
                Math.Abs(sent - .8f) < .001 && !_widgets.IsDragging,
                "releasing the slider commits the value"
            );
            Check(
                BlendRgb(0, 0xffffff, 1) == 0xffffff
                    && EaseOut(0) == 0
                    && EaseOut(1) == 1
                    && !_motion.IsRunning,
                "no animation timer while idle"
            );
        }
        _widgets.Pointer = new(-1, -1);
        Navigate(Page.LocalAudio);
        _receiverRunning = _receiverConfigured = false;
        _receiverInstalled = false;
        Snapshot("soloist-missing", 880, 610);
        _isInstallingReceiver = true;
        _soloistProgress = .45f;
        Snapshot("soloist-downloading", 880, 610);
        _isInstallingReceiver = false;
        _receiverInstalled = true;
        Snapshot("soloist");
        Snapshot("soloist-compact", 880, 610);
        // Cover the connection transitions even on computers without Soloist.
        var originalUi = _canvas.Scale;
        _receiverRunning = _receiverConfigured = _prefersLocalOutput = true;
        foreach (var factor in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            _canvas.Scale = factor;
            ClientSize = new Size(_canvas.ToPixels(916), _canvas.ToPixels(654));
            using var canvas = new Bitmap(ClientSize.Width, ClientSize.Height);
            using var dc = Graphics.FromImage(canvas);
            foreach (bool animate in new[] { false, true })
            {
                _motion.IsEnabled = animate;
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
                    _scanStartedAt = NowMs - elapsed;
                    _isScanningDevices = elapsed < 250;
                    _receiverDeviceId = "";
                    using var paint = new PaintEventArgs(dc, ClientRectangle);
                    OnPaint(paint);
                    if (_paintRecoveries != 0)
                        throw new Exception("GDI+ error during detection");
                }
                _receiverDeviceId = "test";
                DrawWindow(dc);
                _isEditingReceiverKey = true;
                DrawWindow(dc);
                _isEditingReceiverKey = false;
                _receiverRunning = false;
                _receiverFailed = true;
                DrawWindow(dc);
                _receiverFailed = false;
                _receiverRunning = true;
            }
            Check(
                _paintRecoveries == 0 && _canvas.Graphics != null,
                "Soloist page at " + (factor * 100) + " % with and without animation"
            );
        }
        _motion.IsEnabled = false;
        _receiverDeviceId = "";
        _prefersLocalOutput = false;
        _canvas.Scale = originalUi;
        _scanStartedAt = 0;
        _isScanningDevices = false;
        Snapshot("soloist-waiting", 880, 610);
        _receiverDeviceId = "test";
        _prefersLocalOutput = true;
        Snapshot("soloist-linked", 880, 610);
        _receiverDeviceId = "";
        _prefersLocalOutput = false;
        ReadReceiverState();
        _receiverKeyBox.Text = "valor-ficticio";
        Navigate(Page.Home);
        Check(_receiverKeyBox.Text == "", "the private field is cleared on leaving");
        Snapshot("home-again");
        ClickAt(316, 30);
        Check(_page == Page.Search, "navigate to search");
        Snapshot("search-empty");
        Navigate(Page.Home);
        Snapshot("home-compact", 880, 610);
        Navigate(Page.Settings);
        Snapshot("settings");
        Navigate(Page.Queue);
        for (int i = 0; i < 100; i++)
            _upcoming.Add(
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
        Check(_scroll > 80 && _scroll == _scrollLimit, "long scroll");
        _currentTrack = _upcoming[0];
        _positionMs = 68500;
        Navigate(Page.NowPlaying);
        _songLyrics.State = LyricsState.Loading;
        Snapshot("lyrics-loading");
        _songLyrics.State = LyricsState.Empty;
        _songLyrics.Current = Lyrics.Parse(
            string.Join(
                "\n",
                Enumerable
                    .Range(0, 24)
                    .Select(i => $"[{i / 6:00}:{i % 6 * 10:00}.00] Test line {i + 1}")
            )
        );
        Snapshot("lyrics");
        Snapshot("lyrics-compact", 880, 610);
        _library.Playlists.Items.AddRange(
            new[]
            {
                new MediaItem("one", "Quiet mornings", DemoCovers.GetUrl(0), "Moon", 84),
                new MediaItem("two", "Night ideas", DemoCovers.GetUrl(1), "Moon", 132),
                new MediaItem("three", "On the road", DemoCovers.GetUrl(5), "Moon", 57),
            }
        );
        _upcoming.RemoveAt(0);
        _likedSongs.Remember(_currentTrack, true);
        Navigate(Page.Home);
        Snapshot("library");
        Snapshot("library-compact", 880, 610);
        _playbackSource = new("Quiet mornings", "spotify:playlist:one", _upcoming.ToList());
        ClickAt(694, _playerTop + 38);
        Check(_overlay == Overlay.Queue, "queue button in the player bar");
        Snapshot("queue-panel");
        Snapshot("queue-panel-compact", 880, 610);
        ScrollRows(500);
        Check(
            _overlayScroll == _overlayScrollLimit && _overlayScrollLimit > 80 && _scroll == 0,
            "the panel scrolls independently"
        );
        ClickAt(_overlayBounds.X + 105, _overlayBounds.Y + 30);
        Snapshot("source-panel");
        Check(_showingSourceList && _overlayScroll == 0, "source list tab");
        _motion.IsEnabled = true;
        _overlayOpenedAt = NowMs - 35;
        Snapshot("panel-transition");
        _motion.IsEnabled = false;
        Message key = default;
        ProcessCmdKey(ref key, Keys.Escape);
        Check(_overlay == Overlay.None && _page == Page.Home, "Esc closes only the panel");
        Snapshot("panel-closed");
        ClickAt(876, _playerTop + 38);
        Snapshot("dj-panel");
        Check(_overlay == Overlay.Dj, "DJ entry point");
        ClickAt(_overlayBounds.Right - 50, _overlayBounds.Y + 222);
        bool isDiscovering = Taste.Level == DjLevel.Discover;
        ClickAt(_overlayBounds.X + 40, _overlayBounds.Y + 240);
        Check(
            isDiscovering && Taste.Level == DjLevel.Familiar && _overlay == Overlay.Dj,
            "the DJ level changes on the line and on its names"
        );
        SetDjLevel(DjLevel.Balanced);
        OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 30, 310, 0));
        Check(_overlay == Overlay.None && _page == Page.Home, "clicking outside does not navigate");
        Snapshot("home-restored");
        Check(HandleFocusKeys(Keys.Tab) && _widgets.FocusedArea >= 0, "keyboard focus");
        _isMiniPlayer = true;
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
        TestLimits(Check, dir);
        TestConveniences(Check);
        TestListEditing(Check);
        TestSelectionAndUpdates(Check, dir);
        TestTransitions(Check, dir);
        TestFadeAndCredits(Check, dir);
        _isMiniPlayer = false;
        _widgets.Pointer = new(-1, -1);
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
        DemoCovers.AddTo(_covers);
        _artistPortraitUrl = "demo";
        _covers[_artistPortraitUrl] = DemoCovers.Create(2, 640);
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
            _tracks.Add(track);
            if (i % 3 == 1)
                _likedSongs.Remember(track, true);
            _releases.Add(
                new(
                    "album" + i,
                    names[(i + 2) % names.Length],
                    DemoCovers.GetUrl(i + 3),
                    (2026 - i) + "   ·   Album"
                )
            );
        }
        _currentTrack = _tracks[1];
        Snapshot("artist");
        Snapshot("artist-compact", 880, 610);
        ChangeSetting(() => _settings.Theme = Theme.Light);
        Snapshot("artist-light");
        ChangeSetting(() => _settings.Theme = Theme.Dark);
        _artistPortraitUrl = "demo2";
        _covers[_artistPortraitUrl] = DemoCovers.Create(0, 640);
        Snapshot("artist-warm");
        _scroll = 7;
        Snapshot("albums");
        Snapshot("albums-compact", 880, 610);
        Navigate(Page.Search);
        Snapshot("search-empty-compact", 880, 610);
        _inputBox.Text = "Moon";
        _submittedQuery = _searchText;
        _searchFilter = SearchFilter.All;
        _tracks.AddRange(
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
        _foundArtists.AddRange([
            new("a0", "April Moon", "demo", "Artist"),
            new("a1", "Moon Azul", "demo2", "Artist"),
            new("a2", "Moon", "demo", "Artist"),
        ]);
        _foundPlaylists.AddRange([
            new("a3", "Under the moon", "demo2", "By Sol"),
            new("a4", "Summer night", "demo", "By Mia"),
        ]);
        _foundArtists.AddRange(
            names.Take(6).Select((name, i) => new MediaItem("x" + i, name, "demo", "Artist"))
        );
        _foundPlaylists.AddRange(
            names.Take(7).Select((name, i) => new MediaItem("y" + i, name, "demo2", "By Sol"))
        );
        Snapshot("search");
        Snapshot("search-compact", 880, 610);
        SetSearchFilter(SearchFilter.Playlists);
        Snapshot("search-playlists");
        SetSearchFilter(SearchFilter.Artists);
        Snapshot("search-artists");
        SetSearchFilter(SearchFilter.Songs);
        Snapshot("search-tracks");
        report.Add("Offline checks with simulated replies. No music was played.");
        File.WriteAllLines(Path.Combine(dir, "report.txt"), report);
        int failures = report.Count(line => line.StartsWith("FAIL"));
        if (failures > 0)
            throw new Exception(failures + " checks failed. See report.txt");
    }
}
