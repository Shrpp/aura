namespace Aura;

/// <summary>
/// Headphones that leave and return, with invented devices and a receiver that only takes notes.
/// </summary>
internal sealed partial class MainWindow
{
    private static void TestSmartPause(Action<bool, string> check, string dir)
    {
        check(
            SpeakerWatcher.IsPortable(3, "INTELAUDIO")
                && SpeakerWatcher.IsPortable(1, "USB")
                && SpeakerWatcher.IsPortable(1, "BTHENUM")
                && !SpeakerWatcher.IsPortable(1, "INTELAUDIO")
                && !SpeakerWatcher.IsPortable(9, "HDAUDIO"),
            "headphones, USB and Bluetooth can leave; the speakers and a screen do not count"
        );
        int notices = 0;
        using (var real = new SpeakerWatcher(() => notices++))
        {
            var current = real.ReadCurrent();
            check(
                current == null || current.Id != "" && !real.IsUnplugged(current.Id),
                "Windows tells which speakers it uses"
            );
        }

        string root = Path.GetFullPath(Path.Combine(dir, "smart-pause"));
        string portFile = Path.Combine(root, "data", "ws.port");
        Directory.CreateDirectory(Path.GetDirectoryName(portFile));
        using var soloist = new FakeSoloistServer
        {
            State = """{"type":"playback_state","status":"playing","is_active":true}""",
        };
        File.WriteAllText(portFile, soloist.Port.ToString());
        using var window = new MainWindow(
            true,
            testApi: new SpotifyClient(new LimitedServer { HidesReceiver = true }),
            testReceiver: new SoloistReceiver(root)
        );
        var player = window.Player;
        var output = window.Output;
        var song = CreateListSong("a", "Tide");
        var headphones = new Speaker("headphones", true);
        var speakers = new Speaker("speakers", false);
        HashSet<string> gone = [];
        int CountOrders(string order) =>
            soloist.Orders.Count(sent => sent.Contains($"\"{order}\""));
        void Look(Speaker current) => window.SmartPause.Look(current, gone.Contains);
        void Settle() => Eventually(() => !player.IsSendingCommand);
        // The music sounds through the headphones, which then leave.
        void Play(Speaker through)
        {
            gone.Clear();
            soloist.Orders.Clear();
            output.ReceiverRunning = output.PrefersLocalOutput = true;
            output.ReceiverDeviceId = "pc";
            output.Name = SoloistReceiver.DeviceName;
            player.SetPlaybackState(song, 5000, true);
            window.SmartPause.Start(through);
        }
        void Leave()
        {
            gone.Add("headphones");
            Look(speakers);
            Settle();
        }

        Play(headphones);
        gone.Add("headphones");
        // Windows tells it three times, and at first it still names the old device.
        Look(headphones);
        Look(speakers);
        Look(speakers);
        check(
            Eventually(() => CountOrders("pause") == 1) && !player.IsPlaying,
            "the music stops once when the headphones leave"
        );
        Settle();
        check(window.Notices.Text == "Headphones disconnected. Music paused.", "and Aura says why");
        gone.Clear();
        Look(headphones);
        Settle();
        check(!player.IsPlaying, "it does not continue by itself unless the user wants it");

        window.Settings.ResumesOnReconnect = true;
        Play(headphones);
        Leave();
        gone.Clear();
        Look(headphones);
        check(
            Eventually(() => player.IsPlaying && !player.IsSendingCommand),
            "with the option, the music continues when they return"
        );

        Play(headphones);
        Look(speakers);
        Settle();
        check(
            player.IsPlaying && CountOrders("pause") == 0,
            "choosing other speakers in Windows does not pause"
        );
        Play(speakers);
        gone.Add("speakers");
        Look(headphones);
        Settle();
        check(player.IsPlaying, "the sound of a screen that turns off does not pause");

        Play(headphones);
        output.Name = "Phone";
        Leave();
        check(player.IsPlaying && CountOrders("pause") == 0, "music on another device goes on");

        Play(headphones);
        player.IsPlaying = false;
        Leave();
        gone.Clear();
        Look(headphones);
        Settle();
        check(!player.IsPlaying, "what the user paused stays paused");

        Play(headphones);
        Leave();
        Pump(player.TogglePlaybackAsync());
        Pump(player.TogglePlaybackAsync());
        gone.Clear();
        Look(headphones);
        Settle();
        check(!player.IsPlaying, "also if the user played it through the speakers meanwhile");

        window.Settings.PausesOnUnplug = false;
        Play(headphones);
        Leave();
        check(player.IsPlaying && CountOrders("pause") == 0, "the option turns it off");
        window.Settings.PausesOnUnplug = true;

        window.SettingsScreen.Section = SettingsScreen.SettingsSection.Playback;
        window.Navigate(Page.Settings);
        SaveReportSnapshot(window, dir, "smart-pause-settings", new(1170, 900));
    }
}
