using System.Net;

namespace Aura;

/// <summary>The whole list of Liked Songs, read without the user scrolling to the end.</summary>
internal sealed partial class MainWindow
{
    private sealed class LikedServer : HttpMessageHandler
    {
        public readonly List<int> Songs = [];
        public readonly List<int> Offsets = [];
        public Action<int> BeforeAnswer = _ => { };

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            int offset = int.Parse(request.RequestUri.Query.Split("offset=")[1]);
            Offsets.Add(offset);
            BeforeAnswer(offset);
            string text = JsonSerializer.Serialize(
                new
                {
                    total = Songs.Count,
                    next = offset + 50 < Songs.Count ? "more" : null,
                    items = Songs
                        .Skip(offset)
                        .Take(50)
                        .Select(i => new
                        {
                            added_at = "2026-01-01T00:00:00Z",
                            track = new { uri = "spotify:track:s" + i, name = "Song " + i },
                        }),
                }
            );
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
            );
        }
    }

    private static void TestLikedReader(Action<bool, string> check)
    {
        static LikedServer CreateServer()
        {
            var server = new LikedServer();
            server.Songs.AddRange(Enumerable.Range(0, 1130));
            return server;
        }
        static bool IsWhole(List<Song> tracks, LikedServer server) =>
            tracks
                .Select(track => track.Id)
                .SequenceEqual(server.Songs.Select(i => "spotify:track:s" + i));

        var server = CreateServer();
        using (var window = new MainWindow(true, testApi: new SpotifyClient(server)))
        {
            window.Navigate(Page.Liked);
            int completed = 0;
            window.LikedReader.Completed += () => completed++;
            Pump(window.LikedReader.ReadAsync());
            check(
                completed == 1
                    && IsWhole(window.Tracks, server)
                    && !window.HasMoreTracks
                    && server.Offsets.Count <= 24,
                "opening Liked Songs brings the whole list without scrolling"
            );
        }

        server = CreateServer();
        using (var window = new MainWindow(true, testApi: new SpotifyClient(server)))
        {
            List<Song> read = null;
            window.LikedReader.Advanced += progress => read = progress.Tracks;
            server.BeforeAnswer = offset =>
            {
                // One song is liked on the phone, and a heart of Aura is pressed.
                if (offset == 200 && server.Songs.Count == 1130)
                    server.Songs.Insert(0, 5000);
                if (offset == 400 && server.Songs[1] == 0)
                {
                    server.Songs.Remove(0);
                    window.LikedReader.Apply(
                        new("spotify:track:s0", "", "", 0),
                        new("spotify:track:s0", false)
                    );
                }
            };
            Pump(window.LikedReader.ReadAsync());
            check(
                IsWhole(read, server) && server.Offsets.Count <= 27,
                "songs saved and removed during the reading leave no gaps and do not start it again"
            );
        }

        server = CreateServer();
        using (var window = new MainWindow(true, testApi: new SpotifyClient(server)))
        {
            window.LikedReader.Advanced += progress =>
            {
                if (progress.Offset > 1000)
                    window.Spotify.Forget();
            };
            Pump(window.LikedReader.ReadAsync());
        }
        int before = server.Offsets.Count;
        using (var window = new MainWindow(true, testApi: new SpotifyClient(server)))
        {
            List<Song> read = null;
            window.LikedReader.Advanced += progress => read = progress.Tracks;
            Pump(window.LikedReader.ReadAsync());
            check(
                before >= 21 && server.Offsets.Count - before <= 4 && IsWhole(read, server),
                "a reading that was cut goes on where it was"
            );
        }

        var songs = server.Songs.Select(i => CreateListSong("s" + i, "Song " + i)).ToList();
        using var likes = new LikedSongs(new SpotifyClient(server), true, () => null, () => []);
        Pump(likes.SaveAsync(songs.Count, songs));
        Pump(likes.UpdateSavedAsync(songs[7], new(songs[7].Id, false)));
        bool isRemoved =
            likes.ReadSaved() is { Total: 1129 } less && less.Tracks.All(s => s.Id != songs[7].Id);
        Pump(likes.UpdateSavedAsync(songs[7], new(songs[7].Id, true)));
        check(
            isRemoved
                && likes.ReadSaved() is { Total: 1130 } saved
                && saved.Tracks.Count == 1130
                && saved.Tracks[0].Id == songs[7].Id,
            "a pressed heart changes the list of this PC too"
        );
        TestSavedLikedPage(check, songs.Count);
        MeasureLiked(likes);
        likes.ForgetSaved();

        TestWholeLikedInMix(check);
    }

    /// <summary>The list of this PC arrives after the page is open.</summary>
    private static void TestSavedLikedPage(Action<bool, string> check, int count)
    {
        // Only a window that is not for tests reads the files of its profile, which is temporary.
        using var window = new MainWindow();
        window.Page = Page.Liked;
        var reading = window.TrackListScreen.RestoreSavedLikedAsync();
        bool isWaiting = window.IsLoadingTracks && window.Tracks.Count == 0;
        Pump(reading);
        check(
            isWaiting && reading.Result && !window.IsLoadingTracks && window.Tracks.Count == count,
            "Liked Songs opens at once and its songs arrive from this PC"
        );
        window.Tracks.Clear();
        reading = window.TrackListScreen.RestoreSavedLikedAsync();
        window.Page = Page.Home;
        window.PageGeneration++;
        Pump(reading);
        check(
            !reading.Result && window.Tracks.Count == 0,
            "the songs do not appear in the page that opened meanwhile"
        );
    }

    /// <summary>With texts as long as those of Spotify.</summary>
    private static List<Song> CreateManySongs(int count) =>
        Enumerable
            .Range(0, count)
            .Select(i => new Song(
                $"spotify:track:{i:D22}",
                $"Song with a usual title {i}",
                $"Artist {i % 900}, Guest {i % 300}",
                200000,
                $"https://i.scdn.co/image/{i % 4000:D40}",
                $"Album with a name {i % 4000}",
                $"{i % 4000:D22}",
                $"{i % 900:D22}",
                $"Artist {i % 900}",
                $"ISRC{i:D8}",
                "",
                2015,
                "2026-01-01T00:00:00Z"
            ))
            .ToList();

    private static void MeasureLiked(LikedSongs likes)
    {
        var songs = CreateManySongs(6700);
        Pump(likes.SaveAsync(songs.Count, songs));
        songs = null;
        // The first time also counts what .NET prepares to read the file.
        likes.ReadSaved();
        long before = GC.GetTotalMemory(true);
        var clock = Stopwatch.StartNew();
        var saved = likes.ReadSaved();
        long elapsed = clock.ElapsedMilliseconds;
        long size = GC.GetTotalMemory(true) - before;
        Console.WriteLine($"6,700 Liked Songs: read in {elapsed} ms, {size >> 10} KB in memory");
        GC.KeepAlive(saved);
    }

    private static void TestWholeLikedInMix(Action<bool, string> check)
    {
        var liked = Enumerable
            .Range(0, 6700)
            .Select(i => CreateListSong("l" + i, "Liked " + i) with { Lead = "Artist " + i % 900 })
            .ToList();
        var often = Enumerable
            .Range(0, 100)
            .Select(i => CreateListSong("t" + i, "Top " + i) with { Lead = "Top " + i % 40 })
            .ToList();
        var mixer = new DjMixer(new Random(1));
        mixer.AddKnown(often, 2.6);
        mixer.AddLiked(liked);
        var taste = new ListeningTaste();
        _ = mixer.Build(DjLevel.Familiar, taste, 1, DateTimeOffset.UtcNow);
        var clock = Stopwatch.StartNew();
        var mixes = Enumerable
            .Range(0, 10)
            .SelectMany(_ =>
                mixer.Build(DjLevel.Familiar, taste, DjMixer.SessionLength, DateTimeOffset.UtcNow)
            )
            .ToList();
        Console.WriteLine($"mix from 6,800 songs: {clock.ElapsedMilliseconds / 10} ms");
        int frequent = mixes.Count(track => track.Title.StartsWith("Top"));
        var old = mixes.Where(track => track.Title.StartsWith("Liked")).DistinctBy(t => t.Id);
        check(
            mixer.Count == 6800 && frequent is > 80 and < 280 && old.Count() > 120,
            $"the DJ draws from every Liked Song and keeps what the user plays most ({frequent} of 400)"
        );
    }
}
