using System.Net;

namespace Aura;

/// <summary>A shuffle takes songs from the whole list, and none has an advantage by its place.</summary>
internal sealed partial class MainWindow
{
    private sealed class LongListServer(int total) : HttpMessageHandler
    {
        internal readonly List<string> Paths = [];
        internal bool IsDown;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Paths.Add(request.RequestUri.AbsolutePath);
            if (IsDown)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            int offset = int.Parse(query["offset"] ?? "0");
            var items = Enumerable
                .Range(offset, Math.Clamp(total - offset, 0, 50))
                .Select(i => new
                {
                    item = new
                    {
                        uri = "spotify:track:n" + i,
                        name = "Song " + i,
                        artists = new[] { new { id = "x" + i % 40, name = "Artist " + i % 40 } },
                    },
                });
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { total, items })),
                }
            );
        }
    }

    private static void TestFairShuffle(Action<bool, string> check)
    {
        TestShuffleOdds(check);
        TestShuffleOfWholeList(check);
    }

    private static int GetPlace(Song song) => int.Parse(song.Id["spotify:track:n".Length..]);

    private static void TestShuffleOdds(Action<bool, string> check)
    {
        var songs = Enumerable
            .Range(0, 400)
            .Select(i => new Song("spotify:track:n" + i, "Song " + i, "Artist " + i % 60, 1000))
            .ToList();
        const int rounds = 2000;
        var counts = new int[songs.Count];
        var starts = new int[8];
        for (int round = 0; round < rounds; round++)
        {
            var order = Player.ShuffleTracks(songs, "", []);
            foreach (var song in order)
                counts[GetPlace(song)]++;
            starts[GetPlace(order[0]) / 50]++;
        }
        // Each song should come out 200 times and each eighth should start 250 times. These
        // limits are about six deviations away, so chance does not break the test.
        check(
            counts.All(count => count is > 115 and < 285)
                && starts.All(count => count is > 160 and < 340),
            "every song of the list has the same chance"
        );

        // The first 30 songs are the ones that the user plays often.
        var habits = new Player.Habits(song => GetPlace(song) < 30, song => GetPlace(song) < 5);
        var mixes = Enumerable
            .Range(0, 200)
            .Select(_ => Player.ShuffleTracks(songs, "", [], habits))
            .ToList();
        check(
            mixes.All(mix =>
                mix.Count == 40 && mix.Count(song => GetPlace(song) < 30) is >= 10 and <= 16
            ),
            "a mix has songs played often and others that seldom sound"
        );
        check(
            mixes.All(mix => mix.All(song => GetPlace(song) >= 5)),
            "what sounded a while ago waits while there are other songs"
        );
        check(
            mixes.SelectMany(mix => mix).Select(GetPlace).Distinct().Count() > 380,
            "the songs change from one mix to the next"
        );
        var mostlyFrequent = new Player.Habits(song => GetPlace(song) >= 8, _ => false);
        var first = Player.ShuffleTracks(songs, "", [], mostlyFrequent);
        var second = Player.ShuffleTracks(songs, "", first, mostlyFrequent);
        check(
            first.Count == 40
                && !first.Select(song => song.Id).Intersect(second.Select(song => song.Id)).Any(),
            "two mixes in a row repeat nothing in a long list"
        );
        foreach (int size in new[] { 1, 2, 7, 39, 41 })
        {
            var few = songs.Take(size).ToList();
            var habitsOfFew = new Player.Habits(song => GetPlace(song) % 3 == 0, _ => true);
            var order = Player.ShuffleTracks(few, "", few, habitsOfFew);
            check(
                order.Count == Math.Min(40, size) && order.Distinct().Count() == order.Count,
                $"a list of {size} gives all it can, without copies"
            );
        }
    }

    private static void TestShuffleOfWholeList(Action<bool, string> check)
    {
        var server = new LongListServer(1000);
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var player = window.Player;
        player.SetPlaybackState(CreateListSong("now", "Now"), 0, true);
        window.CurrentItem = new("long", "Long list", Count: 1000);
        foreach (var page in new[] { Page.Playlist, Page.Liked })
        {
            server.Paths.Clear();
            window.Page = page;
            window.Tracks.Clear();
            window.Tracks.AddRange(
                Enumerable
                    .Range(0, 50)
                    .Select(i => new Song("spotify:track:n" + i, "Song " + i, "A" + i, 1000))
            );
            window.HasMoreTracks = true;
            Pump(window.QueuePanel.ShuffleAsync());
            string path = page == Page.Liked ? "/v1/me/tracks" : "/v1/playlists/long/items";
            check(
                server.Paths.Count(sent => sent == path) is 5 or 6
                    && player.Upcoming.Count == 40
                    && player.Upcoming.Count(song => GetPlace(song) >= 50) >= 20,
                page + ": a shuffle reaches the songs that are not on screen"
            );
        }
        int asked = server.Paths.Count;
        for (int i = 0; i < 6; i++)
            Pump(window.QueuePanel.ShuffleAsync());
        check(server.Paths.Count == asked, "several quick presses ask Spotify nothing more");

        window.Page = Page.Home;
        window.Tracks.Clear();
        player.ClearShuffle();
        player.Source = new("Long list", "spotify:playlist:other", [CreateListSong("n1", "One")]);
        Pump(window.QueuePanel.ShuffleAsync());
        check(
            player.Upcoming.Count == 40 && player.Source.ListPath == "playlists/other/items",
            "from any page, it takes the whole list that plays"
        );

        server.IsDown = true;
        player.Source = new(
            "Far",
            "spotify:playlist:far",
            [
                CreateListSong("n1", "One"),
                CreateListSong("n2", "Two"),
                CreateListSong("n3", "Three"),
            ]
        );
        Pump(window.QueuePanel.ShuffleAsync());
        check(player.Upcoming.Count == 3, "without Spotify it uses the songs it has");

        var song = CreateListSong("now", "Now");
        check(
            SavedPlayback.Create(song, 0, [], "L", "me/tracks").ListPath == "me/tracks"
                && SavedPlayback.Create(song, 0, [], "L", "../me/x?y").ListPath == null
                && new PlaybackSource(
                    "C",
                    "spotify:playlist:37i9dQZEVXbMDoHDwVN2tF",
                    []
                ).GetListPath() == null,
            "the next start remembers the list, and only a valid address"
        );
    }
}
