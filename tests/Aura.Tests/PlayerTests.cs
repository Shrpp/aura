namespace Aura;

/// <summary>The player and the DJ work without a window. Spotify's replies are simulated.</summary>
internal static class PlayerTests
{
    private sealed class FakeServer : HttpMessageHandler
    {
        public List<string> Orders { get; } = [];
        public string Playing { get; set; } = "a";

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string body = "";
            if (request.Method == HttpMethod.Get)
                body = $$"""
                    {
                        "device": { "name": "Speaker" },
                        "item": { "uri": "spotify:track:{{Playing}}", "name": "{{Playing}}", "duration_ms": 200000 },
                        "is_playing": true,
                        "devices": [
                            { "id": "1", "name": "Mine", "type": "Smartphone", "is_active": true },
                            { "id": "2", "name": "New", "type": "Hologram" }
                        ]
                    }
                    """;
            else
                Orders.Add(request.RequestUri.PathAndQuery.Replace("/v1/me/player", ""));
            return Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(body),
                }
            );
        }
    }

    private sealed class FakeHost : IAppHost
    {
        internal List<Task> Tasks { get; } = [];
        internal List<string> Notices { get; } = [];
        internal int Drawings { get; private set; }

        internal FakeHost(SpotifyClient spotify)
        {
            Spotify = spotify;
            Library = new(spotify);
            LikedSongs = new(spotify, false, () => null, () => []);
            Output = new(this);
        }

        public AppSettings Settings { get; } = new();
        public SpotifyClient Spotify { get; }
        public SoloistReceiver Receiver { get; } = new();
        public Library Library { get; }
        public LikedSongs LikedSongs { get; }
        public AudioOutput Output { get; }
        public bool IsTestMode => true;
        public bool IsClosed => false;
        public bool IsMinimized => false;

        public void Invalidate() => Drawings++;

        public void RunAndReport(Func<Task> action) => Tasks.Add(action());

        public void ShowToast(string message, int seconds) => Notices.Add(message);

        public void HideToast() { }

        public void ShowError(Exception error) => Notices.Add(error.Message);

        public void AskToSignIn() => Notices.Add("sign in");

        public void AskForOutput() => Notices.Add("output");

        public void AskForMusic() => Notices.Add("music");

        public void PrepareCovers(IEnumerable<Song> tracks) { }
    }

    internal static async Task RunAsync(Action<bool, string> check)
    {
        var server = new FakeServer();
        var host = new FakeHost(new SpotifyClient(server));
        var player = new Player(host);
        var dj = new Dj(host, player);
        dj.Follow();
        int trackChanges = 0;
        Song skipped = null;
        player.TrackChanged += () => trackChanges++;
        player.TrackSkipped += (track, _) => skipped = track;
        static Song Track(string id) => new("spotify:track:" + id, id, "Artist " + id, 200000);
        string Queue() => string.Concat(player.Upcoming.Select(track => track.Title));

        await player.TogglePlaybackAsync();
        check(
            host.Notices is ["music"] && server.Orders.Count == 0,
            "play without music asks for some"
        );

        await host.Output.RefreshAsync();
        check(
            host.Output.Devices[0].Info.StartsWith("Phone ")
                && host.Output.Devices[1].Info == "Other device"
                && host.Output.Devices[0] is OutputDevice { IsPhone: true }
                && host.Output.Devices[1] is OutputDevice { IsPhone: false },
            "the kind of device has a name that can be translated"
        );

        await player.PlaySourceAsync(new("List", null, [Track("a"), Track("b"), Track("c")]), 0);
        player.Upcoming.AddRange([Track("b"), Track("c")]);
        player.QueueOwnerId = "spotify:track:a";
        check(
            player.CurrentTrack?.Title == "a" && trackChanges == 1 && host.Drawings > 0,
            "the player tells what changed instead of drawing it"
        );

        server.Playing = "b";
        await player.SkipTrackAsync(1);
        await Task.WhenAll(host.Tasks);
        check(
            player.CurrentTrack?.Title == "b"
                && player.PendingChange == null
                && Queue() == "c"
                && skipped?.Title == "a"
                && server.Orders is ["/play", "/next"],
            "a skip without a window moves the queue and reaches the DJ"
        );

        await player.ShuffleAsync(new("Page", null, [Track("x"), Track("y"), Track("z")]));
        check(
            player.IsQueueShuffled
                && string.Concat(Queue().Order()) == "xyz"
                && server.Orders.Count == 2,
            "a shuffled queue waits for the song to end"
        );

        string shuffled = Queue();
        await player.ApplyQueueAsync(player.Upcoming.Skip(1).ToList());
        bool wasEdited = player.IsQueueEdited;
        check(
            wasEdited && player.UndoQueueChange() && Queue() == shuffled && player.IsQueueShuffled,
            "undoing a change keeps the shuffled queue"
        );
        check(!player.UndoQueueChange() && Queue() == shuffled, "there is nothing else to undo");

        player.ClearShuffle();
        player.SpotifyShuffle = true;
        await player.ApplyQueueAsync(player.Upcoming.Skip(1).ToList());
        check(
            player.UndoQueueChange()
                && Queue() == shuffled
                && player.PendingShuffle?.Count == 3
                && !player.SpotifyShuffle,
            "without Spotify's shuffle, the restored order is sent when the song ends"
        );
        await player.ApplyQueueAsync(player.Upcoming.Skip(1).ToList());
        await player.PlaySourceAsync(new("List", null, [Track("a"), Track("b")]), 0);
        check(!player.UndoQueueChange(), "another song leaves nothing to undo");
    }
}
