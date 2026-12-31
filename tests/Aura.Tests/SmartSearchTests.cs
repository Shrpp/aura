using System.Net;

namespace Aura;

/// <summary>Names with mistakes and sentences. Nothing here uses the Internet.</summary>
internal sealed partial class MainWindow
{
    private static readonly Dictionary<string, string> KnownArtists = new[]
    {
        "The Weeknd",
        "Bad Bunny",
        "Billie Eilish",
        "Travis Scott",
        "Beyoncé",
        "Drake",
        "AC/DC",
    }.ToDictionary(NameMatch.Normalize);

    private sealed class QueryServer : HttpMessageHandler
    {
        internal readonly List<string> Queries = [];
        internal bool RejectsFilters;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["q"];
            Queries.Add(query);
            bool isEmpty = RejectsFilters && query.Contains(':');
            string text = isEmpty
                ? "{}"
                : """{"tracks":{"items":[{"uri":"spotify:track:T","name":"Song"}]},"albums":{"items":[{"id":"L","name":"Record","artists":[{"name":"Sail"}]}]}}""";
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
            );
        }
    }

    private static void TestSmartSearch(Action<bool, string> check, string dir)
    {
        TestTypingMistakes(check);
        TestIntents(check);
        TestInterpretedSearch(check, dir);
        TestPaletteMistakes(check);
    }

    private static void TestTypingMistakes(Action<bool, string> check)
    {
        check(
            NameMatch.Normalize("  Beyoncé — Déjà Vu! ") == "beyonce deja vu"
                && NameMatch.Normalize("Don't Stop") == "dont stop",
            "names are compared without case, accents or punctuation"
        );
        (string Typed, string Name)[] examples =
        [
            ("the weknd", "The Weeknd"),
            ("bad buny", "Bad Bunny"),
            ("billie elish", "Billie Eilish"),
            ("travsi scott", "Travis Scott"),
            ("beyonnce", "Beyoncé"),
        ];
        check(
            examples.All(example =>
                NameMatch.Correct(example.Typed, KnownArtists) == example.Name
                && NameMatch.RankWithMistakes(
                    NameMatch.SplitWords(example.Name),
                    NameMatch.SplitWords(example.Typed)
                ) >= NameMatch.FirstRankWithMistakes
            ),
            "missing, extra and swapped letters still find the artist"
        );
        check(
            NameMatch.Correct("bad bunny", KnownArtists) == null
                && NameMatch.Correct("travis scot", KnownArtists) == null
                && NameMatch.Correct("bad bu", KnownArtists) == null
                && NameMatch.Correct("dra", KnownArtists) == null
                && NameMatch.Correct("queen", KnownArtists) == null,
            "a right, unfinished or different name is not corrected"
        );
        check(
            NameMatch.RankWithMistakes(["bad", "bunny"], ["bad", "buny"])
                < NameMatch.RankWithMistakes(["bud", "bonnie"], ["bud", "bunny"])
                || NameMatch.RankWithMistakes(["bud", "bonnie"], ["bud", "bunny"]) == null,
            "fewer mistakes go first"
        );
        check(
            NativeEngine.CountTypingMistakes(new string('a', 40), "a") == -1
                && NativeEngine.CountTypingMistakes("", "abc") == 3,
            "the engine rejects words that are too long"
        );
    }

    private static void TestIntents(Action<bool, string> check)
    {
        static string FindArtist(string name) =>
            KnownArtists.GetValueOrDefault(NameMatch.Normalize(name))
            ?? NameMatch.Correct(name, KnownArtists);
        static SearchIntent Parse(string text) => SearchIntent.Parse(text, FindArtist);
        (string Text, SearchIntent Expected)[] sentences =
        [
            ("Música para entrenar", new(Mood: "entrenar")),
            ("Rock de los 2000", new("rock", 2000, 2009)),
            ("Reguetón de los 2010", new("reggaeton", 2010, 2019)),
            ("Mis canciones de Bad Bunny", new(Artist: "Bad Bunny", IsMine: true)),
            ("Canciones tranquilas", new(Mood: "tranquilas")),
            ("Electrónica de los 90", new("electronic", 1990, 1999)),
            ("80s rock", new("rock", 1980, 1989)),
            ("canciones de billie elish de 2019", new("", 2019, 2019, Artist: "Billie Eilish")),
            ("mis canciones de rock de los 90", new("rock", 1990, 1999, IsMine: true)),
            ("rock der 80er", new("rock", 1980, 1989)),
            ("chansons tristes", new(Mood: "tristes")),
        ];
        foreach (var (text, expected) in sentences)
            check(Parse(text) == expected, $"understands “{text}”");
        string[] names =
        [
            "Rock and Roll",
            "Rock",
            "1979",
            "Summer of 69",
            "Bad Bunny",
            "Dancing Queen",
            "Canción de cuna",
            "Disco Inferno",
            "Music",
            "Work",
        ];
        foreach (string name in names)
            check(Parse(name) == null, $"“{name}” is a name, not a request");
        check(
            Parse("Rock de los 2000").BuildQuery() == "genre:\"rock\" year:2000-2009"
                && Parse("Música para entrenar").BuildQuery() == "entrenar"
                && Parse("canciones de Drake de 2015").BuildQuery() == "artist:\"Drake\" year:2015",
            "a request uses the filters of Spotify, and a mood stays as words"
        );
        Song[] songs =
        [
            new("a", "One", "Bad Bunny", 1000, ArtistId: "x", Year: 2018),
            new("b", "Two", "Bad Bunny, Drake", 1000, ArtistId: "x", Year: 2022),
            new("c", "Three", "Sail", 1000, ArtistId: "y", Year: 2018),
        ];
        string[] FindGenres(string artist) => artist == "x" ? ["Reggaeton", "trap latino"] : [];
        check(
            Parse("mis canciones de bad bunny").Filter(songs, FindGenres).Count == 2
                && Parse("my reggaeton songs of the 2010s").Filter(songs, FindGenres).Single().Id
                    == "a"
                && Parse("my songs metal").Filter(songs, FindGenres).Count == 0,
            "the liked songs are filtered only with what is known about them"
        );
    }

    private static void TestInterpretedSearch(Action<bool, string> check, string dir)
    {
        var server = new QueryServer();
        using var window = new MainWindow(true, false, new SpotifyClient(server));
        window.ClientSize = new(1170, 758);
        window.Motion.IsEnabled = false;
        var search = window.SearchScreen;
        foreach (var (key, name) in KnownArtists)
            window.KnownMusic.Artists[key] = name;
        void Search(string text)
        {
            server.Queries.Clear();
            window.InputBox.Text = text;
            Pump(search.SubmitAsync());
        }
        window.Navigate(Page.Search);
        Search("bad buny");
        check(
            server.Queries.SequenceEqual(["Bad Bunny"])
                && search.CorrectedQuery == "Bad Bunny"
                && window.InputBox.Text == "bad buny",
            "a misspelt artist is corrected with one request"
        );
        SaveReportSnapshot(window, dir, "search-corrected", new(1170, 758));
        server.Queries.Clear();
        search.SearchLiterally();
        Eventually(() => server.Queries.Count == 1 && !window.IsLoadingTracks);
        check(
            server.Queries.SequenceEqual(["bad buny"]) && search.CorrectedQuery == null,
            "the user can search for what they typed"
        );

        Search("rock de los 2000");
        check(
            server.Queries.SequenceEqual(["genre:\"rock\" year:2000-2009"])
                && window.Tracks.Count == 1
                && search.FoundAlbums.Single().Info == "Sail",
            "a sentence becomes one request with filters, and albums come in it"
        );
        SaveReportSnapshot(window, dir, "search-intent-compact", new(880, 610));
        server.RejectsFilters = true;
        Search("rock de los 90");
        check(
            server.Queries.Count == 2
                && server.Queries[1] == "rock de los 90"
                && search.Intent == null,
            "if the filters find nothing, the plain words are searched"
        );
        server.RejectsFilters = false;

        Search("musica para entrenar");
        bool showsLists = search.Filter == SearchScreen.SearchFilter.Playlists;
        Search("queen");
        check(
            showsLists && search.Filter == SearchScreen.SearchFilter.All,
            "a mood opens the playlists, and the next name shows everything again"
        );

        window.KnownMusic.ReadLikedTracks = () =>
            [new("spotify:track:a", "One", "Bad Bunny", 1000)];
        Search("mis canciones de bad bunny");
        bool isLocal = server.Queries.Count == 0 && window.Tracks.Count == 1;
        window.KnownMusic.ReadLikedTracks = () => [];
        Search("mis canciones de drake");
        check(
            isLocal && server.Queries.SequenceEqual(["mis canciones de drake"]),
            "the liked songs are searched on this PC, or in Spotify if they are not here"
        );
        SaveReportSnapshot(window, dir, "search-needs-liked", new(1170, 758));
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static void TestPaletteMistakes(Action<bool, string> check)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.FillWithDemoMusic();
        window.Motion.IsEnabled = false;
        window.ToggleOverlay(Overlay.Palette);
        window.QuickPalette.PaletteSongs = Enumerable
            .Range(0, 10000)
            .Select(i => new Song("spotify:track:" + i, "Invented song " + i, "Artist " + i, 1000))
            .Append(new("spotify:track:x", "Midnight Harbour", "Paper Boats", 1000))
            .ToList();
        var watch = Stopwatch.StartNew();
        window.InputBox.Text = "midnigth harbor";
        window.QuickPalette.FindInPalette();
        double first = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        window.QuickPalette.FindInPalette();
        double next = watch.Elapsed.TotalMilliseconds;
        Console.WriteLine(
            $"palette with mistakes, 10000 songs: {first:0.0} ms, then {next:0.0} ms"
        );
        check(
            window.QuickPalette.PaletteRows[0].Name == "Midnight Harbour" && next < 250,
            "the palette finds a misspelt song among ten thousand"
        );
        window.CloseOverlay();
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
