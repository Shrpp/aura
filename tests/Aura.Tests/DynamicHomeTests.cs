using System.Net;

namespace Aura;

/// <summary>What Home chooses for each section, and when it is allowed to change.</summary>
internal sealed partial class MainWindow
{
    /// <summary>Ten songs heard from two playlists, and searches that find new artists.</summary>
    private sealed class HomeServer : HttpMessageHandler
    {
        internal readonly List<string> Paths = [];
        internal int FirstAlbum = 1;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri.AbsolutePath;
            lock (Paths)
                Paths.Add(path);
            object Describe(string id, string artist) =>
                new
                {
                    uri = "spotify:track:" + id,
                    name = "Song " + id,
                    artists = new[] { new { id = artist, name = artist } },
                    album = new
                    {
                        id = "album" + id,
                        name = "Album " + id,
                        images = new[] { new { url = "https://i.scdn.co/image/" + id } },
                    },
                };
            object answer = new { };
            if (path.EndsWith("/recently-played"))
                answer = new
                {
                    items = Enumerable
                        .Range(FirstAlbum, 10)
                        .Select(i => new
                        {
                            played_at = "2026-12-30T10:00:00Z",
                            context = new { uri = "spotify:playlist:list" + i % 2 },
                            track = Describe("h" + i, "Moon"),
                        }),
                };
            else if (path.EndsWith("/tracks"))
                answer = new
                {
                    items = new[] { 40000, 200000 }.Select(length => new
                    {
                        uri = "spotify:track:n" + length,
                        name = "New " + length,
                        duration_ms = length,
                        artists = new[] { new { id = "moon", name = "Moon" } },
                    }),
                };
            else if (path.EndsWith("/search"))
            {
                string query = Uri.UnescapeDataString(request.RequestUri.Query);
                string artist = Regex.Match(query, "artist:\"?([^\"&]+)").Groups[1].Value.Trim();
                answer = new
                {
                    tracks = new
                    {
                        items = Enumerable.Range(1, 5).Select(i => Describe(artist + i, artist)),
                    },
                };
            }
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(answer)),
                }
            );
        }
    }

    private static void TestDynamicHome(Action<bool, string> check, string dir)
    {
        var server = new HomeServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Motion.IsEnabled = false;
        var home = window.HomeScreen;
        home.Reset();
        for (int i = 0; i < 12; i++)
            window.Library.Playlists.Items.Add(
                new("list" + i, "List " + i, "https://i.scdn.co/image/l" + i, Version: "1")
            );
        window.Library.Versions.Learn(window.Library.Playlists.Items, false);
        window.Library.Playlists.Items[9] = window.Library.Playlists.Items[9] with
        {
            Version = "2",
        };
        static string Join(IEnumerable<MediaItem> items) =>
            string.Join(" ", items.Select(item => item.Id));

        Pump(home.LoadRecentAsync(() => true));
        window.Navigate(Page.Home);
        home.Arrange();
        check(
            Join(home.Shortcuts) == " list1 list0 list9 list2 list3 list4 list5",
            "the playlists played lately go first, and then the ones that changed"
        );
        check(
            Join(home.ShownRecent) == "albumh1 albumh2 albumh3 albumh4 albumh5",
            "a playlist that is already on the page gives its place to its albums"
        );

        window.Dj.DailyMixer = new DjMixer(new Random(1));
        window.Dj.DailyMixer.AddKnown(
            Enumerable
                .Range(0, 8)
                .Select(i => new Song("spotify:track:k" + i, "Known " + i, "Artist" + i, 1000)
                {
                    ArtistId = "artist" + i,
                })
                .ToList(),
            1
        );
        window.Dj.DailyMix = [new("spotify:track:k1", "Known 1", "Artist1", 1000)];
        int searches = server.Paths.Count(path => path.EndsWith("/search"));
        Pump(window.Dj.FindSuggestionsAsync(() => true));
        home.Arrange();
        check(
            server.Paths.Count(path => path.EndsWith("/search")) - searches == 4
                && window.Dj.HasTodaysSuggestions
                && home.ShownSuggestions.Count == 6
                && window.Dj.Suggestions.CountBy(song => song.Artist).All(pair => pair.Value == 3),
            "four requests a day bring songs of several artists"
        );
        window.Releases.Items.Clear();
        foreach (string id in new[] { "albumh1", home.ShownSuggestions[0].AlbumId, "new1", "new2" })
            window.Releases.Items.Add(new(new(id, id), DateTime.Today));
        home.Arrange();
        var ids = home
            .Shortcuts.Concat(home.ShownRecent)
            .Concat(home.ShownReleases.Select(release => release.Album))
            .Select(item => item.Id)
            .Concat(home.ShownSuggestions.Select(song => song.AlbumId))
            .ToList();
        check(
            Join(home.ShownReleases.Select(release => release.Album)) == "new1 new2"
                && ids.Distinct().Count() == ids.Count,
            "nothing appears in two sections"
        );
        server.Paths.Clear();
        var news = home.ShownReleases.Select(release => release.Album).ToList();
        Pump(window.Releases.LoadSongsAsync(news, () => true));
        Pump(window.Releases.LoadSongsAsync(news, () => true));
        home.Arrange();
        check(
            server.Paths.Count == 2
                && home.ShownReleases.All(release =>
                    release.Song is { Title: "New 200000" } song && song.AlbumId == release.Album.Id
                ),
            "Home offers a song of each release, skips the introduction and asks only once"
        );
        SaveReportSnapshot(window, dir, "home-dynamic", new(1170, 1900));

        string before = Join(home.ShownRecent);
        server.FirstAlbum = 20;
        Pump(home.LoadRecentAsync(() => true));
        window.PointerMovedAt = NowMs;
        home.Arrange();
        bool waitsForPointer = Join(home.ShownRecent) == before;
        window.PointerMovedAt = NowMs - 5000;
        window.ScrollTarget = 300;
        home.Arrange();
        check(
            waitsForPointer && Join(home.ShownRecent) == before,
            "nothing changes under the pointer or after going down"
        );
        window.ScrollTarget = 0;
        home.Arrange();
        bool changesAtRest = Join(home.ShownRecent).StartsWith("albumh20");
        server.FirstAlbum = 40;
        Pump(home.LoadRecentAsync(() => true));
        window.PointerMovedAt = NowMs;
        window.Navigate(Page.Home);
        home.Arrange();
        check(
            changesAtRest && Join(home.ShownRecent).StartsWith("albumh40"),
            "it changes at rest and on a new visit"
        );

        using var next = new MainWindow(true, testApi: new SpotifyClient(new HomeServer()));
        next.HomeScreen.ReadSaved();
        next.Dj.ReadSuggestions();
        next.HomeScreen.Arrange();
        check(
            Join(next.HomeScreen.Shortcuts) == Join(home.Shortcuts)
                && Join(next.HomeScreen.ShownRecent) == Join(home.ShownRecent)
                && next.HomeScreen.ShownSuggestions.Count == 6
                && next.Dj.HasTodaysSuggestions,
            "the next start shows it at once, without asking Spotify"
        );
        next.HomeScreen.Reset();
        check(
            !File.Exists(ServiceSecret.GetFile("home"))
                && !File.Exists(ServiceSecret.GetFile("suggestions"))
                && next.HomeScreen.Shortcuts.Count == 0
                && next.Dj.Suggestions.Count == 0,
            "signing out deletes it"
        );
    }
}
