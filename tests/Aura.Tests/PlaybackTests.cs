namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakePlaybackServer : HttpMessageHandler
    {
        public string Last = "a";
        public Queue<string> Reports = new();
        public int Reads;
        public int Commands;
        public bool Reject;
        public TaskCompletionSource<HttpResponseMessage> Delayed;

        public static HttpResponseMessage State(string id)
        {
            var track = new
            {
                uri = "spotify:track:" + id,
                name = "Song " + id,
                duration_ms = 165000,
                artists = new[] { new { name = "Artist" } },
            };
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(
                        new
                        {
                            device = new { name = "Aura PC" },
                            item = track,
                            is_playing = true,
                            progress_ms = 372,
                        }
                    )
                ),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.Method == HttpMethod.Get)
            {
                Reads++;
                if (Delayed != null)
                {
                    var t = Delayed.Task;
                    Delayed = null;
                    return t;
                }
                if (Reports.Count > 0)
                    Last = Reports.Dequeue();
                return Task.FromResult(State(Last));
            }
            Commands++;
            return Task.FromResult(
                new HttpResponseMessage(
                    Reject ? System.Net.HttpStatusCode.Forbidden : System.Net.HttpStatusCode.OK
                )
                {
                    Content = new StringContent("OK"),
                }
            );
        }
    }

    private void TestPlayback(Action<bool, string> check)
    {
        FakePlaybackServer fixture = new FakePlaybackServer();
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(fixture));
        Song Track(string id) => new("spotify:track:" + id, "Song " + id, "Artist", 165000);
        var track = Track("a");
        var b = Track("b");
        var c = Track("c");
        window._currentTrack = track;
        window._positionMs = 6000;
        window._positionUpdatedAt = NowMs;
        fixture.Delayed = new();
        var old = fixture.Delayed;
        var pending = window.SyncPlaybackAsync(true);
        fixture.Reports = new(new[] { "a", "b" });
        window.PlayFromListAsync(b, new() { track, b, c }, 1).GetAwaiter().GetResult();
        check(
            window._currentTrack?.Id == b.Id
                && window._isPlaying
                && fixture.Reads == 3
                && fixture.Commands == 1,
            "accepts a control reply of OK and a stale state before the chosen track"
        );
        old.SetResult(FakePlaybackServer.State("a"));
        var until = NowMs + 2000;
        while (!pending.IsCompleted && NowMs < until)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
        check(
            pending.IsCompletedSuccessfully && window._currentTrack?.Id == b.Id,
            "an earlier read does not overwrite the current track"
        );
        window._queueOwnerId = b.Id;
        window._upcoming.Add(c);
        fixture.Reports = new(new[] { "b", "b", "c" });
        window.SkipTrackAsync(1).GetAwaiter().GetResult();
        check(
            window._currentTrack?.Id == c.Id
                && window._pendingChange == null
                && window._positionMs == 372,
            "skip with two stale replies"
        );
        fixture.Reports = new(new[] { "c", "b" });
        window.SkipTrackAsync(-1).GetAwaiter().GetResult();
        check(window._currentTrack?.Id == b.Id && window._isPlaying, "previous after next");
        fixture.Reject = true;
        try
        {
            window.PlayFromListAsync(c, new() { b, c }, 1).GetAwaiter().GetResult();
        }
        catch (InvalidOperationException) { }
        check(
            window._currentTrack?.Id == b.Id && !window._isSendingCommand,
            "a Spotify rejection restores the previous title"
        );
        check(
            LyricsClient
                .ReadEntry(
                    JsonNode.Parse("""{"syncedLyrics":"[00:01.00]Test one\n[00:03.00]Test two"}""")
                )
                .Lyrics.FindLineAt(3000) == 1,
            "reads a synthetic reply with timestamps"
        );
        check(
            LyricsClient
                .ReadEntry(JsonNode.Parse("""{"plainLyrics":"Test line"}"""))
                .Lyrics.Lines.Length == 1,
            "reads a synthetic reply without timestamps"
        );
    }
}
