namespace Aura;

/// <summary>
/// The guide and the settings in a few seconds, to look at them while they are designed. The suite
/// saves many more pictures, but takes a minute.
/// </summary>
internal sealed partial class MainWindow
{
    internal static void SaveQuickPictures(string folder, string language, bool isLight)
    {
        Directory.CreateDirectory(folder);
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(new FakeSpotifyServer(), EarlierScopes)
        );
        DemoCovers.AddTo(window.CoverStore.Pictures);
        window.ChangeSetting(() =>
        {
            window.Settings.Language = language;
            window.Settings.Theme = isLight ? Theme.Light : Theme.Dark;
        });
        void Save(string name, int width = 1170, int height = 758)
        {
            window.ClientSize = new(width, height);
            using var image = new Bitmap(width, height);
            using (var graphics = Graphics.FromImage(image))
                window.DrawWindow(graphics);
            image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        }
        window.FillWithDemoMusic();
        window.SettingsScreen.CoverBytes = 15_300_000;
        window.SettingsScreen.EqualizerFolder = "demo";
        window.SettingsScreen.InstalledCable = new("demo", true);
        window.Settings.FadeSeconds = 4;
        window.Page = Page.Home;
        Save("home");
        Save("home-tall", 1170, 1500);
        window.Page = Page.Playlists;
        window.Settings.UsesCollectionGrid = true;
        Save("collection-grid");
        window.Settings.UsesCollectionGrid = false;
        Save("collection-list");
        SaveLikedPage(window, Save);
        window.Page = Page.Settings;
        foreach (var section in Enum.GetValues<SettingsScreen.SettingsSection>())
        {
            window.SettingsScreen.Open(section);
            Save("settings-" + section, 1170, 1000);
            Save("settings-" + section + "-compact", 880, 610);
        }
        window.Settings.IsGuidePending = true;
        window.GuideScreen.OfferWelcome();
        SaveGuideScenes(window, (name, width, height) => Save("guide-" + name, width, height));
    }

    /// <summary>While the list is being read, and whole.</summary>
    private static void SaveLikedPage(MainWindow window, Action<string, int, int> save)
    {
        window.Page = Page.Liked;
        window.Tracks.AddRange(window._demoSongs);
        window.TrackListScreen.TrackTotal = 72;
        window.HasMoreTracks = true;
        window.LikedReader.IsRunning = true;
        save("liked-reading", 1170, 758);
        save("liked-reading-compact", 880, 610);
        window.HasMoreTracks = window.LikedReader.IsRunning = false;
        var playing = window.Player.CurrentTrack;
        window.Player.CurrentTrack = null;
        save("liked-whole", 1170, 758);
        window.Player.CurrentTrack = playing;
        window.Tracks.Clear();
        window.Page = Page.NowPlaying;
        window.NowPlayingScreen.SongLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        window.NowPlayingScreen.SongLyrics.TrackId = playing.Id;
        save("lyrics-clouds", 1170, 758);
    }

    /// <summary>Each scene of each step, at the moment that shows the most.</summary>
    private static void SaveGuideScenes(MainWindow window, Action<string, int, int> save)
    {
        var guide = window.GuideScreen;
        foreach (var step in Enum.GetValues<GuideScreen.GuideStep>())
        {
            guide.Step = step;
            int scenes = step switch
            {
                GuideScreen.GuideStep.Account => 4,
                GuideScreen.GuideStep.Key => 2,
                GuideScreen.GuideStep.Connect => 3,
                _ => 1,
            };
            for (int scene = 0; scene < scenes; scene++)
            {
                guide.StoppedPicture = (scene, .7f);
                save($"{step}-{scene}", 1170, 758);
            }
            save(step + "-compact", 880, 610);
        }
        guide.Step = GuideScreen.GuideStep.Connect;
        guide.IsLinkingFromPhone = true;
        guide.StoppedPicture = (2, .7f);
        save("Connect-phone", 1170, 758);
        guide.IsLinkingFromPhone = false;
        guide.StoppedPicture = null;
    }
}
