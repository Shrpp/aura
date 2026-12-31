using Microsoft.Win32;

namespace Aura;

internal sealed partial class MainWindow
{
    private void TestConveniences(Action<bool, string> check)
    {
        TestLinks(check);
        TestHistory(check);
        TestSleepTimer(check);
        TestMenus(check);
        TestVolumeWheel(check);
        TestIconSizes(check);
        TestCable(check);
        TestEqualizer(check);
        check(
            IsReachable(new(100, 100, 900, 600), [new(0, 0, 1920, 1080)])
                && !IsReachable(new(2500, 100, 900, 600), [new(0, 0, 1920, 1080)])
                && !IsReachable(new(100, -500, 900, 600), [new(0, 0, 1920, 1080)]),
            "the window never opens on a screen that is gone"
        );
    }

    private static void TestLinks(Action<bool, string> check)
    {
        const string id = "37i9dQZF1DXcBWIGoYBM5M";
        check(
            ParseLink($"https://open.spotify.com/playlist/{id}?si=abc_1&pi=2") == ("playlist", id)
                && ParseLink($" https://open.spotify.com/intl-es/track/{id}") == ("track", id)
                && ParseLink($"spotify:album:{id}") == ("album", id)
                && ParseLink("playlist") == null
                && ParseLink($"https://example.com/playlist/{id}") == null
                && ParseLink($"https://open.spotify.com/playlist/{id}/../x") == null,
            "recognise Spotify links and leave other text alone"
        );
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Navigate(Page.Search);
        window.InputBox.Text = $"https://open.spotify.com/album/{id}";
        check(window.InputBox.Text == "", "a pasted link is not searched");
        server.Reply("""{"name":"Record","artists":[{"name":"Sail"}]}""");
        check(
            Eventually(() => window.Page == Page.Album)
                && window.CurrentItem.Name == "Record"
                && server.Requests[0].Path == "/v1/albums/" + id,
            "a pasted link opens its page"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestHistory(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var list = new MediaItem("list", "List");
        window.Navigate(Page.Playlist, list);
        window.Tracks.Add(window.CreateTestSong());
        window.ScrollTarget = 7;
        window.Navigate(Page.Album, new("album", "Album"));
        window.OpenArtist(new("first", "First"));
        window.Tracks.Add(window.CreateTestSong());
        window.ArtistScreen.Releases.Add(new("release", "Release"));
        window.ScrollTarget = 2;
        window.OpenArtist(new("second", "Second"));
        window.NavigateBack();
        check(
            window.CurrentItem.Id == "first"
                && window.ArtistScreen.Releases.Count == 1
                && window.Tracks.Count == 1
                && window.ScrollTarget == 2,
            "go back from one artist to another"
        );
        window.NavigateBack();
        check(window.Page == Page.Album, "go back from the artist to the album");
        window.OnMouseDown(new(MouseButtons.XButton1, 1, 0, 0, 0));
        check(
            window.Page == Page.Playlist
                && window.CurrentItem.Id == "list"
                && window.Tracks.Count == 1
                && window.ScrollTarget == 7,
            "the side button of the mouse returns to the same row of the list"
        );
        window.NavigateBack();
        window.NavigateBack();
        check(window.Page == Page.Home && !window.CanGoBack, "the way back ends in Home");
        window.Navigate(Page.Queue);
        window.Navigate(Page.Queue);
        check(window.History.Count == 1, "opening the same page twice counts once");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestSleepTimer(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Player.CurrentTrack = new("spotify:track:a", "A", "Artist", 180000);
        window.Player.IsPlaying = true;
        window.Player.PositionUpdatedAt = NowMs;
        window.Player.SetSleepTimer(15);
        window.Player.CheckSleepTimer();
        check(window.Player.IsPlaying, "the sleep timer waits for its time");
        window.Player.SleepAt = NowMs - 1;
        window.Player.CheckSleepTimer();
        check(
            !window.Player.IsPlaying && window.Player.SleepMinutes == 0,
            "the sleep timer pauses once"
        );
        server.Reply("");
        Eventually(() => !window.Player.IsSendingCommand);
        window.Player.IsPlaying = true;
        window.Player.SetSleepTimer(Player.SleepAfterTrack);
        window.Player.CheckSleepTimer();
        bool waited = window.Player.IsPlaying;
        window.Player.PositionMs = 179500;
        window.Player.PositionUpdatedAt = NowMs;
        window.Player.CheckSleepTimer();
        check(
            waited && !window.Player.IsPlaying,
            "the sleep timer can wait for the end of the song"
        );
        server.Reply("");
        Eventually(() => !window.Player.IsSendingCommand);
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestMenus(Action<bool, string> check)
    {
        using var window = new MainWindow(true, testApi: new SpotifyClient(new SlowServer()));
        window.FillWithDemoMusic();
        window.ClientSize = new(1170, 758);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        window.Page = Page.Playlist;
        window.CurrentItem = window.Library.Playlists.Items[0];
        window.Tracks.AddRange(window._demoSongs);
        window.DrawWindow(graphics);
        MenuTarget row = window.FindMenuTarget(new(300, 460));
        check(
            row?.Track != null
                && window
                    .GetMenuActions(row)
                    .Select(entry => entry.Text)
                    .Contains(Translate("Go to artist")),
            "the right button offers actions for a song"
        );
        using (var menu = window.CreateMenu())
        {
            window.FillMenu(menu, window.GetMenuActions(row), GetMenuHeader(row));
            var kinds = menu.Items.Cast<ToolStripItem>().Select(item => item is ToolStripSeparator);
            check(
                menu.Items[0].Text == row.Track.Title
                    && !menu.Items[0].CanSelect
                    && !kinds.Last()
                    && !kinds.Zip(kinds.Skip(1)).Any(pair => pair.First && pair.Second),
                "the menu names its song and separates its groups once"
            );
        }
        MenuTarget player = window.FindMenuTarget(new(90, 715));
        check(player?.Track == window.Player.CurrentTrack, "the right button works on the player");
        check(window.FindMenuTarget(new(600, 30)) == null, "no menu over empty places");
        window.Page = Page.Home;
        window.DrawWindow(graphics);
        MenuTarget list = window.MenuTargets.Find(entry => entry.Target.Item != null).Target;
        check(
            window.GetMenuActions(list)[0].Text == Translate("Play"),
            "a playlist plays from its menu"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestVolumeWheel(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Output.PrefersLocalOutput = false;
        window.Player.Volume = 50;
        window.PlayerBar.VolumeArea = new(0, 0, 100, 40);
        for (int i = 0; i < 4; i++)
            window.OnMouseWheel(new(MouseButtons.None, 0, 10, 10, 120));
        check(
            window.Player.Volume == 70 && window.ScrollTarget == 0,
            "the wheel changes the volume"
        );
        check(
            Eventually(() => server.Requests.Count > 0)
                && server.Requests[0].Path.Contains("volume_percent=70"),
            "Spotify receives the final volume"
        );
        server.Reply("");
        Eventually(() => !window.Player.IsSendingCommand);
        check(server.Requests.Count == 1, "Spotify receives only one volume order");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private const string CableId = "{11111111-2222-3333-4444-555555555555}";

    private static void TestCable(Action<bool, string> check)
    {
        string path = $@"Software\AuraTests\{Guid.NewGuid():N}";
        using var devices = Registry.CurrentUser.CreateSubKey(path);
        RegistryKey Add(string direction, string id, string name, string maker)
        {
            using var device = devices.CreateSubKey(direction + @"\" + id);
            device.SetValue("DeviceState", 1);
            var properties = device.CreateSubKey("Properties");
            properties.SetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2", name);
            properties.SetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6", maker);
            return properties;
        }
        try
        {
            const string maker = "VB-Audio Virtual Cable";
            const string listen = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},1";
            Add("Render", "{speakers}", "Speakers", "Realtek(R) Audio").Dispose();
            Add("Render", "{wide}", "CABLE In 16 Ch", maker).Dispose();
            check(SystemEqualizer.FindCable(devices) == null, "other devices are not the cable");
            Add("Render", CableId, "CABLE Input", maker).Dispose();
            using var output = Add("Capture", "{output}", "CABLE Output", maker);
            output.SetValue(listen, new byte[] { 11, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 });
            var silent = SystemEqualizer.FindCable(devices);
            output.SetValue(listen, new byte[] { 11, 0, 0, 0, 1, 0, 0, 0, 255, 255, 0, 0 });
            var heard = SystemEqualizer.FindCable(devices);
            check(
                silent is { Id: CableId, IsHeard: false } && heard.IsHeard,
                "the cable is only used when Windows plays what enters it"
            );
            using var receiver = new SoloistReceiver(Path.GetTempPath(), "soloist.exe");
            bool hadDevice = receiver
                .CreateStartInfo(false)
                .ArgumentList.Contains("--audio-device");
            receiver.AudioDevice = heard.AudioDevice;
            receiver.InitialVolume = 55;
            check(
                receiver
                    .CreateStartInfo(false)
                    .ArgumentList.SkipWhile(value => value != "--initial-volume")
                    .ElementAtOrDefault(1) == "55",
                "Soloist starts with the last volume"
            );
            check(
                !hadDevice
                    && receiver
                        .CreateStartInfo(false)
                        .ArgumentList.SkipWhile(value => value != "--audio-device")
                        .ElementAtOrDefault(1)
                        == "{0.0.0.00000000}." + CableId,
                "Soloist plays into the cable only when asked"
            );
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path);
        }
    }

    private static void TestEqualizer(Action<bool, string> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"aura-eq-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        string mainFile = Path.Combine(folder, "config.txt");
        string ownFile = Path.Combine(folder, SystemEqualizer.FileName);
        try
        {
            File.WriteAllText(mainFile, "Preamp: -2 dB");
            SystemEqualizer.Apply(folder, CableId, null);
            check(!File.Exists(ownFile), "the equalizer touches nothing until it is used");
            int[] gains = [6, 5, 4, 2, 0, 0, 0, 0, 0, -3];
            SystemEqualizer.Apply(folder, CableId, gains);
            gains[0] = 7;
            SystemEqualizer.Apply(folder, CableId, gains);
            string text = File.ReadAllText(ownFile);
            check(
                text.Contains($"Device: {CableId}\r\nPreamp: -7 dB")
                    && text.EndsWith("Device: all\r\n")
                    && text.Contains("GraphicEQ: 31 7; 62 5;")
                    && text.Contains("16000 -3")
                    && File.ReadAllText(mainFile) == "Preamp: -2 dB\r\nInclude: aura.txt\r\n",
                "the equalizer only acts on the cable and keeps the user's own configuration"
            );
            SystemEqualizer.Apply(folder, CableId, null);
            check(
                !File.ReadAllText(ownFile).Contains("GraphicEQ"),
                "turning the equalizer off leaves the sound as it was"
            );
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        using var window = new MainWindow(true);
        window.ClientSize = new(1170, 758);
        window.Navigate(Page.Settings);
        window.SettingsScreen.Open(SettingsScreen.SettingsSection.Equalizer);
        window.SettingsScreen.EqualizerFolder = folder;
        window.SettingsScreen.InstalledCable = new(CableId, true);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        window.DrawWindow(graphics);
        var area = window.SettingsScreen.EqualizerArea;
        void Mouse(Action<MouseEventArgs> send, float y) =>
            send(new(MouseButtons.Left, 1, (int)area.X + 20, (int)y, 0));
        Mouse(window.OnMouseDown, area.Y + area.Height / 2);
        Mouse(window.OnMouseMove, area.Y - 40);
        Mouse(window.OnMouseUp, area.Y - 40);
        check(
            window.SettingsScreen.EqualizerGains[0] == SystemEqualizer.MaxGain
                && window.SettingsScreen.EqualizerGains[1] == 0
                && window.SettingsScreen.DraggedBand == -1,
            "dragging a band changes only that one and stops at its limit"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestPinnedIcon(Action<bool, string> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), $"aura-pins-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            string program = Environment.ProcessPath;
            string other = Path.Combine(Environment.SystemDirectory, "PING.EXE");
            string mine = Path.Combine(folder, "Aura.lnk");
            string stranger = Path.Combine(folder, "Aura other.lnk");
            string damaged = Path.Combine(folder, "Aura damaged.lnk");
            Shortcut.Create(mine, program);
            Shortcut.Create(stranger, other);
            File.WriteAllText(damaged, "");
            byte[] before = File.ReadAllBytes(stranger);
            string icon = Path.Combine(folder, "new.ico");
            WriteIcon(icon);
            string[] shortcuts = [damaged, stranger, mine];
            check(
                PinnedIcon.Renew(shortcuts, program, icon)
                    && !PinnedIcon.Renew(shortcuts, program, icon)
                    && File.ReadAllBytes(stranger).SequenceEqual(before),
                "a pinned Aura changes its icon once, and other programs keep theirs"
            );
            byte[] id = Encoding.Unicode.GetBytes("Aura.Player");
            check(
                File.ReadAllBytes(mine).AsSpan().IndexOf(id) >= 0,
                "it keeps the identifier that joins it with the window"
            );
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static void TestIconSizes(Action<bool, string> check)
    {
        TestPinnedIcon(check);
        string file = Path.Combine(Path.GetTempPath(), $"aura-{Guid.NewGuid():N}.ico");
        try
        {
            Artwork.WriteIcon(file);
            using var small = new Icon(file, 16, 16);
            using var large = new Icon(file, 48, 48);
            check(small.Width == 16 && large.Width == 48, "the icon has its own small sizes");
        }
        finally
        {
            File.Delete(file);
        }
    }
}
