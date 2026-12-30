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

    private static void TestImmediateControls(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window._currentTrack = new("spotify:track:a", "A", "Artist", 180000);
        window._isPlaying = true;
        window._volume = 40;
        window.RunAndReport(window.TogglePlaybackAsync);
        check(!window._isPlaying, "pause shows before Spotify answers");
        server.Reply("", HttpStatusCode.InternalServerError);
        check(Eventually(() => window._isPlaying), "a rejected pause goes back to playing");
        Eventually(() => !window._isSendingCommand);
        window.RunAndReport(() => window.SetVolumeAsync(75));
        check(window._volume == 75, "volume shows before Spotify answers");
        server.Reply("", HttpStatusCode.InternalServerError);
        check(Eventually(() => window._volume == 40), "a rejected volume goes back");
        Eventually(() => !window._isSendingCommand);
        window.RunAndReport(() => window.SeekAsync(90000));
        check(window.ProgressMs is >= 90000 and < 95000, "seeking shows before Spotify answers");
        server.Reply("");
        Eventually(() => !window._isSendingCommand);

        window._page = Page.Liked;
        window._scrollLimit = 50;
        void Scroll(int delta) => window.OnMouseWheel(new(MouseButtons.None, 0, 0, 0, delta));
        Scroll(-120);
        check(window._scroll == 3, "one wheel notch moves three rows");
        for (int i = 0; i < 8; i++)
            Scroll(-10);
        check(window._scroll == 5, "small touchpad movements add up");
        Scroll(30);
        Scroll(10);
        check(window._scroll == 4, "turning back starts from zero");
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestRememberedLists(Action<bool, string> check)
    {
        const string twoTracks =
            """{"total":2,"items":[{"item":{"uri":"spotify:track:1","name":"One"}},{"item":{"uri":"spotify:track:2","name":"Two"}}]}""";
        const string newTrack =
            """{"total":3,"items":[{"item":{"uri":"spotify:track:3","name":"Three"}},{"item":{"uri":"spotify:track:1","name":"One"}},{"item":{"uri":"spotify:track:2","name":"Two"}}]}""";
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var list = new MediaItem("list", "List");
        window.Navigate(Page.Playlist, list);
        server.Reply(twoTracks);
        Eventually(() => window._tracks.Count == 2);
        window.Navigate(Page.Queue);
        server.Requests.Clear();
        window.Navigate(Page.Playlist, list);
        check(
            window._tracks.Count == 2 && !window._isLoadingTracks && server.Requests.Count == 0,
            "a list already seen opens at once"
        );
        window.Navigate(Page.Queue);
        window._trackLists["Playlist:list"] = window._trackLists["Playlist:list"] with
        {
            ReadAt = NowMs - TrackListFreshMs - 1,
        };
        server.Requests.Clear();
        window.Navigate(Page.Playlist, list);
        bool wasShown = window._tracks.Count == 2;
        server.Reply(newTrack);
        check(
            wasShown
                && Eventually(() =>
                    window._tracks.Count == 3 && window._tracks[0].Title == "Three"
                ),
            "an older list shows at once and then updates"
        );
        window.ResetHome();
        check(window._trackLists.Count == 0, "signing out forgets the lists");
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private static void TestSpotifyLists(Action<bool, string> check)
    {
        var all = SpotifyLists.Featured.Concat(SpotifyLists.Countries).ToArray();
        check(
            all.All(item => IsValidId(item.Id) && SpotifyLists.IsOwnedBySpotify(item.Id))
                && all.Select(item => item.Id).Distinct().Count() == all.Length,
            "Spotify's playlists have valid and different identifiers"
        );
        check(
            all.All(item => SpanishTexts.All.ContainsKey(item.Info)),
            "Spotify's playlists have a Spanish description"
        );
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window._prefersLocalOutput = false;
        window._currentTrack = new("spotify:track:a", "A", "Artist", 180000);
        var chart = SpotifyLists.Featured[0];
        window.Navigate(Page.Playlist, chart);
        check(
            window._isPlaylistBlocked && server.Requests.Count == 0,
            "tracks that Spotify does not share are not requested"
        );
        window.RunAndReport(() => window.PlayWholeListAsync(chart, Page.Playlist));
        check(window.IsWaitingForTrack, "the player shows that the playlist is starting");
        server.Reply("");
        Eventually(() => window._playbackSource != null);
        var (path, body) = server.Requests[0];
        check(
            path.StartsWith("/v1/me/player/play")
                && body == $$"""{"context_uri":"spotify:playlist:{{chart.Id}}"}"""
                && window.IsPlayingThisList,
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
        window._currentTrack = window.CreateTestSong();
        window.AddRevealedTracks(window._playbackSource, chart, next);
        check(
            window._tracks.Count == 2 && window._playbackSource.Items.Count == 2,
            "the tracks appear once the playlist sounds"
        );
        List<Song> all50 = Enumerable
            .Range(0, 50)
            .Select(number => new Song("spotify:track:n" + number, "N" + number, "Artist", 180000))
            .ToList();
        List<Song> After(int index, int count) => all50.Skip(index + 1).Take(count).ToList();
        window._trackLists.Clear();
        var source = window._playbackSource = new(chart.Name, "spotify:playlist:" + chart.Id, []);
        window._currentTrack = all50[0];
        window._queueOwnerId = all50[0].Id;
        window._upcoming.Clear();
        window._upcoming.AddRange(After(0, 3));
        window.AddRevealedTracks(source, chart, After(0, 3));
        bool startedShort = window._tracks.Count == 4;
        window.AddRevealedTracks(source, chart, After(0, 49));
        check(
            startedShort && window._tracks.SequenceEqual(all50) && window._upcoming.Count == 49,
            "a playlist that starts with four tracks grows to all of them, and so does its queue"
        );
        window.AddRevealedTracks(source, chart, After(0, 3));
        check(window._tracks.Count == 50, "a short answer never replaces the whole playlist");
        window._currentTrack = all50[2];
        window.AddRevealedTracks(source, chart, After(2, 47));
        check(window._tracks.SequenceEqual(all50), "skipping while it loads loses no tracks");

        // Another start of Aura: nothing in memory, and the list from this PC.
        window.Navigate(Page.Queue);
        window._trackLists.Clear();
        window.Navigate(Page.Playlist, chart);
        check(
            window._tracks.SequenceEqual(all50)
                && window.DescribeList().EndsWith(Translate("Updated today")),
            "a Spotify playlist played before opens with its songs and their date"
        );
        window._currentTrack = all50[1];
        source = window._playbackSource = new(chart.Name, source.ContextUri, []);
        window.AddRevealedTracks(source, chart, After(1, 3));
        bool keptOld = window._tracks.Count == 50;
        window.AddRevealedTracks(source, chart, After(1, 48));
        window.AddRevealedTracks(source, chart, After(1, 48), isLastAnswer: true);
        check(
            keptOld
                && window._tracks.SequenceEqual(all50.Skip(1))
                && ReadSavedChart(chart.Id).Tracks.Count == 49,
            "a chart that changed is updated, on screen and on this PC, once it is whole"
        );
        source = window._playbackSource = new(chart.Name, source.ContextUri, []);
        window.AddRevealedTracks(source, chart, After(1, 3), isLastAnswer: true);
        check(window._tracks.Count == 49, "a partial answer does not replace the saved list");
        check(
            DescribeReadOn(new(2026, 12, 29, 23, 0, 0), new(2026, 12, 30))
                == Translate("Updated yesterday"),
            "the date of a saved list counts days, not hours"
        );
        ForgetSavedCharts();
        check(ReadSavedChart(chart.Id) == null, "signing out forgets the saved charts");
        source.Items.Clear();
        source.Items.AddRange(all50);
        window._currentTrack = all50[2];

        server.Requests.Clear();
        window._upcoming.Clear();
        window.RunAndReport(() => window.ReadQueueAsync(false));
        string Row(Song track) => $$"""{"uri":"{{track.Id}}","name":"{{track.Title}}"}""";
        server.Reply(
            $$"""{"currently_playing":{{Row(all50[2])}},"queue":[{{string.Join(
                ",",
                After(2, 4).Select(Row)
            )}}]}"""
        );
        check(
            Eventually(() => window._upcoming.Count == 47),
            "the queue of a playlist does not stay at the four tracks of Spotify's first answer"
        );
        List<Song> foreign = [all50[9], all50[4]];
        window.CompleteQueue(all50[2].Id, foreign);
        check(foreign.Count == 2, "a queue in another order is shown as Spotify gives it");
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }

    private Song CreateTestSong() => new("spotify:track:1", "1", "Artist", 180000);
}
