using System.Media;

namespace Aura;

internal sealed partial class MainWindow
{
    private static void TestFadeAndCredits(Action<bool, string> check, string dir)
    {
        TestTrackFade(check);
        TestProcessVolume(check);
        TestSoundCheck(check, dir);
        TestCredits(check, dir);
    }

    private static void TestTrackFade(Action<bool, string> check)
    {
        const int duration = 200_000;
        const int length = 4000;
        const int step = 40;
        var fade = new TrackFade();
        long now = 1_000_000;
        // The window learns about the next song 1.2 seconds late.
        const int delay = 1200;
        float atMiddle = 0;
        float atEnd = 1;
        float beforeNews = 0;
        float largestStep = 0;
        float previous = 1;
        for (int t = duration - 10_000; t < duration + 6000; t += step, now += step)
        {
            bool isKnown = t >= duration + delay;
            float level = fade.Update(
                isKnown ? "b" : "a",
                isKnown ? t - duration : t,
                duration,
                length,
                now
            );
            largestStep = Math.Max(largestStep, Math.Abs(level - previous));
            previous = level;
            if (t == duration - 6000)
                atMiddle = level;
            if (t == duration)
                atEnd = level;
            if (t == duration + delay - step)
                beforeNews = level;
        }
        check(
            atMiddle == 1 && atEnd < .02f && beforeNews is > .25f and < .33f && previous == 1,
            "a song fades out, and the next one rises before Aura knows its name"
        );
        check(largestStep < .03f, "the volume never jumps when the song changes");

        fade.Update("c", 0, duration, length, now);
        check(fade.Level == 1, "a song chosen by hand starts at full volume");
        fade.Update("c", duration - 2000, duration, length, now + step);
        float firstStep = fade.Level;
        for (int i = 2; i < 12; i++)
            fade.Update("c", duration - 2000, duration, length, now + step * i);
        check(
            firstStep > .9f && Math.Abs(fade.Level - .5f) < .01f,
            "seeking to the end lowers the volume little by little"
        );
        for (int i = 12; i < 60; i++)
            fade.Update("c", duration - 2000, duration, 0, now + step * i);
        check(fade.Level == 1, "without a fade the volume stays full");
    }

    /// <summary>Uses a silent sound of this program, never the one of Soloist.</summary>
    private static void TestProcessVolume(Action<bool, string> check)
    {
        using var silence = new MemoryStream();
        using (var writer = new BinaryWriter(silence, Encoding.ASCII, true))
        {
            const int rate = 44100;
            const int bytes = rate * 4 * 5;
            writer.Write("RIFF"u8);
            writer.Write(36 + bytes);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)2);
            writer.Write(rate);
            writer.Write(rate * 4);
            writer.Write((short)4);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(bytes);
            writer.Write(new byte[bytes]);
        }
        silence.Position = 0;
        using var player = new SoundPlayer(silence);
        int self = Environment.ProcessId;
        float? changed = null;
        float? restored = null;
        bool isQuiet = false;
        bool isUnmuted = false;
        bool isSet = false;
        try
        {
            player.Play();
            Task.Run(() =>
                {
                    var volume = new ProcessVolume();
                    for (int i = 0; i < 40 && !isSet; i++)
                    {
                        isSet = volume.TrySet(self, .3f);
                        if (!isSet)
                            Thread.Sleep(50);
                    }
                    changed = ProcessVolume.Read(self);
                    volume.TrySet(self, 1);
                    restored = ProcessVolume.Read(self);
                    var before = ProcessVolume.Listen(self);
                    isQuiet = !before.IsMuted && !before.IsHeard;
                    ProcessVolume.SetMuted(self, true);
                    bool wasMuted = SoundCheck.Look(self) == SoundProblem.Muted;
                    ProcessVolume.SetMuted(self, false);
                    isUnmuted = wasMuted && !ProcessVolume.Listen(self).IsMuted;
                })
                .Wait();
        }
        finally
        {
            player.Stop();
        }
        check(
            isSet && Math.Abs((changed ?? 0) - .3f) < .01f && restored == 1,
            "Windows changes the volume of one program and gives it back"
        );
        check(isQuiet && isUnmuted, "Aura notices a program muted in the mixer and unmutes it");
    }

    /// <summary>The problems are simulated. Only the silence is played for real.</summary>
    private static void TestSoundCheck(Action<bool, string> check, string dir)
    {
        check(
            Task.Run(SoundCheck.CanPlay).Result,
            "a moment of silence shows that the sound card works"
        );
        using var form = new MainWindow(true);
        form.SoloistScreen.NoteSoundLook(SoundProblem.Broken);
        check(form.Notices.Current == null, "one failed look is not a problem yet");
        form.SoloistScreen.NoteSoundLook(SoundProblem.Broken);
        check(
            form.Notices.Current is { IsError: true, Action: not null }
                && form.SoloistScreen.SoundProblem == SoundProblem.Broken,
            "a sound card that fails twice is explained"
        );
        form.Notices.Current = null;
        form.SoloistScreen.NoteSoundLook(SoundProblem.Broken);
        check(form.Notices.Current == null, "the same problem is told once");
        form.SoloistScreen.NoteSoundLook(SoundProblem.None);
        check(
            form.SoloistScreen.SoundProblem == SoundProblem.None,
            "the notice ends when the sound returns"
        );
        form.SoloistScreen.NoteSoundLook(SoundProblem.Muted);
        form.SoloistScreen.NoteSoundLook(SoundProblem.Muted);
        check(
            form.Notices.Current?.ActionLabel == Translate("Unmute"),
            "a muted Soloist can be unmuted from the notice"
        );
        form.FillWithDemoMusic();
        form.Motion.IsEnabled = false;
        foreach (var problem in new[] { SoundProblem.Broken, SoundProblem.Muted })
        {
            form.SoloistScreen.ReportSound(SoundProblem.None);
            form.SoloistScreen.ReportSound(problem);
            form.ClientSize = new(880, 610);
            using var image = new Bitmap(880, 610);
            using (var graphics = Graphics.FromImage(image))
                form.DrawWindow(graphics);
            image.Save(Path.Combine(dir, $"sound-{problem}.png"), ImageFormat.Png);
        }
        form.DisposeGraphics();
    }

    private static void TestCredits(Action<bool, string> check, string dir)
    {
        const string album = """
            {"release_date":"2024-03-08","label":"North Label","copyrights":[
            {"type":"C","text":"(C) 2024 North Label"},{"type":"P","text":"℗ 2024 April Moon, under exclusive licence to North Label and its affiliates worldwide"}],
            "tracks":{"items":[{"id":"other","name":"Other","artists":[{"id":"z","name":"Nobody"}]},
            {"id":"0000000000000000000abc","name":"River","artists":[
            {"id":"1111111111111111111111","name":"April Moon"},{"id":"2222222222222222222222","name":"North Coast"}]}]}}
            """;
        var song = new Song(
            "spotify:track:0000000000000000000abc",
            "River",
            "April Moon, North Coast",
            200_000,
            DemoCovers.GetUrl(1),
            "Easy running",
            "3333333333333333333333",
            Isrc: "ES1232400001",
            Year: 2024
        );
        var parsed = SongCredits.Parse(JsonNode.Parse(album), song);
        check(
            string.Join("|", parsed.Artists.Select(artist => artist.Name))
                == "April Moon|North Coast"
                && parsed.Copyright == "2024 North Label"
                && parsed.Recording.StartsWith("2024 April Moon"),
            "the credits belong to the song and do not repeat the symbols"
        );
        var spanish = CultureInfo.GetCultureInfo("es-ES");
        check(
            SongCredits.FormatDate("1987", spanish) == "1987"
                && SongCredits.FormatDate("1987-05", spanish).Contains("mayo")
                && SongCredits.FormatDate("2024-03-08", spanish).StartsWith("8 mar"),
            "credits show as much of the date as Spotify knows"
        );

        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.FillWithDemoMusic();
        window.Page = Page.NowPlaying;
        void Save(string name, int width, int height)
        {
            window.ClientSize = new(width, height);
            using var image = new Bitmap(width, height);
            using (var graphics = Graphics.FromImage(image))
                window.DrawWindow(graphics);
            image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
        }
        window.CreditsPanel.CreditedSong = song;
        window.ToggleOverlay(Overlay.Credits);
        Save("credits-waiting", 1170, 758);
        var loading = window.CreditsPanel.LoadCreditsAsync(song);
        server.Reply(album);
        Eventually(() => loading.IsCompleted);
        check(
            window.CreditsPanel.Credits.ContainsKey(song.Id)
                && !window.CreditsPanel.IsLoadingCredits
                && server.Requests.Count == 1
                && window.CreditsPanel.GetCreditRows(song).Count == 8,
            "one request brings every credit"
        );
        Save("credits", 1170, 758);
        Save("credits-compact", 880, 610);
        window.CloseOverlay();
        window.Settings.FadeSeconds = 4;
        window.Page = Page.Settings;
        window.SettingsScreen.Open(SettingsScreen.SettingsSection.Playback);
        Save("fade-settings", 1170, 758);
        window.DisposeGraphics();
    }
}
