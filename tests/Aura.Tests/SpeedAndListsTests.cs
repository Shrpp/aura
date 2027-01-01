using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>Answers when the test says so, to see what the interface shows meanwhile.</summary>
    private sealed class SlowServer : HttpMessageHandler
    {
        internal readonly List<(string Path, string Body)> Requests = [];
        internal TaskCompletionSource<(HttpStatusCode Status, string Body)> Answer = new();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string body =
                request.Content == null ? "" : request.Content.ReadAsStringAsync(default).Result;
            Requests.Add((request.RequestUri.PathAndQuery, body));
            var (status, text) = await Answer.Task;
            return new(status) { Content = new StringContent(text) };
        }

        internal void Reply(string text, HttpStatusCode status = HttpStatusCode.OK)
        {
            var pending = Answer;
            Answer = new();
            pending.SetResult((status, text));
        }
    }

    /// <summary>Answers arrive through another thread, so their effect takes a moment.</summary>
    private static bool Eventually(Func<bool> condition)
    {
        for (int i = 0; i < 400 && !condition(); i++)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
        return condition();
    }

    private void TestSpeedAndLists(Action<bool, string> check)
    {
        TestImmediateControls(check);
        TestRememberedLists(check);
        TestSpotifyLists(check);
    }

    /// <summary>Where the dot is in the bar of the player, at a moment of its trip.</summary>
    private static int FindLoadingDot(MainWindow window, int elapsedMs)
    {
        using var picture = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(picture);
        window.Motion.IsEnabled = true;
        window._loadingStartedAt = NowMs - elapsedMs;
        window.DrawWindow(graphics);
        window.Motion.IsEnabled = false;
        int row = (int)(window.PlayerTop + PlayerHeight / 2 + 1 + 13 + 2);
        return Enumerable
            .Range(80, 130)
            .FirstOrDefault(x => picture.GetPixel(x, row).GetBrightness() > .6f);
    }

    private static void TestImmediateControls(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Player.CurrentTrack = new("spotify:track:a", "A", "Artist", 180000);
        window.Player.IsPlaying = true;
        window.Player.Volume = 40;
        window.RunAndReport(window.Player.TogglePlaybackAsync);
        check(!window.Player.IsPlaying, "pause shows before Spotify answers");
        server.Reply("", HttpStatusCode.InternalServerError);
        check(Eventually(() => window.Player.IsPlaying), "a rejected pause goes back to playing");
        Eventually(() => !window.Player.IsSendingCommand);
        window.RunAndReport(() => window.Player.SetVolumeAsync(75));
        check(window.Player.Volume == 75, "volume shows before Spotify answers");
        server.Reply("", HttpStatusCode.InternalServerError);
        check(Eventually(() => window.Player.Volume == 40), "a rejected volume goes back");
        Eventually(() => !window.Player.IsSendingCommand);
        window.RunAndReport(() => window.Player.SeekAsync(90000));
        check(
            window.Player.ProgressMs is >= 90000 and < 95000,
            "seeking shows before Spotify answers"
        );
        server.Reply("");
        Eventually(() => !window.Player.IsSendingCommand);

        window.Page = Page.Liked;
        window.ScrollLimit = 50;
        void Scroll(int delta) => window.OnMouseWheel(new(MouseButtons.None, 0, 0, 0, delta));
        Scroll(-120);
        check(window.ScrollTarget == 3, "one wheel notch moves three rows");
        for (int i = 0; i < 8; i++)
            Scroll(-10);
        check(window.ScrollTarget == 5, "small touchpad movements add up");
        Scroll(30);
        Scroll(10);
        check(window.ScrollTarget == 4, "turning back starts from zero");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestRememberedLists(Action<bool, string> check)
    {
        const string twoTracks =
            """{"total":2,"items":[{"item":{"uri":"spotify:track:1","name":"One"}},{"item":{"uri":"spotify:track:2","name":"Two"}}]}""";
        const string newTrack =
            """{"total":3,"items":[{"item":{"uri":"spotify:track:3","name":"Three"}},{"item":{"uri":"spotify:track:1","name":"One"}},{"item":{"uri":"spotify:track:2","name":"Two"}}]}""";
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var list = new MediaItem("list", "List");
        window.Navigate(Page.Playlist, list);
        server.Reply(twoTracks);
        Eventually(() => window.Tracks.Count == 2);
        window.Navigate(Page.Queue);
        server.Requests.Clear();
        window.Navigate(Page.Playlist, list);
        check(
            window.Tracks.Count == 2 && !window.IsLoadingTracks && server.Requests.Count == 0,
            "a list already seen opens at once"
        );
        window.Navigate(Page.Queue);
        window.TrackListScreen.TrackLists["Playlist:list"] = window.TrackListScreen.TrackLists[
            "Playlist:list"
        ] with
        {
            ReadAt = NowMs - TrackListScreen.TrackListFreshMs - 1,
        };
        server.Requests.Clear();
        window.Navigate(Page.Playlist, list);
        bool wasShown = window.Tracks.Count == 2;
        server.Reply(newTrack);
        check(
            wasShown
                && Eventually(() => window.Tracks.Count == 3 && window.Tracks[0].Title == "Three"),
            "an older list shows at once and then updates"
        );
        window.HomeScreen.Reset();
        check(window.TrackListScreen.TrackLists.Count == 0, "signing out forgets the lists");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestSpotifyLists(Action<bool, string> check)
    {
        var all = SpotifyLists.Groups.SelectMany(group => group.Items).ToArray();
        check(
            all.All(item => IsValidId(item.Id) && SpotifyLists.IsOwnedBySpotify(item.Id))
                && all.Select(item => item.Id).Distinct().Count() == all.Length,
            "Spotify's playlists have valid and different identifiers"
        );
        check(
            all.All(item => item.Info == "Spotify" || SpanishTexts.All.ContainsKey(item.Info))
                && SpotifyLists.Groups.All(group => SpanishTexts.All.ContainsKey(group.Name)),
            "Spotify's playlists have a Spanish description"
        );
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Output.PrefersLocalOutput = false;
        window.Player.CurrentTrack = new("spotify:track:a", "A", "Artist", 180000);
        var chart = SpotifyLists.Featured[0];
        window.Navigate(Page.Playlist, chart);
        check(
            window.TrackListScreen.IsBlocked && server.Requests.Count == 0,
            "tracks that Spotify does not share are not requested"
        );
        window.RunAndReport(() => window.TrackListScreen.PlayWholeListAsync(chart, Page.Playlist));
        check(window.Player.IsWaitingForTrack, "the player shows that the playlist is starting");
        window.ClientSize = new(1170, 758);
        float early = FindLoadingDot(window, 200);
        float late = FindLoadingDot(window, 800);
        float returning = FindLoadingDot(window, 2000);
        check(
            early > 0 && late > early + 20 && returning < late - 20,
            "a dot goes and comes back while the playlist starts"
        );
        server.Reply("");
        Eventually(() => window.Player.Source != null);
        var (path, body) = server.Requests[0];
        check(
            path.StartsWith("/v1/me/player/play")
                && body == $$"""{"context_uri":"spotify:playlist:{{chart.Id}}"}"""
                && window.TrackListScreen.IsPlayingThisList,
            "a Spotify playlist plays whole"
        );
        var queue = JsonNode.Parse(
            """
            {"upcoming":[
              {"source":"queue","item":{"uri":"spotify:track:1","decorations":{"identity":{"name":"1"}}}},
              {"source":"context","item":{"uri":"spotify:track:2","decorations":{"identity":{"name":"2"}}}},
              {"source":"autoplay","item":{"uri":"spotify:track:3","decorations":{"identity":{"name":"3"}}}}
            ]}
            """
        );
        var next = SoloistReceiver.GetUpcoming(queue, "context");
        check(next.Count == 1 && next[0].Title == "2", "read only the tracks of the playlist");
        window.Player.CurrentTrack = window.CreateTestSong();
        window.TrackListScreen.AddRevealedTracks(window.Player.Source, chart, next);
        check(
            window.Tracks.Count == 2 && window.Player.Source.Items.Count == 2,
            "the tracks appear once the playlist sounds"
        );
        List<Song> all50 = Enumerable
            .Range(0, 50)
            .Select(number => new Song("spotify:track:n" + number, "N" + number, "Artist", 180000))
            .ToList();
        List<Song> After(int index, int count) => all50.Skip(index + 1).Take(count).ToList();
        window.TrackListScreen.TrackLists.Clear();
        PlaybackSource source = window.Player.Source = new(
            chart.Name,
            "spotify:playlist:" + chart.Id,
            []
        );
        window.Player.CurrentTrack = all50[0];
        window.Player.QueueOwnerId = all50[0].Id;
        window.Player.Upcoming.Clear();
        window.Player.Upcoming.AddRange(After(0, 3));
        window.TrackListScreen.AddRevealedTracks(source, chart, After(0, 3));
        bool startedShort = window.Tracks.Count == 4;
        window.TrackListScreen.AddRevealedTracks(source, chart, After(0, 49));
        check(
            startedShort
                && window.Tracks.SequenceEqual(all50)
                && window.Player.Upcoming.Count == 49,
            "a playlist that starts with four tracks grows to all of them, and so does its queue"
        );
        window.TrackListScreen.AddRevealedTracks(source, chart, After(0, 3));
        check(window.Tracks.Count == 50, "a short answer never replaces the whole playlist");
        window.Player.CurrentTrack = all50[2];
        window.TrackListScreen.AddRevealedTracks(source, chart, After(2, 47));
        check(window.Tracks.SequenceEqual(all50), "skipping while it loads loses no tracks");

        // Another start of Aura: nothing in memory, and the list from this PC.
        window.Navigate(Page.Queue);
        window.TrackListScreen.TrackLists.Clear();
        window.Navigate(Page.Playlist, chart);
        check(
            window.Tracks.SequenceEqual(all50)
                && window.TrackListScreen.DescribeList().EndsWith(Translate("Updated today")),
            "a Spotify playlist played before opens with its songs and their date"
        );
        window.Player.CurrentTrack = all50[1];
        source = window.Player.Source = new(chart.Name, source.ContextUri, []);
        window.TrackListScreen.AddRevealedTracks(source, chart, After(1, 3));
        bool keptOld = window.Tracks.Count == 50;
        window.TrackListScreen.AddRevealedTracks(source, chart, After(1, 48));
        window.TrackListScreen.AddRevealedTracks(source, chart, After(1, 48), isLastAnswer: true);
        check(
            keptOld
                && window.Tracks.SequenceEqual(all50.Skip(1))
                && TrackListScreen.ReadSavedChart(chart.Id).Tracks.Count == 49,
            "a chart that changed is updated, on screen and on this PC, once it is whole"
        );
        source = window.Player.Source = new(chart.Name, source.ContextUri, []);
        window.TrackListScreen.AddRevealedTracks(source, chart, After(1, 3), isLastAnswer: true);
        check(window.Tracks.Count == 49, "a partial answer does not replace the saved list");
        check(
            TrackListScreen.DescribeReadOn(new(2026, 12, 29, 23, 0, 0), new(2026, 12, 30))
                == Translate("Updated yesterday"),
            "the date of a saved list counts days, not hours"
        );
        TrackListScreen.ForgetSavedCharts();
        check(
            TrackListScreen.ReadSavedChart(chart.Id) == null,
            "signing out forgets the saved charts"
        );
        source.Items.Clear();
        source.Items.AddRange(all50);
        window.Player.CurrentTrack = all50[2];

        server.Requests.Clear();
        window.Player.Upcoming.Clear();
        window.RunAndReport(() => window.Player.ReadQueueAsync(false));
        string Row(Song track) => $$"""{"uri":"{{track.Id}}","name":"{{track.Title}}"}""";
        server.Reply(
            $$"""{"currently_playing":{{Row(all50[2])}},"queue":[{{string.Join(
                ",",
                After(2, 4).Select(Row)
            )}}]}"""
        );
        check(
            Eventually(() => window.Player.Upcoming.Count == 47),
            "the queue of a playlist does not stay at the four tracks of Spotify's first answer"
        );
        List<Song> foreign = [all50[9], all50[4]];
        window.Player.CompleteQueue(all50[2].Id, foreign);
        check(foreign.Count == 2, "a queue in another order is shown as Spotify gives it");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private Song CreateTestSong() => new("spotify:track:1", "1", "Artist", 180000);
}
