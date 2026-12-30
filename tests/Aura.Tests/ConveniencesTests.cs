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
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Navigate(Page.Search);
        window._inputBox.Text = $"https://open.spotify.com/album/{id}";
        check(window._inputBox.Text == "", "a pasted link is not searched");
        server.Reply("""{"name":"Record","artists":[{"name":"Sail"}]}""");
        check(
            Eventually(() => window._page == Page.Album)
                && window._currentItem.Name == "Record"
                && server.Requests[0].Path == "/v1/albums/" + id,
            "a pasted link opens its page"
        );
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestHistory(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var list = new MediaItem("list", "List");
        window.Navigate(Page.Playlist, list);
        window._tracks.Add(window.CreateTestSong());
        window._scroll = 7;
        window.Navigate(Page.Album, new("album", "Album"));
        window.OpenArtist(new("first", "First"));
        window._tracks.Add(window.CreateTestSong());
        window._releases.Add(new("release", "Release"));
        window._scroll = 2;
        window.OpenArtist(new("second", "Second"));
        window.NavigateBack();
        check(
            window._currentItem.Id == "first"
                && window._releases.Count == 1
                && window._tracks.Count == 1
                && window._scroll == 2,
            "go back from one artist to another"
        );
        window.NavigateBack();
        check(window._page == Page.Album, "go back from the artist to the album");
        window.OnMouseDown(new(MouseButtons.XButton1, 1, 0, 0, 0));
        check(
            window._page == Page.Playlist
                && window._currentItem.Id == "list"
                && window._tracks.Count == 1
                && window._scroll == 7,
            "the side button of the mouse returns to the same row of the list"
        );
        window.NavigateBack();
        window.NavigateBack();
        check(window._page == Page.Home && !window.CanGoBack, "the way back ends in Home");
        window.Navigate(Page.Queue);
        window.Navigate(Page.Queue);
        check(window._history.Count == 1, "opening the same page twice counts once");
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestSleepTimer(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window._currentTrack = new("spotify:track:a", "A", "Artist", 180000);
        window._isPlaying = true;
        window._positionUpdatedAt = NowMs;
        window.SetSleepTimer(15);
        window.CheckSleepTimer();
        check(window._isPlaying, "the sleep timer waits for its time");
        window._sleepAt = NowMs - 1;
        window.CheckSleepTimer();
        check(!window._isPlaying && window._sleepMinutes == 0, "the sleep timer pauses once");
        server.Reply("");
        Eventually(() => !window._isSendingCommand);
        window._isPlaying = true;
        window.SetSleepTimer(SleepAfterTrack);
        window.CheckSleepTimer();
        bool waited = window._isPlaying;
        window._positionMs = 179500;
        window._positionUpdatedAt = NowMs;
        window.CheckSleepTimer();
        check(waited && !window._isPlaying, "the sleep timer can wait for the end of the song");
        server.Reply("");
        Eventually(() => !window._isSendingCommand);
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestMenus(Action<bool, string> check)
    {
        using var window = new MainWindow(true, testApi: new SpotifyClient(new SlowServer()));
        window.FillWithDemoMusic();
        window.ClientSize = new(1170, 758);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        window._page = Page.Playlist;
        window._currentItem = window._library.Playlists.Items[0];
        window._tracks.AddRange(window._demoSongs);
        window.DrawWindow(graphics);
        var row = window.FindMenuTarget(new(300, 460));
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
        var player = window.FindMenuTarget(new(90, 715));
        check(player?.Track == window._currentTrack, "the right button works on the player");
        check(window.FindMenuTarget(new(600, 30)) == null, "no menu over empty places");
        window._page = Page.Home;
        window.DrawWindow(graphics);
        var list = window._menuTargets.Find(entry => entry.Target.Item != null).Target;
        check(
            window.GetMenuActions(list)[0].Text == Translate("Play"),
            "a playlist plays from its menu"
        );
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestVolumeWheel(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window._prefersLocalOutput = false;
        window._volume = 50;
        window._volumeArea = new(0, 0, 100, 40);
        for (int i = 0; i < 4; i++)
            window.OnMouseWheel(new(MouseButtons.None, 0, 10, 10, 120));
        check(window._volume == 70 && window._scroll == 0, "the wheel changes the volume");
        check(
            Eventually(() => server.Requests.Count > 0)
                && server.Requests[0].Path.Contains("volume_percent=70"),
            "Spotify receives the final volume"
        );
        server.Reply("");
        Eventually(() => !window._isSendingCommand);
        check(server.Requests.Count == 1, "Spotify receives only one volume order");
        window.DisposeGraphics();
        window._streamTimer.Dispose();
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
        window.OpenSettings(SettingsSection.Equalizer);
        window._equalizerFolder = folder;
        window._cable = new(CableId, true);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        window.DrawWindow(graphics);
        var area = window._equalizerArea;
        void Mouse(Action<MouseEventArgs> send, float y) =>
            send(new(MouseButtons.Left, 1, (int)area.X + 20, (int)y, 0));
        Mouse(window.OnMouseDown, area.Y + area.Height / 2);
        Mouse(window.OnMouseMove, area.Y - 40);
        Mouse(window.OnMouseUp, area.Y - 40);
        check(
            window.EqualizerGains[0] == SystemEqualizer.MaxGain
                && window.EqualizerGains[1] == 0
                && window._draggedBand == -1,
            "dragging a band changes only that one and stops at its limit"
        );
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestIconSizes(Action<bool, string> check)
    {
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
