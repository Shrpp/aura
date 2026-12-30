using System.Diagnostics;

namespace Aura;

internal sealed partial class MainWindow
{
    private const string TimedLyricsFile = """
        version: '1.0'
        lines:
        - text: 'The tide goes out'
          start_ms: 1000
          end_ms: 3000
          words:
          - text: 'The '
            start_ms: 1000
            end_ms: 1400
          - text: 'tide '
            start_ms: 1400
          - text: 'goes out'
            start_ms: 1600
        - text: "It's \"late\""
          start_ms: 4000
          end_ms: 5000
        """;

    /// <summary>What sessions from before 0.11 were allowed to do.</summary>
    private const string EarlierScopes =
        "playlist-read-private playlist-read-collaborative user-library-read user-library-modify user-read-playback-state user-modify-playback-state user-top-read";

    private void TestRedesign(Action<bool, string> check, string dir)
    {
        TestLyricsLookup(check);
        TestColorsAndTexts(check);
        TestHomeParsing(check);
        TestSettings(check, dir);
        TestTranslations(check);
        TestPages(check);
        SaveSnapshots(dir, check, Theme.Dark);
        SaveSnapshots(dir, check, Theme.Light);
        TestTheme(check);
        TestTaskbar(check);
        TestRenewalNotice(check, dir);
        TestReport(check, dir);
    }

    private static void TestLyricsLookup(Action<bool, string> check)
    {
        var words = LyricsFile.Parse(TimedLyricsFile);
        check(
            words.Lines.SequenceEqual(new[] { "The tide goes out", "It's \"late\"" })
                && words.Times.SequenceEqual(new[] { 1000, 4000 })
                && words.Words[0].Length == 3
                && words.Words[0][1] == new LyricWord("tide ", 1400, 1600)
                && words.Words[0][2] == new LyricWord("goes out", 1600, 3000)
                && words.Words[1].Length == 0,
            "read word timings and accept lines without them"
        );
        check(LyricsFile.Parse("lines: [1, 2\n- oops").Lines.Length == 0, "reject other files");
        check(
            LyricsClient.GetBaseTitle("Tide - Remastered 2011") == "Tide"
                && LyricsClient.GetBaseTitle("Tide (feat. Other)") == "Tide"
                && LyricsClient.GetBaseTitle("(Intro)") == "(Intro)",
            "ignore edition notes in a title"
        );
        var track = new Song("spotify:track:a", "Tidé - Live", "Sail, Sol", 200000);
        var matches = JsonNode.Parse(
            """
            [
              {"trackName":"Tide","artistName":"Sail","duration":240,"syncedLyrics":"[00:01]x"},
              {"trackName":"Tide","artistName":"Other","duration":200,"syncedLyrics":"[00:01]x"},
              {"trackName":"Tide","artistName":"Sail","duration":201,"syncedLyrics":"[00:01]one"},
              {"trackName":"TIDE","artistName":"Sail","duration":202,"syncedLyrics":"[00:01]two","hasWordSync":true}
            ]
            """
        );
        check(
            GetText(LyricsClient.ChooseMatch(track, matches.AsArray()), "syncedLyrics")
                == "[00:01]two",
            "another edition must match in artist and length, and word timings win"
        );
    }

    /// <summary>Asks the real service. It only runs with --live-lyrics.</summary>
    internal static void CheckLiveLyrics()
    {
        Song[] tracks =
        [
            new("a", "Blinding Lights", "The Weeknd", 200000, Album: "After Hours"),
            new("b", "Viva La Vida", "Coldplay", 242000, Album: "Viva La Vida"),
            new("c", "Yesterday - Remastered 2009", "The Beatles", 125000, Album: "Help!"),
            new("d", "Despacito", "Luis Fonsi, Daddy Yankee", 229000, Album: "VIDA"),
        ];
        Task.WaitAll(
            tracks.Select(async track =>
            {
                var found = await LyricsClient.FindAsync(track, true, CancellationToken.None);
                int withWords = found.Lyrics.Words.Count(words => words.Length > 0);
                Console.WriteLine(
                    $"{track.Title}: {found.Lyrics.Lines.Length} lines, "
                        + $"{found.Lyrics.Times.Length} timed, {withWords} with words"
                );
            })
        );
    }

    private static void TestColorsAndTexts(Action<bool, string> check)
    {
        int[] covers = [0x05070a, 0x1c2f6e, 0x7a1f3d, 0x00ff00, 0xffffff, 0x303030, 0x2b0000];
        check(
            covers.All(color => (GetLuminance(GetReadableAccent(color)) + .05) / .05 >= 4.5),
            "the accent of any cover has enough contrast on black"
        );
        IsLight = true;
        double background = GetLuminance(BackgroundColor) + .05;
        check(
            covers.All(color => background / (GetLuminance(GetReadableAccent(color)) + .05) >= 4.5)
                && new[] { InkColor, MutedColor, FaintColor }.All(color =>
                    background / (GetLuminance(color) + .05) >= 4.5
                ),
            "texts and accents have enough contrast on the light background"
        );
        IsLight = false;
        var pieces = Canvas.SplitEmoji("Hello 🌊 sea").ToArray();
        check(
            string.Concat(pieces.Select(piece => piece.Text)) == "Hello 🌊 sea"
                && pieces.Count(piece => piece.IsEmoji) == 1,
            "emoji use their own font without losing text"
        );
        var track = new Song("a", "Canción Ártica", "Björk", 1000, Album: "Homogénic");
        check(
            ListView.MatchesText(track, "cancion")
                && ListView.MatchesText(track, "bjork")
                && ListView.MatchesText(track, "HOMOGENIC")
                && !ListView.MatchesText(track, "sur"),
            "the list filter ignores accents and case"
        );
    }

    private static void TestHomeParsing(Action<bool, string> check)
    {
        var history = JsonNode.Parse(
            """
            {"items":[
              {"context":{"uri":"spotify:playlist:mia"},"track":{"uri":"spotify:track:1","name":"One"}},
              {"context":{"uri":"spotify:playlist:ajena"},"track":{"uri":"spotify:track:2","name":"Two","album":{"id":"alb","name":"Record","images":[{"url":"https://i.scdn.co/image/x"}]}}},
              {"context":null,"track":{"uri":"spotify:track:3","name":"Three","album":{"id":"alb","name":"Record","images":[{"url":"https://i.scdn.co/image/x"}]}}},
              {"context":null,"track":null}
            ]}
            """
        );
        var recent = ParseRecentItems(history, [new("mia", "Mia", "https://i.scdn.co/image/y")]);
        check(
            recent.Select(item => item.Id).SequenceEqual(new[] { "mia", "alb" })
                && ParseRecentItems(null, []).Count == 0,
            "recent items join own playlists and albums without repeating"
        );
        var albums = JsonNode.Parse(
            """
            {"items":[
              {"id":"nuevo","name":"New","release_date":"2026-12-20"},
              {"id":"viejo","name":"Older","release_date":"2026-01-01"},
              {"id":"futuro","name":"Future","release_date":"2027-02-01"},
              {"id":"impreciso","name":"Vague","release_date":"2026"}
            ]}
            """
        );
        check(
            ParseReleases(albums, new DateTime(2026, 12, 30)).Single().Album.Id == "nuevo",
            "only releases of the last weeks are new"
        );
    }

    private static void TestSettings(Action<bool, string> check, string dir)
    {
        string file = Path.Combine(dir, "settings", "settings.json");
        new AppSettings { LyricsOffsetMs = 300, Language = "en" }.Save(file);
        var saved = AppSettings.Load(file);
        File.WriteAllText(file, "{broken");
        check(
            saved.LyricsOffsetMs == 300
                && saved.Language == "en"
                && saved.UsesCoverLight
                && AppSettings.Load(file).UsesAnimations
                && AppSettings.Load(file + "x").InterfacePercent == 100,
            "settings survive a restart, and a damaged file means defaults"
        );
        string secret = Path.Combine(dir, "settings", "service.dat");
        ServiceSecret.Save(secret, "valor-ficticio");
        bool isEncrypted = !Encoding
            .UTF8.GetString(File.ReadAllBytes(secret))
            .Contains("valor-ficticio");
        bool isRead = ServiceSecret.Read(secret) == "valor-ficticio";
        ServiceSecret.Delete(secret);
        check(
            isEncrypted && isRead && ServiceSecret.Read(secret) == "",
            "service secrets are encrypted and can be deleted"
        );
    }

    /// <summary>Every text passed to Translate needs its version in each language.</summary>
    private static void TestTranslations(Action<bool, string> check)
    {
        string source = Path.Combine(FindRepository(), "src");
        var texts = Directory
            .EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file =>
                Regex.Matches(
                    File.ReadAllText(file),
                    "Translate\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*\\)"
                )
            )
            .Select(match => Regex.Unescape(match.Groups[1].Value))
            .Distinct()
            .ToArray();
        foreach (var (name, code) in Languages.Where(language => language.Code != "en"))
        {
            var table = GetTexts(code);
            var missing = texts
                .Concat(SpanishTexts.All.Keys)
                .Where(text => !table.ContainsKey(text))
                .ToArray();
            foreach (string text in missing)
                Console.WriteLine($"MISSING {name}: {text}");
            check(missing.Length == 0, "every interface text is in " + name);
            static string GetGaps(string text) =>
                string.Concat(Regex.Matches(text, "{[0-9]}").Select(gap => gap.Value).Order());
            check(
                table.All(pair => GetGaps(pair.Key) == GetGaps(pair.Value)),
                "the numbers and names keep their place in " + name
            );
        }
    }

    /// <summary>The guide of the first day advances with what is done, and only then.</summary>
    private static void TestGuide(
        Action<bool, string> check,
        MainWindow window,
        Action<string, int, int> save
    )
    {
        var before = (
            window._receiverInstalled,
            window._receiverConfigured,
            window._receiverRunning,
            window._isReceiverLoggedIn
        );
        void Set(bool isInstalled, bool isConfigured, bool isRunning, bool isLinked)
        {
            window._receiverInstalled = isInstalled;
            window._receiverConfigured = isConfigured;
            window._receiverRunning = isRunning;
            window._isReceiverLoggedIn = isLinked;
            window.RefreshGuide();
        }
        void SaveStep(string name)
        {
            save("guide-" + name, 1170, 758);
            window.ChangeSetting(() => window._settings.Language = "es");
            save("guide-" + name + "-compact-es", 880, 610);
            window.ChangeSetting(() => window._settings.Language = "en");
        }

        var seen = new List<GuideStep>();
        window._settings.IsGuidePending = true;
        window.OfferWelcome();
        bool isOffered = window._overlay == Overlay.Welcome && window._isGuideOpen;
        Set(false, false, false, false);
        seen.Add(window._guideStep);
        SaveStep("2-player");
        Set(true, false, false, false);
        seen.Add(window._guideStep);
        SaveStep("3-key");
        Set(true, true, true, false);
        seen.Add(window._guideStep);
        SaveStep("4-phone");
        window.EditReceiverKey();
        seen.Add(window._guideStep);
        window.CancelKeyChange();
        Set(true, true, true, true);
        seen.Add(window._guideStep);
        SaveStep("5-done");
        check(
            isOffered
                && seen.SequenceEqual([
                    GuideStep.Player,
                    GuideStep.Key,
                    GuideStep.Phone,
                    GuideStep.Key,
                    GuideStep.Done,
                ])
                && !window._settings.IsGuidePending,
            "the guide follows what is already done and ends by itself"
        );
        window.CloseOverlay();
        window._settings.IsGuidePending = true;
        window.OpenWelcome();
        Set(false, false, false, false);
        window.LeaveGuide();
        check(
            window._overlay == Overlay.None
                && !window._settings.IsGuidePending
                && window.ToastText != "",
            "leaving the guide halfway says where to finish, and does not insist"
        );
        window.HideToast();
        Set(before.Item1, before.Item2, before.Item3, before.Item4);
    }

    private static void TestTaskbar(Action<bool, string> check)
    {
        static Message Press(int button, int notice = 0x1800) =>
            Message.Create(IntPtr.Zero, 0x111, (notice << 16) | button, IntPtr.Zero);
        check(
            TaskbarButtons.GetCommand(Press(0)) == MediaCommand.Previous
                && TaskbarButtons.GetCommand(Press(1)) == MediaCommand.Toggle
                && TaskbarButtons.GetCommand(Press(2)) == MediaCommand.Next
                && TaskbarButtons.GetCommand(Press(3)) == null
                && TaskbarButtons.GetCommand(Press(1, 0)) == null,
            "each button of the taskbar gives its own command"
        );
        using var window = new MainWindow(true);
        using var menu = window.CreateMenu();
        menu.Items.Add("One");
        menu.CreateControl();
        const int extendedStyle = -20;
        check(
            (GetWindowLong(menu.Handle, extendedStyle) & 0x80) != 0,
            "a menu never gets its own place in the taskbar"
        );
        window.ShowMenuAt(new(10, 10), [new("One", () => { })]);
        check(window._menu == null, "a menu that arrives late does not open over other programs");
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    private static void TestTheme(Action<bool, string> check)
    {
        using var window = new MainWindow(true);
        bool startsDark = !IsLight && window.BackColor.ToArgb() == Color.Black.ToArgb();
        window.ChangeSetting(() => window._settings.Theme = Theme.Light);
        bool isLight =
            IsLight
            && window.BackColor == ToColor(BackgroundColor)
            && window._inputBox.ForeColor == ToColor(InkColor);
        window.ChangeSetting(() => window._settings.Theme = Theme.Dark);
        check(startsDark && isLight && !IsLight, "the theme changes without restarting");
        window.ReadAccountPicture(
            JsonNode.Parse(
                """{"display_name":"Ana","images":[{"url":"https://i.scdn.co/image/a","width":null}]}"""
            )
        );
        bool isRead = window._accountName == "Ana" && window._accountPhoto.EndsWith("/a");
        window.ReadAccountPicture(JsonNode.Parse("""{"display_name":null,"images":[]}"""));
        check(
            isRead && window._accountName == "" && window._accountPhoto == "",
            "the picture of the account is optional"
        );
    }

    private static string FindRepository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AGENTS.md")))
            folder = folder.Parent;
        return folder.FullName;
    }

    private static void TestPages(Action<bool, string> check)
    {
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(new FakeSpotifyServer(), EarlierScopes)
        );
        window.ClientSize = new(1170, 758);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        bool wasUndone = false;
        window.ShowToast(new Toast("Test", ActionLabel: "Undo", Action: () => wasUndone = true));
        window.DrawWindow(graphics);
        window._widgets.HitAreas[^1].Action();
        check(wasUndone && window.ToastText == "", "the toast action runs once and closes it");
        window.ShowToast("Test");
        window._toastUntil = NowMs - 1;
        window.OnClockTick();
        check(window.ToastText == "", "toasts leave on their own");

        window.OpenWelcome();
        window.DrawWindow(graphics);
        check(
            window._overlay == Overlay.Welcome && window._widgets.HitAreas.Count > 4,
            "the permissions window opens with its actions"
        );
        Message message = default;
        window.ProcessCmdKey(ref message, Keys.Escape);
        check(
            window._overlay == Overlay.None
                && window._settings.DeclinedPermissions
                    == "user-read-recently-played user-follow-read user-follow-modify "
                        + "playlist-modify-private playlist-modify-public",
            "Esc postpones the permissions and remembers it"
        );

        window._tracks.Clear();
        window.Navigate(Page.Settings);
        foreach (var section in Enum.GetValues<SettingsSection>())
        {
            window.OpenSettings(section);
            window._equalizerFolder = "demo";
            window._cable = new("demo", true);
            window.DrawWindow(graphics);
            check(window._widgets.HitAreas.Count > 12, "settings section " + section);
        }
        window._settingsSection = SettingsSection.Appearance;
        window.ChangeSetting(() => window._settings.InterfacePercent = 125);
        check(
            Math.Abs(window._canvas.Scale - 1.25f) < .001 && window.MinimumSize.Width == 1100,
            "the interface size changes at once"
        );
        window.ChangeSetting(() => window._settings.InterfacePercent = 100);
        window.ChangeSetting(() => window._settings.Language = "en");
        window.SetPlaybackState(new("spotify:track:a", "A", "Artist", 60000), 0, true);
        bool isEnglish = Translate("Settings") == "Settings" && window.Text == "Aura · Now playing";
        window.ChangeSetting(() => window._settings.Language = "es");
        check(
            isEnglish && Translate("Settings") == "Ajustes" && window.Text == "Aura · Sonando",
            "the language changes without restarting"
        );
        window.ChangeSetting(() => window._settings.Language = "en");
        window.ShiftLyrics(2000);
        bool isLate = window.GetLyricsOffsetText() == "2.0 s later";
        window.ShiftLyrics(-2300);
        bool isEarly = window.GetLyricsOffsetText() == "0.3 s earlier";
        window.ShiftLyrics(300);
        check(
            isLate && isEarly && window.GetLyricsOffsetText() == "On time",
            "the timing of the lyrics is told in words"
        );
        window._currentTrack = new("spotify:track:a", "A", "Artist", 60000);
        window._positionMs = 5000;
        window._isPlaying = false;
        window._motion.IsEnabled = true;
        bool isLit = window.LyricLinePositionMs == 5000 + LyricLeadMs;
        window._motion.IsEnabled = false;
        check(
            isLit && window.LyricPositionMs == 5000 && window.LyricLinePositionMs == 5000,
            "a line lights up just before it is sung and its words stay exact"
        );
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    /// <summary>Pages filled with invented music, to review how they look in use.</summary>
    private static void SaveSnapshots(string dir, Action<bool, string> check, Theme theme)
    {
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(new FakeSpotifyServer(), EarlierScopes)
        );
        DemoCovers.AddTo(window._covers);
        string prefix = theme == Theme.Light ? "light-" : "";
        window.ChangeSetting(() => window._settings.Theme = theme);
        window._accountName = "Ana";
        void SaveMenu(string name, List<MenuEntry> entries, MenuHeader header = null)
        {
            using var menu = window.CreateMenu();
            window.FillMenu(menu, entries, header);
            menu.CreateControl();
            menu.Items[^1].Select();
            using var image = new Bitmap(menu.Width, menu.Height);
            menu.DrawToBitmap(image, new(Point.Empty, menu.Size));
            image.Save(Path.Combine(dir, prefix + name + ".png"), ImageFormat.Png);
            var last = menu.Items[^1].Bounds;
            check(
                last.Left == 0 && last.Right == menu.Width && last.Bottom + 6 == menu.Height,
                name
            );
        }
        void Save(string name, int width = 1170, int height = 758)
        {
            window.ClientSize = new(width, height);
            using var image = new Bitmap(width, height);
            using (var graphics = Graphics.FromImage(image))
                window.DrawWindow(graphics);
            image.Save(Path.Combine(dir, prefix + name + ".png"), ImageFormat.Png);
        }
        window.FillWithDemoMusic();
        window._page = Page.Home;
        Save("demo-home");
        using (var home = new Bitmap(Path.Combine(dir, prefix + "demo-home.png")))
            check(
                Enumerable.Range(0, home.Height).All(y => home.GetPixel(3, y).A == 255)
                    && Enumerable.Range(0, home.Width).All(x => home.GetPixel(x, 200).A == 255),
                prefix + "the light of the cover leaves no transparent line"
            );
        Save("demo-home-wide", 1600, 900);
        foreach (var (_, code) in Languages.Where(_ => theme == Theme.Dark))
        {
            window.ChangeSetting(() => window._settings.Language = code);
            Save("language-" + code + "-home", 880, 610);
            window._page = Page.Settings;
            foreach (var section in new[] { SettingsSection.Appearance, SettingsSection.Playback })
            {
                window.OpenSettings(section);
                Save("language-" + code + "-" + section, 880, 610);
            }
            window.OpenWelcome();
            Save("language-" + code + "-permissions", 880, 610);
            window.CloseOverlay();
            // German has the longest words, so it shows what no longer fits.
            if (code == "de")
                SaveLongestTexts(window, name => Save("language-de-" + name, 880, 610));
            window._page = Page.Home;
        }
        window.ChangeSetting(() => window._settings.Language = "en");
        window._accountPhoto = DemoCovers.GetUrl(1);
        var planned = window._dailyMix.ToList();
        var opener = window.GetNextOpener();
        window._upcoming.Insert(0, opener);
        check(
            opener.Id != window._currentTrack.Id && window.GetNextOpener().Id != opener.Id,
            "the DJ shows a first track that is neither playing nor next"
        );
        window._upcoming.RemoveAt(0);
        window.ToggleOverlay(Overlay.Dj);
        Save("demo-dj");
        window.Taste.Level = DjLevel.Discover;
        window._playbackSource = new(DjSourceName, null, planned);
        Save("demo-dj-compact", 880, 610);
        window._playbackSource = null;
        window.Taste.Level = DjLevel.Balanced;
        window.CloseOverlay();
        window._scroll = 6;
        window.SnapScroll();
        Save("demo-home-scrolled");
        for (int i = 0; i < SpotifyLists.Featured.Length; i++)
            window._featuredCovers[SpotifyLists.Featured[i].Id] = DemoCovers.GetUrl(i + 2);
        window._scroll = 9;
        window.SnapScroll();
        Save("demo-home-trending");
        window._scroll = 99;
        window.SnapScroll();
        Save("demo-home-countries", 1170, 900);
        window._scroll = 0;
        window._page = Page.Playlist;
        window._currentItem = window.Localize(SpotifyLists.Featured[0]);
        window._isPlaylistBlocked = true;
        Save("demo-spotify-list");
        window._isPlaylistBlocked = false;
        window._page = Page.Playlists;
        window._scroll = 0;
        window.SnapScroll();
        Save("demo-collection");
        Save("demo-collection-compact", 880, 610);
        window._page = Page.Playlist;
        window._currentItem = window._library.Playlists.Items[1];
        window._scroll = 0;
        window._tracks.Clear();
        window._tracks.AddRange(window._demoSongs);
        window._hasMoreTracks = false;
        window.SnapScroll();
        window.ShowToast(
            new Toast(
                Translate("Added to Liked Songs"),
                "Night ideas",
                DemoCovers.GetUrl(1),
                Translate("Undo"),
                () => { }
            )
        );
        Save("demo-playlist");
        window.HideToast();
        var song = new MenuTarget(window._tracks[3]);
        SaveMenu("demo-menu-song", window.GetMenuActions(song), GetMenuHeader(song));
        var playlist = new MenuTarget(null, window._library.Playlists.Items[0], Page.Playlist);
        SaveMenu("demo-menu-playlist", window.GetMenuActions(playlist), GetMenuHeader(playlist));
        SaveMenu(
            "demo-menu-add",
            [
                new(Translate("New playlist…"), () => { }, Icons.Add),
                MenuEntry.Separator,
                .. window._library.Playlists.Items.Select(item => new MenuEntry(
                    item.Name,
                    () => { },
                    Icons.MusicNote,
                    item.Cover
                )),
            ]
        );
        SaveMenu("demo-menu-filter", [new("1990s", () => { }), new("2000s", () => { })]);
        window._scroll = 8;
        window.SnapScroll();
        Save("demo-playlist-scrolled");
        SaveListSnapshots(window, (name, isCompact) =>
            Save(name, isCompact ? 880 : 1170, isCompact ? 610 : 758)
        );
        window.ShowError(new HttpRequestException());
        Save("demo-error", 880, 610);
        window.HideToast();
        window.OpenWelcome();
        Save("demo-permissions");
        window.CloseOverlay();
        TestGuide(check, window, Save);
        window._page = Page.NowPlaying;
        window._songLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        window._positionMs = 1700;
        window._positionUpdatedAt = NowMs;
        Save("demo-words");
        window.Navigate(Page.Settings);
        window._settings.EqualizerGains = [6, 5, 4, 2, 0, 0, 1, 2, 3, 2];
        window._settings.UsesEqualizer = true;
        window.OpenSettings(SettingsSection.Equalizer);
        window._cable = null;
        Save("demo-equalizer-step1", 880, 610);
        Save("demo-equalizer-steps", 1170, 1300);
        window._cable = new("demo", false);
        window._equalizerFolder = null;
        Save("demo-equalizer-step2", 880, 610);
        window._equalizerFolder = "demo";
        Save("demo-equalizer-step3", 880, 610);
        foreach (var section in Enum.GetValues<SettingsSection>())
        {
            window.OpenSettings(section);
            window._equalizerFolder = "demo";
            window._cable = new("demo", true);
            Save("demo-settings-" + section.ToString().ToLowerInvariant());
        }
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void SaveLongestTexts(MainWindow window, Action<string> save)
    {
        foreach (var section in Enum.GetValues<SettingsSection>())
        {
            window.OpenSettings(section);
            save(section.ToString());
        }
        window._settings.IsGuidePending = true;
        window.OfferWelcome();
        foreach (var step in Enum.GetValues<GuideStep>())
        {
            window._guideStep = step;
            save("guide-" + step);
        }
        window._settings.IsGuidePending = false;
        window.CloseOverlay();
        window.ToggleOverlay(Overlay.Dj);
        window._overlayOpenedAt = 0;
        save("dj");
        window.CloseOverlay();
    }

    private static void SaveListSnapshots(MainWindow window, Action<string, bool> save)
    {
        void MoveTo(int row)
        {
            window._scroll = row;
            window.SnapScroll();
        }
        window._ownUserId = "me";
        window._library.Playlists.Items[1] = window._library.Playlists.Items[1] with
        {
            OwnerId = "me",
        };
        window._currentItem = window._library.Playlists.Items[1];
        window._trackOffset = window._tracks.Count;
        window._newVersion = new(0, 19, 0);
        MoveTo(2);
        window._widgets.Pointer = new(44, 420);
        save("demo-reorder", false);
        window._widgets.Pointer = new(-1, -1);
        foreach (int row in new[] { 1, 2, 4 })
            window._selectedIds.Add(window._tracks[row].Id);
        save("demo-selection", false);
        save("demo-selection-compact", true);
        window._selectedIds.Clear();
        window._newVersion = null;
        window._page = Page.Liked;
        MoveTo(0);
        window._listView = new(Decade: 1990, Sort: ListSort.Artist);
        save("demo-liked-filtered", false);
        save("demo-liked-filtered-compact", true);
        window._listView = DefaultListView;
        window._page = Page.Album;
        window._library.Saved["spotify:album:item1"] = true;
        save("demo-album", false);
        window._page = Page.FollowedArtists;
        save("demo-followed", false);
        window._page = Page.Playlists;
        window._settings.UsesCollectionGrid = false;
        save("demo-collection-names", false);
        window._settings.UsesCollectionGrid = true;
        window._newPlaylistTracks = [window._demoSongs[0]];
        window.ToggleOverlay(Overlay.NewPlaylist);
        window._overlayOpenedAt = 0;
        save("demo-new-playlist", false);
        window.CloseOverlay();
        window._upcoming.AddRange(window._demoSongs.Skip(4).Take(12));
        window.ToggleOverlay(Overlay.Queue);
        window._overlayOpenedAt = 0;
        window._widgets.Pointer = new(900, 380);
        save("demo-queue-tools", false);
        window._widgets.Pointer = new(-1, -1);
        window.CloseOverlay();
        window._recentSearches = ["april moon", "costa norte", "rain and coffee"];
        window._page = Page.Search;
        save("demo-recent-searches", false);
        window._page = Page.Playlist;
    }

    private Song[] _demoSongs;

    private void FillWithDemoMusic()
    {
        DemoCovers.AddTo(_covers);
        string[] names =
        [
            "Quiet mornings",
            "Night ideas",
            "On the road",
            "Sunday at home",
            "Easy running",
            "Rain and coffee",
            "Verano 2019",
            "Focus time",
        ];
        string[] artists = ["April Moon", "Sail", "North Coast", "The Clocks", "Tide"];
        MediaItem CreateItem(int i) =>
            new("item" + i, names[i % 8], DemoCovers.GetUrl(i), artists[i % 5], 40 + 17 * i);
        Song CreateSong(int i) =>
            new(
                "spotify:track:demo" + i,
                names[(i * 3 + 1) % 8],
                artists[i % 5],
                150000 + 9000 * i,
                DemoCovers.GetUrl(i),
                names[(i + 4) % 8],
                "album" + i,
                "artist" + i % 5
            )
            {
                Year = 1990 + 7 * (i % 5),
                Added = DateTime.UtcNow.AddDays(-i * i).ToString("s") + "Z",
            };
        _library.Playlists.Items.AddRange(Enumerable.Range(0, 8).Select(CreateItem));
        _library.Artists.Items.AddRange(
            Enumerable
                .Range(0, 5)
                .Select(i => new MediaItem("artist" + i, artists[i], DemoCovers.GetUrl(i)))
        );
        _recentItems.AddRange(Enumerable.Range(1, 7).Select(CreateItem));
        _hasRecentHistory = true;
        _newReleases.AddRange(
            Enumerable
                .Range(3, 4)
                .Select(i => new Release(CreateItem(i), DateTime.Today.AddDays(3 - 3 * i)))
        );
        _dailyMix = Enumerable.Range(2, 6).Select(CreateSong).ToList();
        _likedSongs.Total = 1284;
        _currentTrack = CreateSong(3);
        _likedSongs.Remember(_currentTrack, true);
        _outputName = SoloistReceiver.DeviceName;
        _isPlaying = true;
        _positionMs = 61000;
        _positionUpdatedAt = NowMs;
        _demoSongs = Enumerable.Range(0, 30).Select(CreateSong).ToArray();
    }

    /// <summary>Fills a window that has no account, to try its animations without any sound.</summary>
    internal void ShowDemo()
    {
        CloseOverlay();
        FillWithDemoMusic();
        string[] lines = Enumerable
            .Range(0, 40)
            .Select(i => $"[00:{i:00}.00]Test verse {i + 1} with several words")
            .ToArray();
        _songLyrics.Current = Lyrics.Parse(string.Join("\n", lines));
        _songLyrics.TrackId = _currentTrack.Id;
        // As if the DJ were playing, so that its record turns.
        _playbackSource = new(DjSourceName, null, [.. _demoSongs]);
        _positionMs = 0;
        _positionUpdatedAt = NowMs;
        Invalidate();
    }

    internal static void MeasurePaintTimes()
    {
        const int frames = 60;
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window._songLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        window._tracks.AddRange(window._demoSongs);
        window._currentItem = window._library.Playlists.Items[0];
        window.ClientSize = new(1755, 1137);
        window._canvas.Scale = 1.5f;
        using var image = new Bitmap(1755, 1137, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(image);
        foreach (var page in new[] { Page.Home, Page.Playlist, Page.NowPlaying, Page.Settings })
        {
            window._page = page;
            window.DrawWindow(graphics);
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < frames; i++)
            {
                window._positionMs = 1000 + 30 * i;
                window._positionUpdatedAt = NowMs;
                window.DrawWindow(graphics);
            }
            double fullMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds / frames;
            graphics.SetClip(new Rectangle(660, 400, 1000, 80));
            start = Stopwatch.GetTimestamp();
            for (int i = 0; i < frames; i++)
                window.DrawWindow(graphics);
            double partMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds / frames;
            graphics.ResetClip();
            Console.WriteLine($"{page}: whole window {fullMs:0.0} ms, one line {partMs:0.0} ms");
        }
    }
}
