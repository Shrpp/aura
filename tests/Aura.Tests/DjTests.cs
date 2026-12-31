using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    private static List<Song> MakeTracks(string prefix, int count, int artists) =>
        Enumerable
            .Range(0, count)
            .Select(i => new Song(
                "spotify:track:" + prefix + i,
                prefix + " " + i,
                prefix + " artist " + i % artists,
                180000,
                ArtistId: prefix + "artist" + i % artists
            ))
            .ToList();

    private static void TestTasteAndMixer(Action<bool, string> check, string dir)
    {
        var now = DateTimeOffset.UtcNow;
        var library = MakeTracks("known", 120, 30);
        var related = MakeTracks("new", 60, 30);
        bool IsNew(Song track) => track.Title.StartsWith("new");
        DjMixer CreateMixer(int seed)
        {
            var created = new DjMixer(new Random(seed));
            created.AddKnown(library, 1);
            created.AddRecommended(related);
            return created;
        }
        int CountNew(DjLevel level) =>
            CreateMixer(1).Build(level, new(), DjMixer.SessionLength, now).Count(IsNew);

        int balanced = CountNew(DjLevel.Balanced);
        int discover = CountNew(DjLevel.Discover);
        check(
            CountNew(DjLevel.Familiar) == 0 && balanced == 16 && discover == 32,
            "of every five tracks, none, two or four are new"
        );

        var order = CreateMixer(2).Build(DjLevel.Balanced, new(), DjMixer.SessionLength, now);
        int closeRepeats = Enumerable
            .Range(1, order.Count - 1)
            .Count(i => order[i].PrimaryArtist == order[i - 1].PrimaryArtist);
        check(
            order.DistinctBy(track => track.Title).Count() == 40 && closeRepeats == 0,
            "40 distinct tracks without the same artist twice in a row"
        );

        var heard = new ListeningTaste();
        foreach (var track in related.Take(20))
            heard.RecordHeard(track, now.AddDays(-9));
        var careful = new DjMixer(new Random(4), track => track.Title is "new 30" or "new 31");
        careful.AddKnown(library, 1);
        careful.AddRecommended(related);
        var unheard = careful.GetNewTracks(heard).Select(track => track.Title).ToHashSet();
        var strict = careful.Build(DjLevel.Discover, heard, DjMixer.SessionLength, now);
        check(
            unheard.Count == 38
                && !unheard.Contains("new 3")
                && !unheard.Contains("new 30")
                && strict
                    .Chunk(5)
                    .All(block => block.Count(track => unheard.Contains(track.Title)) == 4),
            "a song that was heard or saved never passes for new"
        );
        check(
            ListeningTaste.GetRecordingNumber(library[0])
                == ListeningTaste.GetRecordingNumber(
                    library[0] with
                    {
                        Title = library[0].Title + " - Remastered 2011",
                    }
                ),
            "a remaster of a known song is not new"
        );
        var explorer = new ListeningTaste();
        explorer.RecordRelated(library[0], [.. related.Take(4), .. library.Take(3)]);
        check(
            CreateMixer(5).PickNewArtists(explorer, library[0], 10) is { Count: 4 } artists
                && artists.TrueForAll(artist => artist.StartsWith("new")),
            "discoveries come from related artists that the user does not have"
        );

        var related10 = MakeTracks("known", 10, 10);
        var linked = new ListeningTaste();
        linked.RecordRelated(library[0], related10);
        var together = CreateMixer(3)
            .Build(DjLevel.Familiar, linked, 4, now, [library[0]])
            .Count(track => ListeningTaste.IsBy(track, linked.GetRelatedArtists(library[0])));
        check(together >= 3, "a block follows artists that Spotify recommends together");

        var skipped = library[0];
        var taste = new ListeningTaste();
        taste.RecordSkip(skipped, 5000, now.AddDays(-4));
        var sameArtist = library[30];
        check(
            taste.GetWeight(skipped, now) < taste.GetWeight(sameArtist, now)
                && taste.GetWeight(sameArtist, now) < 1
                && taste.GetWeight(library[1], now) == 1,
            "an early skip lowers the track and, less, its artist"
        );
        check(
            taste.GetWeight(skipped, now.AddDays(200)) > .95,
            "old skips are forgotten little by little"
        );
        var finished = library[2];
        taste.RecordEnd(finished, 175000, now.AddDays(-4));
        taste.RecordLike(library[3], true, now);
        check(
            taste.GetWeight(finished, now) > 1
                && taste.GetWeight(library[3], now) > taste.GetWeight(finished, now),
            "finishing a track raises it and liking it raises it more"
        );
        taste.RecordEnd(library[4], 175000, now.AddHours(-1));
        check(taste.GetWeight(library[4], now) < .1, "a track played an hour ago is held back");

        string file = Path.Combine(dir, "taste-test.dat");
        taste.Level = DjLevel.Discover;
        taste.Save("client", file);
        var loaded = ListeningTaste.Load("client", file);
        check(
            loaded.Level == DjLevel.Discover
                && loaded.GetWeight(finished, now) == taste.GetWeight(finished, now)
                && ListeningTaste.Load("another", file).Entries.Count == 0
                && !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains("known"),
            "what the DJ learned is encrypted and tied to the account"
        );
        File.WriteAllText(file, "damaged");
        check(ListeningTaste.Load("client", file).Entries.Count == 0, "ignore a damaged file");
    }

    private sealed class FakeDjServer : HttpMessageHandler
    {
        public readonly List<JsonNode> Plays = [];
        public readonly List<string> Paths = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri.PathAndQuery;
            Paths.Add(path);
            string text = "";
            static string Page(string prefix) =>
                JsonSerializer.Serialize(
                    new
                    {
                        total = 50,
                        items = MakeTracks(prefix, 50, 25)
                            .Select(track => new
                            {
                                uri = track.Id,
                                name = track.Title,
                                artists = new[]
                                {
                                    new { id = track.ArtistId, name = track.PrimaryArtist },
                                },
                                duration_ms = track.Duration,
                            }),
                    }
                );
            if (path.StartsWith("/v1/me/tracks?"))
                text = Page("liked");
            else if (path.StartsWith("/v1/me/top/tracks?"))
                text = Page("top");
            else if (path.StartsWith("/v1/me/library/contains?"))
            {
                // One in ten of what Spotify recommends was already saved.
                var ids = Uri.UnescapeDataString(path.Split("uris=")[1]).Split(',');
                text = JsonSerializer.Serialize(
                    ids.Select(id => id.StartsWith("spotify:track:new") && id.EndsWith('5'))
                );
            }
            else if (path == "/v1/me/player/devices")
                text =
                    """{"devices":[{"id":"pc","name":"Aura PC","type":"Computer","is_active":true}]}""";
            else if (path.StartsWith("/v1/me/player/play"))
                Plays.Add(
                    JsonNode.Parse(request.Content.ReadAsStringAsync(cancellationToken).Result)
                );
            else if (path.StartsWith("/v1/search?"))
            {
                string query = Uri.UnescapeDataString(path);
                string artist = query.Split('"')[1];
                var tracks = MakeTracks("search " + artist, 10, 1)
                    .Select(track => new
                    {
                        uri = track.Id,
                        name = track.Title,
                        artists = new[] { new { id = "id" + artist, name = artist } },
                        duration_ms = track.Duration,
                    });
                text = JsonSerializer.Serialize(new { tracks = new { items = tracks } });
            }
            else if (path != "/v1/me/player")
                throw new InvalidOperationException("Unexpected request " + path);
            else if (Plays.Count > 0)
            {
                var play = Plays[^1];
                string current = play["uris"][GetNumber(play["offset"], "position")].ToString();
                return Task.FromResult(FakePlaybackServer.State(current.Split(':')[^1]));
            }
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
            );
        }
    }

    /// <summary>What used to end a mix by chance, when Soloist or an order was slow.</summary>
    private static void TestDjInterruptions(
        Action<bool, string> check,
        MainWindow window,
        FakeSoloistServer soloist,
        FakeDjServer server
    )
    {
        var player = window.Player;
        string playing = player.CurrentTrack.Id;
        int queued = player.Upcoming.Count;
        PlaybackSource source = player.Source;
        player.PendingChange = null;
        player.ConfirmedAt = NowMs;
        soloist.State = """{"type":"playback_state","status":"playing","item":null}""";
        Pump(player.SyncAsync(true));
        check(
            player.CurrentTrack?.Id == playing
                && player.IsPlaying
                && !player.IsSuspended
                && player.Upcoming.Count == queued
                && player.Source == source,
            "Soloist plays before it knows the song, and the mix goes on"
        );
        soloist.State = null;

        player.Source = source with { Items = source.Items.Take(4).ToList() };
        int plays = server.Plays.Count;
        var slowOrder = new TaskCompletionSource();
        var order = player.SendCommandAsync("/pause", transmit: () => slowOrder.Task);
        var extension = window.Dj.ExtendAsync();
        Application.DoEvents();
        var before = player.CurrentTrack;
        player.CurrentTrack = MakeTracks("other", 1, 1)[0];
        slowOrder.SetResult();
        Pump(order);
        Pump(extension);
        check(
            server.Plays.Count == plays && player.CurrentTrack.Id == "spotify:track:other0",
            "the DJ does not bring back a song that the user already left"
        );
        player.CurrentTrack = before;
        player.Source = source;
    }

    private void TestDj(Action<bool, string> check, string dir)
    {
        TestTasteAndMixer(check, dir);

        string root = Path.GetFullPath(Path.Combine(dir, "dj"));
        string portFile = Path.Combine(root, "data", "ws.port");
        Directory.CreateDirectory(Path.GetDirectoryName(portFile));
        using FakeSoloistServer soloist = new FakeSoloistServer();
        File.WriteAllText(portFile, soloist.Port.ToString());
        soloist.Queue = JsonSerializer.Serialize(
            new
            {
                type = "queue_changed",
                upcoming = MakeTracks("new", 40, 40)
                    .Select(track => new
                    {
                        source = "autoplay",
                        item = new
                        {
                            uri = track.Id,
                            decorations = new
                            {
                                identity = new { name = track.Title },
                                creators = new[]
                                {
                                    new
                                    {
                                        entity = new
                                        {
                                            uri = "spotify:artist:" + track.ArtistId,
                                            decorations = new
                                            {
                                                identity = new { name = track.PrimaryArtist },
                                            },
                                        },
                                    },
                                },
                                playback = new { duration_ms = track.Duration },
                            },
                        },
                    }),
            }
        );
        FakeDjServer server = new FakeDjServer();
        using var window = new MainWindow(
            true,
            testApi: new SpotifyClient(server),
            testReceiver: new SoloistReceiver(root)
        );
        window.ClientSize = new Size(1170, 758);
        window.Output.ReceiverRunning = window.Output.PrefersLocalOutput = true;
        window.HomeScreen.Reset();
        window.Dj.Taste.Level = DjLevel.Discover;
        window.ToggleOverlay(Overlay.Dj);
        Pump(window.Dj.StartAsync(false));
        // Once this was null by chance. The notice tells what stopped the DJ.
        if (window.Player.Source == null)
            throw new InvalidOperationException("The DJ did not start: " + window.Notices.Text);
        var items = window.Player.Source.Items;
        var sent = server.Plays[^1]["uris"].AsArray().Skip(1).Select(uri => uri.ToString());
        check(
            soloist.Played.SequenceEqual([items[0].Id])
                && server.Plays.Count == 1
                && GetNumber(server.Plays[0], "position_ms") is >= 1750 and < 4000
                && window.Dj.Taste.GetRelatedArtists(items[0]).Contains("new artist 7")
                && sent.SequenceEqual(items.Select(track => track.Id))
                && items.Count == 40
                && items.Count(track =>
                    track.Title.StartsWith("new") && !track.Title.EndsWith('5')
                    || track.Title.StartsWith("search")
                ) == 32
                && server.Paths.Count(path => path.Contains("/me/top/")) == 3
                && window.OpenOverlay == Overlay.None
                && window.Notices.Text == "Mix ready"
                && window.Player.Upcoming.Count == 39,
            "the DJ blends the most played tracks with Spotify's recommendations"
        );

        Pump(window.Player.SyncAsync(true));
        var skipped = window.Player.CurrentTrack;
        var promised = window.Player.Upcoming[0];
        var oldPlan = window.Player.Upcoming.Select(track => track.Id).ToList();
        window.Player.PositionMs = 4000;
        window.Player.PositionUpdatedAt = NowMs;
        Pump(window.Player.SkipTrackAsync(1));
        var replanned = server.Plays[^1];
        check(
            server.Plays.Count == 2
                && window.Player.CurrentTrack.Id == promised.Id
                && replanned["uris"][0].ToString() == skipped.Id
                && GetNumber(replanned["offset"], "position") == 1
                && !window.Player.Upcoming.Select(track => track.Id).SequenceEqual(oldPlan.Skip(1))
                && window.Dj.Taste.GetWeight(skipped, DateTimeOffset.UtcNow) < .1,
            "an early skip plays the promised track and rebuilds the rest"
        );

        Pump(window.Player.SyncAsync(true));
        PlaybackSource source = window.Player.Source;
        window.Player.Source = source with { Items = source.Items.Take(4).ToList() };
        // The whole mix sounded, so the next one needs songs that were not in it.
        window.Dj.RememberHeard(
            source.Items.Skip(4).Select(track => (track, DateTimeOffset.UtcNow))
        );
        window.Player.IsPlaying = true;
        check(window.Dj.IsEnding(), "notice that the DJ is running out of tracks");
        string playing = window.Player.CurrentTrack.Id;
        Pump(window.Dj.ExtendAsync());
        var extended = server.Plays[^1];
        check(
            window.Player.CurrentTrack.Id == playing
                && extended["position_ms"] != null
                && extended["uris"][GetNumber(extended["offset"], "position")].ToString() == playing
                && window.Player.Source.Items.Count == 44
                && window
                    .Player.Source.Items.Skip(4)
                    .Count(track => track.Title.StartsWith("search")) >= 16
                && !window.Dj.IsEnding(),
            "the DJ adds more tracks and keeps the current one"
        );
        TestDjInterruptions(check, window, soloist, server);

        File.Delete(portFile);
        window.CloseOverlay();
        window.ToggleOverlay(Overlay.Dj);
        Pump(window.Dj.StartAsync(true));
        check(
            window.Player.Source.Items.All(track => track.Title.StartsWith("liked")),
            "the liked-only DJ uses nothing else"
        );

        var seed = MakeTracks("seed", 1, 1)[0];
        window.Dj.Taste.RecordRelated(seed, MakeTracks("liked", 3, 3));
        Pump(window.Dj.StartFromAsync(seed));
        var mix = window.Player.Source.Items;
        check(
            mix[0].Id == seed.Id
                && window.Player.CurrentTrack.Id == seed.Id
                && window.Player.Source.IsDj
                && mix.Count == 40
                && server.Paths.Any(path =>
                    path.StartsWith("/v1/search?") && path.Contains("seed%20artist")
                ),
            "a mix from a song opens with it and looks for its artist"
        );
        window.Player.IsPlaying = true;
        window.Player.PositionMs = 65000;
        window.Player.PositionUpdatedAt = NowMs;
        Pump(window.Dj.StartFromAsync(seed));
        check(
            GetNumber(server.Plays[^1], "position_ms") is >= 65000 and < 70000
                && server
                    .Plays[^1]["uris"][GetNumber(server.Plays[^1]["offset"], "position")]
                    .ToString() == seed.Id
                && window.Player.Upcoming.Count == 39,
            "a mix from the song that sounds does not start it again"
        );
        Pump(window.Dj.StartFromAsync(new MediaItem("idMoon", "Moon")));
        check(
            window.Player.Source.IsDj
                && window.Player.CurrentTrack.PrimaryArtist == "Moon"
                && window.Player.Source.Items.Count == 40,
            "a mix from an artist opens with one of their songs"
        );
        int plays = server.Plays.Count;
        Pump(window.Dj.StartFromAsync(new MediaItem("unknown", "Moon")));
        check(
            server.Plays.Count == plays && !window.Dj.IsBuilding,
            "an artist without songs does not stop the music"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
