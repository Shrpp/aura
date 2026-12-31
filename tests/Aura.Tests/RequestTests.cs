using System.Net;

namespace Aura;

/// <summary>Counts what Aura asks Spotify, because too many requests block it for hours.</summary>
internal sealed partial class MainWindow
{
    private sealed class CountingServer : HttpMessageHandler
    {
        public readonly List<string> Paths = [];
        public bool IsLimited;
        public TimeSpan Pause = TimeSpan.FromHours(1);
        public bool EndsAfterFirst;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = Uri.UnescapeDataString(request.RequestUri.PathAndQuery);
            Paths.Add(path);
            if (IsLimited)
            {
                var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                refusal.Headers.RetryAfter = new(Pause);
                IsLimited = !EndsAfterFirst;
                return Task.FromResult(refusal);
            }
            string text;
            if (path.StartsWith("/v1/me/library/contains"))
                text = JsonSerializer.Serialize(path.Split(',').Select(_ => false));
            else if (path.StartsWith("/v1/me/top/artists"))
                text = JsonSerializer.Serialize(
                    new
                    {
                        items = Enumerable
                            .Range(10, 12)
                            .Select(i => new { id = new string('a', 20) + i }),
                    }
                );
            else if (path.StartsWith("/v1/me/following"))
            {
                // Two pages with ten artists each.
                bool isLast = path.Contains("&after=");
                string start = new string(isLast ? 'c' : 'b', 20);
                text = JsonSerializer.Serialize(
                    new
                    {
                        artists = new
                        {
                            items = Enumerable.Range(10, 10).Select(i => new { id = start + i }),
                            next = isLast ? null : "more",
                            cursors = new { after = isLast ? null : start + 19 },
                        },
                    }
                );
            }
            else if (path.StartsWith("/v1/artists/"))
                text = """{"items":[]}""";
            else if (path.StartsWith("/v1/search"))
                text = """{"tracks":{"items":[]}}""";
            else
                text = JsonSerializer.Serialize(
                    new
                    {
                        total = 400,
                        items = MakeTracks(path, 50, 25)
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
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
            );
        }
    }

    private static void TestLimits(Action<bool, string> check, string dir)
    {
        CountingServer server = new CountingServer
        {
            IsLimited = true,
            EndsAfterFirst = true,
            Pause = TimeSpan.FromSeconds(1),
        };
        var client = new SpotifyClient(server);
        var answer = Task.Run(() => client.SendAsync("me/tracks?limit=50"));
        Pump(answer);
        check(
            answer.Result != null && server.Paths.Count == 2,
            "a short pause is waited for and the request is sent again"
        );

        server = new CountingServer { IsLimited = true };
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.ClientSize = new(1170, 758);
        window.Navigate(Page.Liked);
        window.CheckPageLimits();
        window.CheckPageLimits();
        using (var limited = DrawToBitmap(window))
            limited.Save(Path.Combine(dir, "limited-liked.png"));
        check(
            server.Paths.Count == 1
                && window.Tracks.Count == 0
                && window.Notices.Text.Contains(Translate("your liked songs")),
            "a long limit names what is missing and is not asked again before its time"
        );
        server.IsLimited = false;
        var limits = (System.Collections.IDictionary)
            typeof(SpotifyClient)
                .GetField(
                    "_limitedUntil",
                    System.Reflection.BindingFlags.NonPublic
                        | System.Reflection.BindingFlags.Instance
                )
                .GetValue(window.Spotify);
        limits["me/tracks"] = DateTime.UtcNow;
        window.CheckPageLimits();
        Application.DoEvents();
        check(
            server.Paths.Count == 2 && window.Tracks.Count > 0,
            "the page loads by itself when the limit ends"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestRequests(Action<bool, string> check)
    {
        CountingServer server = new CountingServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.HomeScreen.Reset();
        window.Library.Playlists.Items.AddRange([
            new("p1", "One"),
            new("p2", "Two"),
            new("p3", "Three"),
        ]);

        Pump(window.Dj.PrepareDailyMixAsync(() => true));
        int firstTime = server.Paths.Count;
        int songs = window.Dj.PoolSize;
        server.Paths.Clear();
        Pump(window.Dj.PrepareDailyMixAsync(() => true));
        check(
            firstTime == 10
                && server.Paths.Count == 0
                && window.Dj.PoolSize == songs
                && window.LikedSongs.Total == 400
                && window.Dj.DailyMix.Count == DjMixer.SessionLength,
            "opening Aura again the same day asks nothing for the DJ"
        );

        Dj.SavedMusic saved = Dj.ReadSavedMusic();
        Dj.SaveMusic(saved with { Day = DateTime.Today.AddDays(-1) });
        server.IsLimited = true;
        Pump(window.Dj.PrepareDailyMixAsync(() => true));
        check(
            window.Dj.PoolSize == songs && Dj.ReadSavedMusic().Day < DateTime.Today,
            "while Spotify limits Aura, the DJ uses the music from another day"
        );

        server = new CountingServer();
        using var fresh = new MainWindow(true, testApi: new SpotifyClient(server));
        Pump(fresh.Releases.LoadForHomeAsync(() => true));
        check(
            server.Paths.Count(path => path.StartsWith("/v1/artists/"))
                == ReleaseReader.ArtistsPerDay
                && fresh.Releases.ReadSaved(),
            "Home asks for the releases of a few artists each day"
        );
        TestReleases(check, server, fresh);

        server.Paths.Clear();
        var queue = MakeTracks("queue", 21, 21)
            .Select((track, i) => track with { Isrc = "ISRC" + i })
            .ToList();
        fresh.Player.CurrentTrack = queue[0];
        fresh.Player.Upcoming.AddRange(queue.Skip(1));
        Pump(fresh.LikedSongs.RefreshAsync(queue[0], fresh.Player.Upcoming));
        Pump(fresh.LikedSongs.RefreshAsync(queue[0], fresh.Player.Upcoming));
        fresh.Player.CurrentTrack = queue[1];
        Pump(fresh.LikedSongs.RefreshAsync(queue[1], fresh.Player.Upcoming));
        Pump(fresh.LikedSongs.RefreshAsync(queue[1], fresh.Player.Upcoming));
        check(
            server.Paths.Count(path => path.Contains("/contains")) == 1
                && server.Paths.Count(path => path.Contains("/search")) == 2,
            "one request checks the hearts of the whole queue, and each edition is searched once"
        );

        fresh.HomeScreen.Reset();
        check(
            Dj.ReadSavedMusic() == null && !fresh.Releases.ReadSaved(),
            "signing out deletes the saved music"
        );
        foreach (var used in new[] { window, fresh })
        {
            used.DisposeGraphics();
            used.StreamCountsScreen.Timer.Dispose();
        }
    }

    private static void TestReleases(
        Action<bool, string> check,
        CountingServer server,
        MainWindow window
    )
    {
        List<string> FindAsked() =>
            server.Paths.Where(path => path.StartsWith("/v1/artists/")).Distinct().ToList();
        var first = FindAsked();
        server.Paths.Clear();
        window.Navigate(Page.Releases);
        Eventually(() => !window.Releases.IsLoading);
        var second = FindAsked();
        server.Paths.Clear();
        window.Navigate(Page.Home);
        window.Navigate(Page.Releases);
        check(
            second.Count == ReleaseReader.ArtistsPerVisit
                && !second.Intersect(first).Any()
                && window.Releases.CheckedCount == first.Count + second.Count
                && window.Releases.ArtistCount == 32
                && FindAsked().Count == 0,
            "the page of releases asks for other artists, once a day"
        );

        var today = DateTime.Today;
        ReleaseReader.Release Create(int days) =>
            new(new("a" + days, "Tide"), today.AddDays(-days));
        var groups = ReleasesScreen.Group([Create(0), Create(6), Create(7), Create(45)], today);
        check(
            groups.Select(group => group.Items.Count).SequenceEqual([2, 1, 1]),
            "releases are grouped by date"
        );
        // Home of the versions before 0.35 kept only the day and four albums.
        ServiceSecret.Save(
            ReleaseReader.SavedFile,
            JsonSerializer.Serialize(new { Day = today.AddDays(-1), Items = new[] { Create(2) } })
        );
        var reader = new ReleaseReader(window.Spotify, true);
        check(
            !reader.ReadSaved() && reader.Items.Count == 1 && reader.CheckedCount == 0,
            "the releases that an earlier version saved are still read"
        );
    }
}
