using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>Minimal local Soloist: records commands and answers like the real one.</summary>
    private sealed class FakeSoloistServer : IDisposable
    {
        private HttpListener _listener = new();
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Played = new();
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Orders = new();
        public volatile bool RejectsPlay;
        public volatile string Queue;
        public volatile string State;
        public int Port { get; }

        public FakeSoloistServer()
        {
            while (!_listener.IsListening)
            {
                using (var probe = new TcpListener(IPAddress.Loopback, 0))
                {
                    probe.Start();
                    Port = ((IPEndPoint)probe.LocalEndpoint).Port;
                }
                _listener.Prefixes.Clear();
                _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
                try
                {
                    _listener.Start();
                }
                catch (HttpListenerException)
                {
                    // Another program took the port in between.
                    _listener = new();
                }
            }
            _ = Task.Run(ServeAsync);
        }

        private async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    var context = await _listener.GetContextAsync();
                    using var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
                    await SendAsync(socket, """{"type":"auth_state","logged_in":true}""");
                    var buffer = new byte[4096];
                    try
                    {
                        while (true)
                        {
                            var received = await socket.ReceiveAsync(buffer, default);
                            if (received.MessageType == WebSocketMessageType.Close)
                                break;
                            var command = JsonNode.Parse(buffer.AsSpan(0, received.Count));
                            await SendAsync(socket, """{"type":"position_sync"}""");
                            string answer = Answer(command);
                            // Playing also broadcasts events that describe the previous track.
                            if (GetText(command, "command") == "play")
                            {
                                await SendAsync(
                                    socket,
                                    """{"type":"playback_state","item":{"uri":"spotify:track:stale"},"position":{"position_ms":9}}"""
                                );
                                await SendAsync(
                                    socket,
                                    """{"type":"queue_changed","upcoming":[{"source":"autoplay","item":{"uri":"spotify:track:stale","decorations":{"identity":{"name":"stale"}}}}]}"""
                                );
                            }
                            await SendAsync(socket, answer);
                        }
                    }
                    catch (WebSocketException)
                    {
                        // Aura closes the connection once it has its answer.
                    }
                }
            }
            catch (Exception ex)
                when (ex is HttpListenerException or ObjectDisposedException or WebSocketException)
            { }
        }

        private string Answer(JsonNode command)
        {
            string name = GetText(command, "command");
            if (name == "get_queue" && Queue != null)
                return Queue;
            if (name == "get_state" && State != null)
                return State;
            if (name == "get_state")
                return JsonSerializer.Serialize(
                    new
                    {
                        type = "playback_state",
                        status = "playing",
                        item = new { uri = Played.LastOrDefault() },
                        position = new { position_ms = 1500 },
                    }
                );
            if (name == "get_queue")
                return """{"type":"queue_changed","upcoming":[{"source":"queue","item":{"uri":"spotify:track:mine"}},{"source":"autoplay","item":{"uri":"spotify:track:r1","decorations":{"identity":{"name":"r1"}}}},{"source":"autoplay","item":{"uri":"spotify:track:r2","decorations":{"identity":{"name":"r2"}}}}]}""";
            Orders.Enqueue(command.ToJsonString());
            if (name == "get_auth_state")
                return """{"type":"auth_state","logged_in":true}""";
            if (name != "play")
                return JsonSerializer.Serialize(new { type = "command_result", command = name });
            Played.Enqueue(GetText(command, "uri"));
            return RejectsPlay
                ? """{"type":"error","message":"rejected"}"""
                : """{"type":"command_result","command":"play"}""";
        }

        private static Task SendAsync(WebSocket socket, string text) =>
            socket.SendAsync(
                Encoding.UTF8.GetBytes(text),
                WebSocketMessageType.Text,
                true,
                default
            );

        public void Dispose() => _listener.Close();
    }

    private sealed class FakeRecommendationServer : HttpMessageHandler
    {
        public string Current = "seed";
        public readonly List<JsonNode> Plays = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri.AbsolutePath;
            string text = "";
            if (path == "/v1/me/player/devices")
                text =
                    """{"devices":[{"id":"pc","name":"Aura PC","type":"Computer","is_active":true}]}""";
            else if (path == "/v1/me/player/play")
                Plays.Add(
                    JsonNode.Parse(request.Content.ReadAsStringAsync(cancellationToken).Result)
                );
            else if (path == "/v1/me/player/queue")
                text =
                    """{"currently_playing":{"uri":"spotify:track:seed","name":"Seed"},"queue":[{"uri":"spotify:track:mine","name":"Chosen by me","artists":[{"name":"Sol"}],"duration_ms":180000},{"uri":"spotify:track:r1","name":"High tide","artists":[{"name":"Moon"}],"duration_ms":200000},{"uri":"spotify:track:r2","name":"Other shore","artists":[{"name":"Mia"}],"duration_ms":190000}]}""";
            else if (path == "/v1/me/player")
                return Task.FromResult(FakePlaybackServer.State(Current));
            else
                throw new InvalidOperationException("Unexpected request " + path);
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
            );
        }
    }

    // Real sockets need the window message loop, so pump it instead of blocking.
    private static void Pump(Task task)
    {
        long deadline = NowMs + 8000;
        while (!task.IsCompleted && NowMs < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(2);
        }
        if (!task.IsCompleted)
            throw new TimeoutException();
        task.GetAwaiter().GetResult();
    }

    /// <summary>Refuses every request, like Spotify when Aura has sent too many.</summary>
    private sealed class LimitedServer : HttpMessageHandler
    {
        public int Requests;
        public bool HidesReceiver;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests++;
            if (HidesReceiver)
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""{"devices":[]}"""),
                    }
                );
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new(TimeSpan.FromHours(1));
            return Task.FromResult(response);
        }
    }

    private static void TestLocalControl(Action<bool, string> check, string dir)
    {
        string root = Path.GetFullPath(Path.Combine(dir, "local-control"));
        string portFile = Path.Combine(root, "data", "ws.port");
        Directory.CreateDirectory(Path.GetDirectoryName(portFile));
        using FakeSoloistServer soloist = new FakeSoloistServer();
        File.WriteAllText(portFile, soloist.Port.ToString());
        LimitedServer server = new LimitedServer { HidesReceiver = true };
        using var window = new MainWindow(
            true,
            testApi: new SpotifyClient(server),
            testReceiver: new SoloistReceiver(root)
        );
        window.Output.ReceiverRunning = window.Output.PrefersLocalOutput = true;

        Pump(window.Output.RefreshAsync());
        check(
            window.Output.IsReceiverReady
                && soloist.Orders.Count(order => order.Contains("activate")) == 1,
            "a linked receiver is ready and wakes up without the phone"
        );

        server.HidesReceiver = false;
        soloist.Orders.Clear();
        Pump(window.Player.SendCommandAsync("/pause"));
        int requests = server.Requests;
        Pump(window.Player.SendCommandAsync("/volume?volume_percent=35"));
        Pump(window.Player.SendCommandAsync("/repeat?state=track"));
        Pump(
            window.Player.SendCommandAsync(
                "/play",
                "PUT",
                new
                {
                    uris = new[] { "spotify:track:a", "spotify:track:b" },
                    offset = new { position = 1 },
                    position_ms = 9000,
                }
            )
        );
        string orders = string.Join(" ", soloist.Orders);
        check(
            window.Spotify.IsPlayerLimited
                && server.Requests == requests
                && new[]
                {
                    "\"pause\"",
                    "\"volume\":35",
                    "\"set_repeat_track\",\"enabled\":true",
                    "spotify:track:b",
                    "\"position_ms\":9000",
                }.All(orders.Contains)
                && !orders.Contains("spotify:track:a"),
            "the player keeps working through Soloist while Spotify limits Aura"
        );

        server.HidesReceiver = true;
        const string artist = "artists/0123456789012345678901/albums?limit=5";
        Pump(window.Spotify.SendAsync("search?q=moon"));
        check(
            SpotifyClient.GetRequestKind(artist) == "artists/*/albums"
                && SpotifyClient.GetRequestKind("me/player/play?device_id=pc") == "me/player"
                && server.Requests == requests + 1,
            "a limit on one kind of request does not stop the others"
        );

        server.HidesReceiver = false;
        Pump(window.Releases.LoadForHomeAsync(() => true));
        bool savedLimit = File.Exists(ReleaseReader.SavedFile);
        var release = new ReleaseReader.Release(new("a", "Tide", "", "Moon"), DateTime.Today);
        ServiceSecret.Save(
            ReleaseReader.SavedFile,
            JsonSerializer.Serialize(new ReleaseReader.Saved(DateTime.Today, [release]))
        );
        check(
            !savedLimit && window.Releases.ReadSaved() && window.Releases.Items.Single() == release,
            "new releases are read once a day and a refusal is not saved"
        );
        window.HomeScreen.Reset();

        var state = SoloistReceiver.ToWebPlayback(
            JsonNode.Parse(
                """{"status":"paused","volume":40,"options":{"repeat":"track","shuffle":false},"position":{"position_ms":26222,"timestamp_ms":1},"item":{"uri":"spotify:track:x","decorations":{"identity":{"name":"Tide"},"playback":{"duration_ms":229152},"creators":[{"entity":{"uri":"spotify:artist:y","decorations":{"identity":{"name":"Moon"}}}}]}}}"""
            ),
            "pc"
        );
        var track = Song.Parse(state["item"]);
        check(
            track.Title == "Tide"
                && track.Artist == "Moon"
                && track.Duration == 229152
                && GetNumber(state, "progress_ms") == 26222
                && !state["is_playing"].GetValue<bool>(),
            "the local state reads like the one from the Web API"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    /// <summary>Counts what reaches Spotify, which is what makes it limit Aura.</summary>
    private static void TestLocalState(Action<bool, string> check, string dir)
    {
        string root = Path.GetFullPath(Path.Combine(dir, "local-state"));
        string portFile = Path.Combine(root, "data", "ws.port");
        Directory.CreateDirectory(Path.GetDirectoryName(portFile));
        using FakeSoloistServer soloist = new FakeSoloistServer();
        File.WriteAllText(portFile, soloist.Port.ToString());
        string Describe(string id, bool isActive, string speed = "1") =>
            """{"type":"playback_state","status":"playing","is_active":ACTIVE,"volume":40,"options":{"repeat":"off","shuffle":false,"playback_speed":SPEED},"context":{"uri":"spotify:playlist:list"},"position":{"position_ms":5000},"item":{"uri":"spotify:track:ID","decorations":{"identity":{"name":"Tide"},"playback":{"duration_ms":200000},"creators":[{"entity":{"uri":"spotify:artist:y","decorations":{"identity":{"name":"Moon"}}}}]}}}"""
                .Replace("ACTIVE", isActive ? "true" : "false")
                .Replace("SPEED", speed)
                .Replace("ID", id);
        SlowServer server = new SlowServer();
        using var window = new MainWindow(
            true,
            testApi: new SpotifyClient(server),
            testReceiver: new SoloistReceiver(root)
        );
        window.Output.ReceiverRunning = window.Output.PrefersLocalOutput = true;
        window.Library.Playlists.Items.Add(new("list", "My list"));
        window.Player.CurrentTrack = new(
            "spotify:track:one",
            "Tide",
            "Moon",
            200000,
            Isrc: "CODE1"
        );
        window.Player.Upcoming.Add(new("spotify:track:two", "Tide", "Moon", 200000, Isrc: "CODE2"));
        window.Player.QueueOwnerId = window.Player.CurrentTrack.Id;
        soloist.State = Describe("one", true);
        for (int i = 0; i < 20; i++)
            Pump(window.Player.SyncAsync(true));
        check(
            server.Requests.Count == 0
                && window.Player.IsPlaying
                && window.Player.CurrentTrack.Isrc == "CODE1"
                && window.Player.Source?.Name == "My list",
            "following the music of this PC asks nothing to Spotify"
        );
        check(
            window.Settings.ReceiverVolume == 40 && window.Player.LastVolume == 40,
            "Aura remembers the volume of this PC"
        );
        soloist.State = Describe("two", true);
        Pump(window.Player.SyncAsync(true));
        check(
            window.Player.CurrentTrack.Id == "spotify:track:two"
                && window.Player.CurrentTrack.Isrc == "CODE2"
                && window.Player.Upcoming.Count == 0,
            "the next track keeps its recording code"
        );
        soloist.Orders.Clear();
        Pump(window.Player.SendCommandAsync("/pause"));
        Pump(window.Player.SendCommandAsync("/volume?volume_percent=30"));
        check(
            server.Requests.Count == 0
                && string.Join(" ", soloist.Orders).Contains("\"pause\"")
                && !string.Join(" ", soloist.Orders).Contains("activate"),
            "the controls of this PC ask nothing to Spotify"
        );

        soloist.Orders.Clear();
        window.ClientSize = new(1170, 758);
        using (var image = new Bitmap(1170, 758))
        using (var graphics = Graphics.FromImage(image))
            window.DrawWindow(graphics);
        var slider = window.Widgets.Sliders.Single(bar => bar.Preview != null);
        int middle = (int)(slider.Bounds.Y + slider.Bounds.Height / 2);
        MouseEventArgs At(float fraction) =>
            new(MouseButtons.Left, 1, (int)(slider.Left + slider.Width * fraction), middle, 0);
        window.OnMouseDown(At(.8f));
        for (float fraction = .75f; fraction > .24f; fraction -= .05f)
            window.OnMouseMove(At(fraction));
        Pump(window.Player.VolumeFollower);
        int whileMoving = soloist.Orders.Count(order => order.Contains("set_volume"));
        int heard = window.Player.Volume;
        window.OnMouseMove(At(.5f));
        window.OnMouseUp(At(.1f));
        Eventually(() => window.Player.Volume <= 11 && !window.Player.IsSendingCommand);
        string last = soloist.Orders.Last(order => order.Contains("set_volume"));
        check(
            whileMoving >= 1 && heard is >= 23 and <= 27 && server.Requests.Count == 0,
            "the volume follows the slider before it is released"
        );
        check(
            last.Contains($"\"volume\":{window.Player.Volume}")
                && window.Player.Volume is >= 8 and <= 11,
            "the volume of the release is the last one that arrives"
        );
        check(
            window.Settings.ReceiverVolume == window.Player.Volume,
            "the volume chosen on this PC is kept for the next start"
        );

        var mixed = window.Library.Mixed;
        window.Settings.FadeSeconds = 2;
        bool fadedBefore = window.Fader.FadesTracks && !window.Player.IsMixing;
        soloist.State = Describe("one", true, "1.0756710767745972");
        Pump(window.Player.SyncAsync(true));
        check(
            fadedBefore
                && window.Player.IsMixing
                && !window.Fader.FadesTracks
                && window.Player.Speed > 1.07
                && new MixedPlaylists().Contains(new MediaItem("list", "My list")),
            "a song at another speed tells that Spotify mixes its playlist, and Aura does not fade it"
        );
        for (int i = 0; i < 11; i++)
        {
            soloist.State = Describe("plain" + i, true);
            Pump(window.Player.SyncAsync(true));
            Pump(window.Player.SyncAsync(true));
        }
        bool isKept = window.Player.IsMixing;
        soloist.State = Describe("plain", true);
        Pump(window.Player.SyncAsync(true));
        check(
            isKept && !window.Player.IsMixing && window.Fader.FadesTracks,
            "after twelve changes at the normal speed the playlist is not mixed any more"
        );
        mixed.Learn("spotify:album:x", 1.07, true);
        mixed.Learn("spotify:playlist:x", 1.07, true);
        window.Library.Reset();
        check(
            !mixed.Contains("spotify:album:x")
                && !new MixedPlaylists().Contains("spotify:playlist:x"),
            "only playlists are mixed, and signing out forgets them"
        );
        window.Settings.FadeSeconds = 0;

        soloist.State = Describe("three", true);
        Pump(window.Player.SyncAsync(true));
        var reading = window.Player.ReadQueueAsync(true);
        server.Reply(
            """{"currently_playing":{"uri":"spotify:track:other","name":"Tide","artists":[{"name":"Moon"}],"external_ids":{"isrc":"code3"}},"queue":[{"uri":"spotify:track:z","name":"Z"}]}"""
        );
        Pump(reading);
        check(
            window.Player.CurrentTrack.Id == "spotify:track:three"
                && window.Player.CurrentTrack.Isrc == "CODE3"
                && window.Player.CurrentTrack.Original == "spotify:track:other"
                && window.Player.Upcoming.Count == 1,
            "the queue completes a track that Spotify names in another way"
        );

        soloist.State = Describe("three", false);
        int before = server.Requests.Count;
        window.Player.ConfirmedAt = -60000;
        Pump(window.Player.SyncAsync(true));
        check(
            window.Player.IsSuspended && server.Requests.Count == before,
            "music that moved to another device stops here"
        );
        check(
            !Task.Run(() => window.Receiver.TryControlActiveAsync("/next")).Result,
            "an idle receiver leaves the order to Spotify"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private void TestRecommendations(Action<bool, string> check, string dir)
    {
        TestLocalControl(check, dir);
        TestLocalState(check, dir);
        string root = Path.GetFullPath(Path.Combine(dir, "recommendations"));
        string portFile = Path.Combine(root, "data", "ws.port");
        Directory.CreateDirectory(Path.GetDirectoryName(portFile));
        using FakeSoloistServer soloist = new FakeSoloistServer();
        File.WriteAllText(portFile, soloist.Port.ToString());

        FakeRecommendationServer server = new FakeRecommendationServer();
        using var window = new MainWindow(
            true,
            testApi: new SpotifyClient(server),
            testReceiver: new SoloistReceiver(root)
        );
        window.ClientSize = new Size(1170, 758);
        window.Output.ReceiverRunning = window.Output.PrefersLocalOutput = true;
        var seed = new Song("spotify:track:seed", "Seed", "Sol", 165000);
        var result = new Song("spotify:track:result", "Result", "Other", 165000);
        var list = new List<Song> { seed, result };

        window.Page = Page.Search;
        Pump(window.TrackListScreen.PlayFromListAsync(seed, list, 0));
        check(
            soloist.Played.SequenceEqual([seed.Id])
                && server.Plays.Count == 0
                && window.Player.CurrentTrack?.Id == seed.Id
                && window.Player.Source == null,
            "a search result plays alone so that Spotify adds its recommendations"
        );

        Pump(window.Player.SyncAsync(true));
        Pump(window.Player.ReadQueueAsync(true));
        check(
            window.Player.Upcoming.Count == 3
                && window.Player.FindRecommendedStart() == 1
                && !window.Player.IsRecommended(window.Player.Upcoming[0]),
            "recommendations are kept apart from tracks the user queued"
        );
        window.ToggleOverlay(Overlay.Queue, false);
        using (var image = new Bitmap(1170, 758))
        {
            using (var graphics = Graphics.FromImage(image))
                window.DrawWindow(graphics);
            image.Save(Path.Combine(dir, "queue-recommended.png"), ImageFormat.Png);
        }
        window.CloseOverlay();

        soloist.RejectsPlay = true;
        bool rejected = false;
        try
        {
            Pump(window.TrackListScreen.PlayFromListAsync(result, list, 1));
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }
        check(
            rejected && server.Plays.Count == 0 && window.Player.CurrentTrack?.Id == seed.Id,
            "a Soloist error restores the previous track and is not sent twice"
        );

        window.Page = Page.Liked;
        Pump(window.TrackListScreen.PlayFromListAsync(seed, list, 0));
        check(
            server.Plays.Count == 1 && server.Plays[0]["uris"].AsArray().Count == 2,
            "Liked keeps playing the rest of the list"
        );

        File.Delete(portFile);
        window.Page = Page.Search;
        Pump(window.TrackListScreen.PlayFromListAsync(seed, list, 0));
        check(
            server.Plays.Count == 2 && server.Plays[1]["uris"].AsArray().Count == 2,
            "without the local connection, playback falls back to the Web API"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
