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
        TestSettingsControls(check, dir);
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
            LyricsMatch.GetBaseTitle("Tide - Remastered 2011") == "Tide"
                && LyricsMatch.GetBaseTitle("Tide (feat. Other)") == "Tide"
                && LyricsMatch.GetBaseTitle("(Intro)") == "(Intro)",
            "ignore edition notes in a title"
        );
        var track = new Song("spotify:track:a", "Tidé - Remastered 2011", "Sail, Sol", 200000);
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
            GetText(LrclibFormat.ChooseMatch(track, matches.AsArray()), "syncedLyrics")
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
        var provider = new LrclibProvider(LyricsHttp.Shared);
        Task.WaitAll(
            tracks.Select(async track =>
            {
                var found = await provider.FindAsync(track, true, CancellationToken.None);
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
            covers.All(color =>
                (Backdrop.GetLuminance(Backdrop.GetReadableAccent(color)) + .05) / .05 >= 4.5
            ),
            "the accent of any cover has enough contrast on black"
        );
        IsLight = true;
        double background = Backdrop.GetLuminance(BackgroundColor) + .05;
        check(
            covers.All(color =>
                background / (Backdrop.GetLuminance(Backdrop.GetReadableAccent(color)) + .05) >= 4.5
            )
                && new[] { InkColor, MutedColor, FaintColor }.All(color =>
                    background / (Backdrop.GetLuminance(color) + .05) >= 4.5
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
        var recent = HomeScreen.ParseRecentItems(
            history,
            [new("mia", "Mia", "https://i.scdn.co/image/y")]
        );
        check(
            recent.Select(item => item.Id).SequenceEqual(new[] { "mia", "alb" })
                && HomeScreen.ParseRecentItems(null, []).Count == 0,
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
            ReleaseReader.Parse(albums, new DateTime(2026, 12, 30)).Single().Album.Id == "nuevo",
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
            window.SoloistScreen.ReceiverInstalled,
            window.SoloistScreen.ReceiverConfigured,
            window.Output.ReceiverRunning,
            window.Output.IsReceiverLoggedIn
        );
        void Set(bool isInstalled, bool isConfigured, bool isRunning, bool isLinked)
        {
            window.SoloistScreen.ReceiverInstalled = isInstalled;
            window.SoloistScreen.ReceiverConfigured = isConfigured;
            window.Output.ReceiverRunning = isRunning;
            window.Output.IsReceiverLoggedIn = isLinked;
            window.GuideScreen.RefreshGuide();
        }
        void SaveStep(string name)
        {
            save("guide-" + name, 1170, 758);
            window.ChangeSetting(() => window.Settings.Language = "es");
            save("guide-" + name + "-compact-es", 880, 610);
            window.ChangeSetting(() => window.Settings.Language = "en");
        }

        var seen = new List<GuideScreen.GuideStep>();
        window.Settings.IsGuidePending = true;
        window.GuideScreen.OfferWelcome();
        bool isOffered = window.OpenOverlay == Overlay.Welcome && window.GuideScreen.IsGuideOpen;
        Set(false, false, false, false);
        seen.Add(window.GuideScreen.Step);
        SaveStep("2-player");
        Set(true, false, false, false);
        seen.Add(window.GuideScreen.Step);
        SaveStep("3-key");
        Set(true, true, true, false);
        seen.Add(window.GuideScreen.Step);
        SaveStep("4-connect");
        // The pictures and the numbers of the rows change together, on this PC and on the phone.
        SaveGuideScenes(window, (name, width, height) =>
            save("guide-scene-" + name, width, height)
        );
        window.GuideScreen.RefreshGuide();
        window.SoloistScreen.EditReceiverKey();
        seen.Add(window.GuideScreen.Step);
        window.SoloistScreen.CancelKeyChange();
        Set(true, true, true, true);
        seen.Add(window.GuideScreen.Step);
        SaveStep("5-done");
        check(
            isOffered
                && seen.SequenceEqual([
                    GuideScreen.GuideStep.Player,
                    GuideScreen.GuideStep.Key,
                    GuideScreen.GuideStep.Connect,
                    GuideScreen.GuideStep.Key,
                    GuideScreen.GuideStep.Done,
                ])
                && !window.Settings.IsGuidePending,
            "the guide follows what is already done and ends by itself"
        );
        window.CloseOverlay();
        window.Settings.IsGuidePending = true;
        window.GuideScreen.OpenWelcome();
        Set(false, false, false, false);
        window.GuideScreen.LeaveGuide();
        check(
            window.OpenOverlay == Overlay.None
                && !window.Settings.IsGuidePending
                && window.Notices.Text != "",
            "leaving the guide halfway says where to finish, and does not insist"
        );
        window.Notices.Hide();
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
        check(
            window.OpenMenu == null,
            "a menu that arrives late does not open over other programs"
        );
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    private static void TestTheme(Action<bool, string> check)
    {
        using var window = new MainWindow(true);
        bool startsDark = !IsLight && window.BackColor.ToArgb() == Color.Black.ToArgb();
        window.ChangeSetting(() => window.Settings.Theme = Theme.Light);
        bool isLight =
            IsLight
            && window.BackColor == ToColor(BackgroundColor)
            && window.InputBox.ForeColor == ToColor(InkColor);
        window.ChangeSetting(() => window.Settings.Theme = Theme.Dark);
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
        window.Notices.Show(new Toast("Test", ActionLabel: "Undo", Action: () => wasUndone = true));
        window.DrawWindow(graphics);
        window.Widgets.HitAreas[^1].Action();
        check(wasUndone && window.Notices.Text == "", "the toast action runs once and closes it");
        window.Notices.Show("Test");
        window.Notices.Until = NowMs - 1;
        window.OnClockTick();
        check(window.Notices.Text == "", "toasts leave on their own");

        window.GuideScreen.OpenWelcome();
        window.DrawWindow(graphics);
        check(
            window.OpenOverlay == Overlay.Welcome && window.Widgets.HitAreas.Count > 4,
            "the permissions window opens with its actions"
        );
        Message message = default;
        window.ProcessCmdKey(ref message, Keys.Escape);
        check(
            window.OpenOverlay == Overlay.None
                && window.Settings.DeclinedPermissions
                    == "user-read-recently-played user-follow-read user-follow-modify "
                        + "playlist-modify-private playlist-modify-public",
            "Esc postpones the permissions and remembers it"
        );

        window.Tracks.Clear();
        window.Navigate(Page.Settings);
        foreach (
            SettingsScreen.SettingsSection section in Enum.GetValues<SettingsScreen.SettingsSection>()
        )
        {
            window.SettingsScreen.Open(section);
            window.SettingsScreen.EqualizerFolder = "demo";
            window.SettingsScreen.InstalledCable = new("demo", true);
            window.DrawWindow(graphics);
            check(window.Widgets.HitAreas.Count > 12, "settings section " + section);
        }
        window.SettingsScreen.Section = SettingsScreen.SettingsSection.Appearance;
        window.ChangeSetting(() => window.Settings.InterfacePercent = 125);
        check(
            Math.Abs(window.Canvas.Scale - 1.25f) < .001 && window.MinimumSize.Width == 1100,
            "the interface size changes at once"
        );
        window.ChangeSetting(() => window.Settings.InterfacePercent = 100);
        window.ChangeSetting(() => window.Settings.Language = "en");
        window.Player.SetPlaybackState(new("spotify:track:a", "A", "Artist", 60000), 0, true);
        bool showsSong = window.Text == "A · Artist";
        window.Player.SetPlaybackState(new("spotify:track:b", "B", "", 60000), 0, true);
        bool showsNext = window.Text == "B";
        window.Player.IsPlaying = false;
        window.OnClockTick();
        check(
            showsSong && showsNext && window.Text == "Aura",
            "the taskbar shows the song that plays, and Aura when it is paused"
        );
        window.Player.SetPlaybackState(new("spotify:track:a", "A", "Artist", 60000), 0, true);
        bool isEnglish = Translate("Settings") == "Settings";
        window.ChangeSetting(() => window.Settings.Language = "es");
        check(
            isEnglish && Translate("Settings") == "Ajustes",
            "the language changes without restarting"
        );
        window.ChangeSetting(() => window.Settings.Language = "en");
        window.SettingsScreen.ShiftLyrics(2000);
        bool isLate = window.SettingsScreen.GetLyricsOffsetText() == "2.0 s later";
        window.SettingsScreen.ShiftLyrics(-2300);
        bool isEarly = window.SettingsScreen.GetLyricsOffsetText() == "0.3 s earlier";
        window.SettingsScreen.ShiftLyrics(300);
        check(
            isLate && isEarly && window.SettingsScreen.GetLyricsOffsetText() == "On time",
            "the timing of the lyrics is told in words"
        );
        window.Player.CurrentTrack = new("spotify:track:a", "A", "Artist", 60000);
        window.Player.PositionMs = 5000;
        window.Player.IsPlaying = false;
        window.Motion.IsEnabled = true;
        bool isLit =
            window.NowPlayingScreen.LyricLinePositionMs == 5000 + NowPlayingScreen.LyricLeadMs;
        window.Motion.IsEnabled = false;
        check(
            isLit
                && window.NowPlayingScreen.LyricPositionMs == 5000
                && window.NowPlayingScreen.LyricLinePositionMs == 5000,
            "a line lights up just before it is sung and its words stay exact"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    /// <summary>Pages filled with invented music, to review how they look in use.</summary>
    private static void SaveSnapshots(string dir, Action<bool, string> check, Theme theme)
    {
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(new FakeSpotifyServer(), EarlierScopes)
        );
        DemoCovers.AddTo(window.CoverStore.Pictures);
        string prefix = theme == Theme.Light ? "light-" : "";
        window.ChangeSetting(() => window.Settings.Theme = theme);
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
        window.Page = Page.Home;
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
            window.ChangeSetting(() => window.Settings.Language = code);
            Save("language-" + code + "-home", 880, 610);
            window.Page = Page.Settings;
            foreach (
                SettingsScreen.SettingsSection section in new[]
                {
                    SettingsScreen.SettingsSection.Appearance,
                    SettingsScreen.SettingsSection.Playback,
                }
            )
            {
                window.SettingsScreen.Open(section);
                Save("language-" + code + "-" + section, 880, 610);
            }
            window.GuideScreen.OpenWelcome();
            Save("language-" + code + "-permissions", 880, 610);
            window.CloseOverlay();
            PlaybackSource shownSource = window.Player.Source;
            window.Player.Source = new(PlaybackSource.DjName, null, [.. window._demoSongs]);
            window.ToggleOverlay(Overlay.Dj, false);
            Save("language-" + code + "-dj-playing", 880, 610);
            var links = window
                .Widgets.HitAreas.Where(area => area.Bounds.Height == 26)
                .TakeLast(2)
                .ToList();
            check(
                links.Count == 2 && links[0].Bounds.Right < links[1].Bounds.Left,
                code + ": the links of the DJ do not overlap"
            );
            window.CloseOverlay();
            window.Player.Source = shownSource;
            // German has the longest words, so it shows what no longer fits.
            if (code == "de")
                SaveLongestTexts(window, name => Save("language-de-" + name, 880, 610));
            window.Page = Page.Home;
        }
        window.ChangeSetting(() => window.Settings.Language = "en");
        window._accountPhoto = DemoCovers.GetUrl(1);
        var planned = window.Dj.DailyMix.ToList();
        var opener = window.Dj.GetNextOpener();
        window.Player.Upcoming.Insert(0, opener);
        check(
            opener.Id != window.Player.CurrentTrack.Id && window.Dj.GetNextOpener().Id != opener.Id,
            "the DJ shows a first track that is neither playing nor next"
        );
        window.Player.Upcoming.RemoveAt(0);
        window.ToggleOverlay(Overlay.Dj);
        Save("demo-dj");
        window.Dj.Taste.Level = DjLevel.Discover;
        window.Player.Source = new(PlaybackSource.DjName, null, planned);
        Save("demo-dj-compact", 880, 610);
        window.Player.Source = null;
        window.Dj.Taste.Level = DjLevel.Balanced;
        window.CloseOverlay();
        window.ScrollTarget = 6;
        window.SnapScroll();
        Save("demo-home-scrolled");
        for (int i = 0; i < SpotifyLists.Featured.Length; i++)
            window.HomeScreen.FeaturedCovers[SpotifyLists.Featured[i].Id] = DemoCovers.GetUrl(
                i + 2
            );
        window.ScrollTarget = 9;
        window.SnapScroll();
        Save("demo-home-trending");
        window.ScrollTarget = 21;
        window.SnapScroll();
        Save("demo-home-discover", 1170, 900);
        window.ScrollTarget = 99;
        window.SnapScroll();
        Save("demo-home-countries", 1170, 900);
        window.ScrollTarget = 0;
        window.Page = Page.Playlist;
        window.CurrentItem = window.HomeScreen.Localize(SpotifyLists.Featured[0]);
        window.TrackListScreen.IsBlocked = true;
        Save("demo-spotify-list");
        window.TrackListScreen.IsBlocked = false;
        window.Page = Page.Playlists;
        window.ScrollTarget = 0;
        window.SnapScroll();
        Save("demo-collection");
        Save("demo-collection-compact", 880, 610);
        window.Page = Page.Playlist;
        window.CurrentItem = window.Library.Playlists.Items[1];
        window.ScrollTarget = 0;
        window.Tracks.Clear();
        window.Tracks.AddRange(window._demoSongs);
        window.HasMoreTracks = false;
        window.SnapScroll();
        window.Notices.Show(
            new Toast(
                Translate("Added to Liked Songs"),
                "Night ideas",
                DemoCovers.GetUrl(1),
                Translate("Undo"),
                () => { }
            )
        );
        Save("demo-playlist");
        window.Notices.Hide();
        MenuTarget song = new MenuTarget(window.Tracks[3]);
        SaveMenu("demo-menu-song", window.GetMenuActions(song), GetMenuHeader(song));
        MenuTarget playlist = new MenuTarget(
            null,
            window.Library.Playlists.Items[0],
            Page.Playlist
        );
        SaveMenu("demo-menu-playlist", window.GetMenuActions(playlist), GetMenuHeader(playlist));
        SaveMenu(
            "demo-menu-add",
            [
                new(Translate("New playlist…"), () => { }, Icons.Add),
                MenuEntry.Separator,
                .. window.Library.Playlists.Items.Select(item => new MenuEntry(
                    item.Name,
                    () => { },
                    Icons.MusicNote,
                    item.Cover
                )),
            ]
        );
        window.ScrollTarget = 8;
        window.SnapScroll();
        Save("demo-playlist-scrolled");
        SaveListSnapshots(window, (name, isCompact) =>
            Save(name, isCompact ? 880 : 1170, isCompact ? 610 : 758)
        );
        window.Notices.ShowError(new HttpRequestException());
        Save("demo-error", 880, 610);
        window.Notices.Hide();
        window.GuideScreen.OpenWelcome();
        Save("demo-permissions");
        window.CloseOverlay();
        TestGuide(check, window, Save);
        window.Page = Page.NowPlaying;
        window.NowPlayingScreen.SongLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        window.Player.PositionMs = 1700;
        window.Player.PositionUpdatedAt = NowMs;
        Save("demo-words");
        window.Navigate(Page.Settings);
        window.Settings.EqualizerGains = [6, 5, 4, 2, 0, 0, 1, 2, 3, 2];
        window.Settings.UsesEqualizer = true;
        window.SettingsScreen.Open(SettingsScreen.SettingsSection.Equalizer);
        window.SettingsScreen.InstalledCable = null;
        Save("demo-equalizer-step1", 880, 610);
        Save("demo-equalizer-steps", 1170, 1300);
        window.SettingsScreen.InstalledCable = new("demo", false);
        window.SettingsScreen.EqualizerFolder = null;
        Save("demo-equalizer-step2", 880, 610);
        window.SettingsScreen.EqualizerFolder = "demo";
        Save("demo-equalizer-step3", 880, 610);
        foreach (
            SettingsScreen.SettingsSection section in Enum.GetValues<SettingsScreen.SettingsSection>()
        )
        {
            window.SettingsScreen.Open(section);
            window.SettingsScreen.EqualizerFolder = "demo";
            window.SettingsScreen.InstalledCable = new("demo", true);
            Save("demo-settings-" + section.ToString().ToLowerInvariant());
        }
        TestConfirmedSetting(check, window, Save);
        TestDjButton(check, window, Save);
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestSongChange(
        Action<bool, string> check,
        MainWindow window,
        Action<string, int, int> save
    )
    {
        var player = window.Player;
        var change = window.SongChange;
        var page = window.Page;
        var (song, positionMs, repeat) = (
            player.CurrentTrack,
            player.PositionMs,
            player.RepeatMode
        );
        var upcoming = player.Upcoming.ToList();
        player.RepeatMode = 0;
        window.Page = Page.NowPlaying;
        player.PositionMs = song.Duration / 2;
        save("song-change-before", 1170, 758);
        var before = window.Backdrop.CoverColors;
        check(change.Amount == 0, "in the middle of a song the next one does not show");
        player.PositionMs = song.Duration - 3000;
        save("song-change", 1170, 758);
        save("song-change-compact", 880, 610);
        check(
            change.Amount is > .5f and < 1
                && change.Next.Id == upcoming[0].Id
                && window.Backdrop.CoverColors != before,
            "near the end, the cover and the colours of the next song arrive"
        );
        bool shownBefore = change.IsFinishing;
        window.Motion.IsEnabled = true;
        player.CurrentTrack = upcoming[0];
        change.Update();
        bool finishes = change.IsFinishing;
        player.CurrentTrack = song;
        change.Update();
        check(
            !shownBefore && finishes && !change.IsFinishing,
            "the cover grows to its whole size when the expected song starts, and not with another"
        );
        window.Motion.IsEnabled = false;
        player.RepeatMode = 2;
        change.Update();
        check(change.Next == null && change.Amount == 0, "a song on repeat has no next one");
        player.RepeatMode = 0;
        player.Upcoming.Clear();
        change.Update();
        check(change.Amount == 0, "without a queue there is nothing to show");
        player.Upcoming.AddRange(upcoming);
        check(
            SongChange.GetAmount(180000, 180000) == 1
                && SongChange.GetAmount(172000, 180000) == 0
                && SongChange.GetAmount(7000, 12000) == 0
                && SongChange.GetAmount(0, 0) == 0,
            "the next song takes eight seconds, or less in a short one"
        );
        (player.PositionMs, player.RepeatMode, window.Page) = (positionMs, repeat, page);
        change.Update();
    }

    private static void TestDjButton(
        Action<bool, string> check,
        MainWindow window,
        Action<string, int, int> save
    )
    {
        window.SettingsScreen.Open(SettingsScreen.SettingsSection.Appearance);
        save("dj-button-colors", 1170, 758);
        var (main, second) = window.Backdrop.CoverColors;
        check(
            main != second && main != InkColor && !window.Settings.ShowsCoverOnDj,
            "the DJ has two colours of the cover unless the user prefers the photo"
        );
        window.Settings.ShowsCoverOnDj = true;
        save("dj-button-photo", 1170, 758);
        window.Settings.ShowsCoverOnDj = false;
        var track = window.Player.CurrentTrack;
        window.Player.CurrentTrack = null;
        check(
            window.Backdrop.CoverColors == (InkColor, InkColor),
            "without music it has the colour of the text"
        );
        window.Player.CurrentTrack = track;
        TestSongChange(check, window, save);
        TestClouds(check);
        check(
            ProcessSpeed.SetFull(true) && ProcessSpeed.SetFull(false),
            "Windows accepts that Aura keeps its speed without the focus"
        );
    }

    private static void TestClouds(Action<bool, string> check)
    {
        using var clouds = new Clouds(16, 1.5f);
        int[] GetPixels(float seconds, (int Main, int Second) colors)
        {
            clouds.Render(60, 60, seconds, colors);
            return
            [
                .. Enumerable
                    .Range(0, 36)
                    .Select(i =>
                        clouds.Picture.GetPixel(5 + i % 6 * 10, 5 + i / 6 * 10).ToArgb() & 0xffffff
                    ),
            ];
        }
        var first = GetPixels(10, Clouds.RestColors);
        check(
            first.SequenceEqual(GetPixels(10, Clouds.RestColors))
                && !first.SequenceEqual(GetPixels(14, Clouds.RestColors)),
            "the clouds only change with time"
        );
        check(
            GetPixels(10, Clouds.Prepare((0xffffff, 0xffff80)))
                .All(color => Backdrop.GetLuminance(color) < .4),
            "with a white cover the clouds stay dark enough for a white heart"
        );
        // Taller than two strips, and without reaching the end of the third.
        clouds.Render(90, 150, 10, Clouds.RestColors);
        using var strips = new Bitmap(90, 150, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(strips))
            clouds.Draw(graphics);
        check(
            Enumerable
                .Range(0, 90 * 150)
                .All(i =>
                    strips.GetPixel(i % 90, i / 90) == clouds.Picture.GetPixel(i % 90, i / 90)
                ),
            "clouds drawn in strips are the same as in one picture"
        );
    }

    private static void TestConfirmedSetting(
        Action<bool, string> check,
        MainWindow window,
        Action<string, int, int> save
    )
    {
        var settings = window.SettingsScreen;
        int times = 0;
        settings.PressConfirmed(() => times++);
        check(
            times == 0 && settings.ConfirmButton.Look == StepLook.Asking,
            "a setting that deletes something asks first"
        );
        save("settings-asking", 1170, 758);
        settings.PressConfirmed(() => times++);
        check(
            times == 1 && settings.ConfirmButton.Look == StepLook.Done,
            "the second press does it, and the button tells"
        );
        save("settings-done", 1170, 758);
        settings.PressConfirmed(() => times++);
        settings.Open(SettingsScreen.SettingsSection.Account);
        check(
            times == 1 && settings.ConfirmButton.Look == StepLook.Normal,
            "opening another section forgets the question"
        );
    }

    private static void SaveLongestTexts(MainWindow window, Action<string> save)
    {
        foreach (
            SettingsScreen.SettingsSection section in Enum.GetValues<SettingsScreen.SettingsSection>()
        )
        {
            window.SettingsScreen.Open(section);
            save(section.ToString());
        }
        window.Settings.IsGuidePending = true;
        window.GuideScreen.OfferWelcome();
        foreach (GuideScreen.GuideStep step in Enum.GetValues<GuideScreen.GuideStep>())
        {
            window.GuideScreen.Step = step;
            save("guide-" + step);
        }
        window.Settings.IsGuidePending = false;
        window.CloseOverlay();
        window.ToggleOverlay(Overlay.Dj);
        window._overlayOpenedAt = 0;
        save("dj");
        window.CloseOverlay();
    }

    private const float ContentLeftForFilters = 120;

    private static void SaveListSnapshots(MainWindow window, Action<string, bool> save)
    {
        void MoveTo(int row)
        {
            window.ScrollTarget = row;
            window.SnapScroll();
        }
        window.PlaylistEditor.OwnUserId = "me";
        window.Library.Playlists.Items[1] = window.Library.Playlists.Items[1] with
        {
            OwnerId = "me",
            Description = "Quiet songs for the last hours of the day",
            IsPublic = false,
        };
        window.CurrentItem = window.Library.Playlists.Items[1];
        window.TrackOffset = window.Tracks.Count;
        window.Updates.NewVersion = new(0, 19, 0);
        MoveTo(2);
        window.Widgets.Pointer = new(44, 420);
        save("demo-reorder", false);
        window.Widgets.Pointer = new(-1, -1);
        foreach (int row in new[] { 1, 2, 4 })
            window.TrackListScreen.SelectedIds.Add(window.Tracks[row].Id);
        save("demo-selection", false);
        save("demo-selection-compact", true);
        window.TrackListScreen.SelectedIds.Clear();
        window.ConnectionPill.Show(Connection.SpotifyDown);
        save("demo-spotify-down", false);
        save("demo-spotify-down-compact", true);
        window.ConnectionPill.Show(Connection.Offline);
        save("demo-offline", false);
        save("demo-offline-compact", true);
        var songs = window.Tracks.ToList();
        window.Tracks.Clear();
        save("demo-offline-empty", false);
        window.Tracks.AddRange(songs);
        window.ConnectionPill.Show(Connection.Fine);
        window.Updates.NewVersion = null;
        window.Page = Page.Liked;
        MoveTo(0);
        window.TrackListScreen.ListView = new ListView(Sort: ListSort.Artist).Toggle(
            ListFilter.Era,
            "1990"
        );
        save("demo-liked-filtered", false);
        save("demo-liked-filtered-compact", true);
        foreach (var filter in new[] { ListFilter.Era, ListFilter.Artist, ListFilter.Added })
        {
            window.FilterPanel.Open(filter, new(ContentLeftForFilters, 340));
            window._overlayOpenedAt = 0;
            save("demo-filter-" + filter.ToString().ToLowerInvariant(), false);
            save($"demo-filter-{filter.ToString().ToLowerInvariant()}-compact", true);
            window.CloseOverlay();
        }
        window.TrackListScreen.ListView = TrackListScreen.DefaultListView;
        window.DeletePlaylistPanel.Show(window.Library.Playlists.Items[1]);
        window._overlayOpenedAt = 0;
        save("demo-delete-playlist", false);
        window.CloseOverlay();
        window.Page = Page.SpotifyLists;
        save("demo-spotify-lists", false);
        save("demo-spotify-lists-compact", true);
        window.Page = Page.Playlists;
        window.Widgets.Pointer = new(330, 300);
        save("demo-collection-hover", false);
        window.Widgets.Pointer = new(-1, -1);
        window.Page = Page.Album;
        window.Library.Saved["spotify:album:item1"] = true;
        save("demo-album", false);
        window.Page = Page.FollowedArtists;
        save("demo-followed", false);
        window.Page = Page.Releases;
        save("demo-releases", false);
        save("demo-releases-compact", true);
        window.Page = Page.Playlists;
        window.Settings.UsesCollectionGrid = false;
        save("demo-collection-names", false);
        window.Settings.UsesCollectionGrid = true;
        window.PlaylistEditor.NewPlaylistTracks = [window._demoSongs[0]];
        window.ToggleOverlay(Overlay.NewPlaylist);
        window._overlayOpenedAt = 0;
        save("demo-new-playlist", false);
        window.CloseOverlay();
        var playing = window.Player.CurrentTrack;
        window.Player.CurrentTrack = null;
        window.Player.PendingChange = new(null, "spotify:track:next", 0, NowMs, true);
        save("demo-switching", false);
        window.Player.PendingChange = null;
        window.Player.CurrentTrack = playing;
        window.PlaylistDetails.Show(window.Library.Playlists.Items[1]);
        window._overlayOpenedAt = 0;
        save("demo-playlist-details", false);
        save("demo-playlist-details-compact", true);
        window.Widgets.Pointer = new(380, 300);
        save("demo-playlist-details-cover", false);
        window.Widgets.Pointer = new(-1, -1);
        window.CloseOverlay();
        window.Player.Upcoming.AddRange(window._demoSongs.Skip(4).Take(12));
        window.LikedSongs.Remember(window.Player.Upcoming[0], true);
        window.LikedSongs.Remember(window.Player.Upcoming[3], true);
        window.ToggleOverlay(Overlay.Queue);
        window._overlayOpenedAt = 0;
        window.Widgets.Pointer = new(900, 380);
        save("demo-queue-tools", false);
        window.Widgets.Pointer = new(-1, -1);
        window.CloseOverlay();
        window.SearchScreen.Recent =
        [
            new(Song: window._demoSongs[0]),
            new(Artist: window.Library.Artists.Items[1]),
            new(Playlist: window.Library.Playlists.Items[3]),
            new(Song: window.Player.CurrentTrack),
            new("rain and coffee"),
        ];
        window.Page = Page.Search;
        save("demo-recent-searches", false);
        window.Page = Page.Playlist;
    }

    private Song[] _demoSongs;

    private void FillWithDemoMusic()
    {
        DemoCovers.AddTo(CoverStore.Pictures);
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
        Library.Playlists.Items.AddRange(Enumerable.Range(0, 8).Select(CreateItem));
        Library.Artists.Items.AddRange(
            Enumerable
                .Range(0, 5)
                .Select(i => new MediaItem("artist" + i, artists[i], DemoCovers.GetUrl(i)))
        );
        HomeScreen.RecentItems.AddRange(Enumerable.Range(1, 2).Select(CreateItem));
        HomeScreen.RecentItems.AddRange(
            Enumerable.Range(1, 5).Select(i => CreateItem(i) with { Id = "heard" + i })
        );
        Dj.ShowSuggestions(Enumerable.Range(10, 6).Select(CreateSong).ToList());
        HomeScreen.HasRecentHistory = true;
        Releases.Items.AddRange(
            Enumerable
                .Range(3, 4)
                .Select(i => new ReleaseReader.Release(
                    CreateItem(i) with
                    {
                        Id = "release" + i,
                    },
                    DateTime.Today.AddDays(3 - 3 * i)
                ))
        );
        Dj.DailyMix = Enumerable.Range(2, 6).Select(CreateSong).ToList();
        LikedSongs.Total = 1284;
        Player.CurrentTrack = CreateSong(3);
        LikedSongs.Remember(Player.CurrentTrack, true);
        Output.Name = SoloistReceiver.DeviceName;
        Player.IsPlaying = true;
        Player.PositionMs = 61000;
        Player.PositionUpdatedAt = NowMs;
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
        NowPlayingScreen.SongLyrics.Current = Lyrics.Parse(string.Join("\n", lines));
        NowPlayingScreen.SongLyrics.TrackId = Player.CurrentTrack.Id;
        // As if the DJ were playing, so that its record turns.
        Player.Source = new(PlaybackSource.DjName, null, [.. _demoSongs]);
        Player.SetPlaybackState(Player.CurrentTrack, 0, true);
    }

    internal static void MeasurePaintTimes()
    {
        const int frames = 60;
        foreach (
            var (name, columns, width, height) in new[]
            {
                ("lyrics", 30, 1755, 1137),
                ("cover", 44, 338, 338),
                ("DJ", 16, 54, 54),
            }
        )
        {
            using var clouds = new Clouds(columns, 2);
            for (int i = 0; i < 100; i++)
                clouds.Render(width, height, i, Clouds.RestColors);
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 100; i++)
                clouds.Render(width, height, i, Clouds.RestColors);
            Console.WriteLine($"clouds, {name}: {clock.Elapsed.TotalMilliseconds / 100:0.00} ms");
        }
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window.NowPlayingScreen.SongLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        window.Tracks.AddRange(window._demoSongs);
        window.CurrentItem = window.Library.Playlists.Items[0];
        window.ClientSize = new(1755, 1137);
        window.Canvas.Scale = 1.5f;
        using var image = new Bitmap(1755, 1137, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(image);
        foreach (var page in new[] { Page.Home, Page.Playlist, Page.NowPlaying, Page.Settings })
        {
            window.Page = page;
            window.DrawWindow(graphics);
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < frames; i++)
            {
                window.Player.PositionMs = 1000 + 30 * i;
                window.Player.PositionUpdatedAt = NowMs;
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
