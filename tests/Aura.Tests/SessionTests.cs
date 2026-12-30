namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeOutputServer : HttpMessageHandler
    {
        public int Transfers;
        public int Plays;
        public int Scans;
        public bool Active = true;
        public bool Restricted;
        public bool Reject;
        public bool PlayingNow;
        public bool Paused;
        public string Id = "pc";
        public JsonNode Data;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri.AbsolutePath;
            var status = System.Net.HttpStatusCode.NoContent;
            string text = "";
            if (request.Method == HttpMethod.Get && path == "/v1/me/player/devices")
            {
                Scans++;
                status = System.Net.HttpStatusCode.OK;
                text = JsonSerializer.Serialize(
                    new
                    {
                        devices = new[]
                        {
                            new
                            {
                                id = Id,
                                name = "Aura PC",
                                type = "Computer",
                                is_restricted = Restricted,
                                is_active = Active,
                            },
                        },
                    }
                );
            }
            else if (request.Method == HttpMethod.Get && path == "/v1/me/player")
            {
                if (PlayingNow)
                    return Task.FromResult(FakePlaybackServer.State("live"));
                if (Paused)
                {
                    status = System.Net.HttpStatusCode.OK;
                    text =
                        """{"item":{"uri":"spotify:track:now","name":"Current track","duration_ms":230000},"progress_ms":0,"is_playing":false,"device":{"name":"Aura PC","id":"pc"}}""";
                }
            }
            else if (request.Method == HttpMethod.Put && path == "/v1/me/player/play")
            {
                Plays++;
                Data = JsonNode.Parse(request.Content.ReadAsStringAsync(cancellationToken).Result);
                if (Reject)
                    status = System.Net.HttpStatusCode.Forbidden;
            }
            else if (request.Method == HttpMethod.Put && path == "/v1/me/player")
            {
                Transfers++;
                if (Reject)
                    status = System.Net.HttpStatusCode.Forbidden;
            }
            else
                throw new Exception("Unexpected route in the recovery test.");
            return Task.FromResult(
                new HttpResponseMessage(status) { Content = new StringContent(text) }
            );
        }
    }

    private void TestSession(string dir, Action<bool, string> check)
    {
        FakeOutputServer fake = new FakeOutputServer();
        var track = new Song(
            "spotify:track:now",
            "River of glass",
            "April Moon",
            230000,
            ArtistId: "artist"
        );
        var next = new[] { "Another city", "Half the sky", "Fog", "Pause", "Southern wind" }
            .Select((name, i) => new Song("spotify:track:next" + i, name, "April Moon", 176000))
            .ToArray();
        var original = SavedPlayback.Create(track, 62450, next, "Quiet mornings");
        var file = Path.GetFullPath(Path.Combine(dir, "test-session.dat"));
        var savedJson = JsonNode.Parse(JsonSerializer.Serialize(original));
        check(
            GetNumber(savedJson, "Millis") == 62450
                && GetText(savedJson["Track"], "Id") == track.Id
                && savedJson["Next"].AsArray().Count == 5
                && GetText(savedJson, "Source") != "",
            "the session file keeps the field names used since 0.7.0"
        );
        original.Save("offline", file);
        check(
            SavedPlayback.Load("other", file) == null
                && !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("cristal"),
            "the session is encrypted and tied to the client"
        );
        var copy = SavedPlayback.Load("offline", file);
        check(
            copy?.Track.Id == track.Id && copy.PositionMs == 62450 && copy.Next.Length == 5,
            "restore track, position and queue"
        );
        check(
            SavedPlayback.Create(track, 500000, Enumerable.Repeat(next[0], 95)).Next.Length == 79
                && SavedPlayback.Create(track with { Id = "local:test" }, 1, next) == null,
            "only Spotify references, with a bounded queue"
        );
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(fake));
        window.ClientSize = new Size(1170, 758);
        void Picture(string name)
        {
            using var bitmap = new Bitmap(1170, 758);
            using (var graphics = Graphics.FromImage(bitmap))
                window.DrawWindow(graphics);
            bitmap.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        window.Output.ReceiverRunning = window.Output.PrefersLocalOutput = true;
        window.Player.Checkpoint = copy;
        window.Player.ShowSession();
        window.Player.SyncAsync(true).GetAwaiter().GetResult();
        check(
            window.Player.CurrentTrack?.Id == track.Id
                && window.Player.IsSuspended
                && window.Player.ProgressMs == 62450
                && !window.Player.IsPlaying
                && window.Player.Upcoming.Count == 5
                && fake.Plays == 0,
            "starts paused when Spotify replies with nothing"
        );
        fake.Paused = true;
        window.Player.SyncAsync(true).GetAwaiter().GetResult();
        fake.Paused = false;
        check(
            window.Player.ProgressMs == 62450 && window.Player.Upcoming.Count == 5,
            "a remote pause at zero keeps the saved position"
        );
        window.Library.Playlists.Items.AddRange([
            new("one", "Quiet mornings"),
            new("two", "April songs"),
            new("three", "Night in the city"),
        ]);
        window.Output.RefreshAsync().GetAwaiter().GetResult();
        Picture("resume");
        fake.Reject = true;
        window.DevicesScreen.SelectOutputAsync(new("pc", "Aura PC")).GetAwaiter().GetResult();
        check(
            fake.Transfers == 0 && window.DevicesScreen.OutputLabel == "Aura PC",
            "avoid transferring to the same output"
        );
        fake.Active = false;
        fake.Id = "pc2";
        window.DevicesScreen.SelectOutputAsync(new("pc", "Aura PC")).GetAwaiter().GetResult();
        check(
            window.Output.ReceiverDeviceId == "pc2"
                && fake.Transfers == 0
                && window.Player.Upcoming.Count == 5,
            "renew the id and choose an idle PC without transferring an empty session"
        );
        fake.Restricted = true;
        window.Output.RefreshAsync().GetAwaiter().GetResult();
        check(
            window.Output.IsReceiverRestricted
                && window.Output.ReceiverDeviceId == ""
                && window.DevicesScreen.OutputLabel == "Aura PC"
                && window.Output.Devices.Count == 0,
            "send no commands to a restricted receiver"
        );
        fake.Restricted = false;
        window.Output.RefreshAsync().GetAwaiter().GetResult();
        window.Player.CurrentTrack = null;
        try
        {
            window.Player.TogglePlaybackAsync().GetAwaiter().GetResult();
        }
        catch (PlaybackDeniedException) { }
        check(
            fake.Plays == 1
                && window.Player.IsSuspended
                && !window.Player.IsPlaying
                && window.Player.CurrentTrack?.Id == track.Id
                && window.Player.Upcoming.Count == 5,
            "a rejection keeps the saved queue and repeats no command"
        );
        fake.Reject = false;
        window.Player.SeekAsync(67123).GetAwaiter().GetResult();
        window.Player.TogglePlaybackAsync().GetAwaiter().GetResult();
        check(
            window.Player.IsPlaying
                && !window.Player.IsSuspended
                && GetNumber(fake.Data, "position_ms") == 67123
                && fake.Data["uris"]
                    .AsArray()
                    .Select(i => i.ToString())
                    .Skip(GetNumber(fake.Data["offset"], "position"))
                    .SequenceEqual(new[] { track.Id }.Concat(next.Select(s => s.Id))),
            "resume the last session at the chosen position with its queue in order"
        );
        window.Player.ConfirmedAt = NowMs - 30000;
        window.Player.SyncAsync(true).GetAwaiter().GetResult();
        check(
            window.Player.IsSuspended
                && window.Player.CurrentTrack.Id == track.Id
                && window.Player.Upcoming.Count == 5,
            "keep the last session after the device disappears"
        );
        fake.PlayingNow = true;
        window.Player.SyncAsync(true).GetAwaiter().GetResult();
        check(
            !window.Player.IsSuspended
                && window.Player.CurrentTrack.Id == "spotify:track:live"
                && window.Player.IsPlaying
                && window.Player.Upcoming.Count == 0,
            "real playback has priority"
        );
        window.Player.ForgetSession();
        check(window.Player.Checkpoint == null, "forget the saved session when signing out");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
