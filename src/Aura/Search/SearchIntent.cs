namespace Aura;

/// <summary>
/// What a sentence asks for, such as "rock of the 2000s" or "my songs by Bad Bunny". It only holds
/// what the words say. Spotify gives no mood for a song, so a mood looks for playlists with it.
/// </summary>
/// <param name="Mood">The words to look for in playlists.</param>
/// <param name="IsMine">Whether only the Liked Songs of the user count.</param>
internal sealed record SearchIntent(
    string Genre = "",
    int FromYear = 0,
    int ToYear = 0,
    string Mood = "",
    string Artist = "",
    bool IsMine = false
)
{
    // Every language of Aura together: people mix them, and few words mean different things.
    private static readonly string[] MinePhrases =
    [
        "mis canciones",
        "mi musica",
        "mis me gusta",
        "mis temas",
        "my songs",
        "my music",
        "my liked songs",
        "my tracks",
        "minhas musicas",
        "minha musica",
        "mes chansons",
        "ma musique",
        "mes titres",
        "meine songs",
        "meine musik",
        "meine lieder",
        "le mie canzoni",
        "la mia musica",
        "i miei brani",
    ];

    private static readonly string[] OwnWords = Split("my mis mi meine meinen mes minhas mie miei");

    private static readonly string[] MusicWords =
    [
        "musica",
        "musicas",
        "canciones",
        "cancion",
        "temas",
        "music",
        "songs",
        "tracks",
        "chansons",
        "musique",
        "titres",
        "lieder",
        "musik",
        "canzoni",
        "brani",
        "playlist",
        "playlists",
    ];

    private static readonly HashSet<string> LinkWords = Split(
            "de del la las el los para en y con mis algo of from the for by to in and some s "
                + "da do das dos di dei degli per e gli i anni du des le les pour annees von aus "
                + "den der die zum fur jahre jahren anos ano decada years year"
        )
        .ToHashSet();

    // The name that Spotify gives to each genre, and how people write it.
    private static readonly (string Genre, string[] Names)[] Genres =
    [
        ("rock en espanol", ["rock en espanol"]),
        ("indie rock", ["indie rock"]),
        ("hard rock", ["hard rock"]),
        ("punk rock", ["punk rock"]),
        ("pop rock", ["pop rock"]),
        ("latin pop", ["pop latino", "latin pop"]),
        ("k-pop", ["k pop", "kpop"]),
        ("hip hop", ["hip hop", "hiphop"]),
        ("drum and bass", ["drum and bass", "dnb"]),
        ("r&b", ["r b", "rnb", "r and b"]),
        ("heavy metal", ["heavy metal"]),
        ("rock", ["rock"]),
        ("pop", ["pop"]),
        ("rap", ["rap"]),
        ("reggaeton", ["reggaeton", "regueton", "reggaetton", "reguetton"]),
        ("reggae", ["reggae"]),
        (
            "electronic",
            [
                "electronica",
                "electronic",
                "electronique",
                "elektronisch",
                "elettronica",
                "eletronica",
            ]
        ),
        ("house", ["house"]),
        ("techno", ["techno", "tecno"]),
        ("trance", ["trance"]),
        ("dubstep", ["dubstep"]),
        ("trap", ["trap"]),
        ("metal", ["metal"]),
        ("punk", ["punk"]),
        ("indie", ["indie"]),
        ("alternative", ["alternativo", "alternativa", "alternative"]),
        ("grunge", ["grunge"]),
        ("jazz", ["jazz"]),
        ("blues", ["blues"]),
        ("soul", ["soul"]),
        ("funk", ["funk"]),
        ("disco", ["disco"]),
        ("country", ["country"]),
        ("folk", ["folk"]),
        ("classical", ["clasica", "classical", "classica", "classique", "klassik"]),
        ("salsa", ["salsa"]),
        ("bachata", ["bachata"]),
        ("merengue", ["merengue"]),
        ("cumbia", ["cumbia"]),
        ("vallenato", ["vallenato"]),
        ("flamenco", ["flamenco"]),
        ("tango", ["tango"]),
        ("bossa nova", ["bossa nova"]),
        ("samba", ["samba"]),
        ("ranchera", ["ranchera", "rancheras"]),
        ("corridos", ["corridos"]),
    ];

    private static readonly string[] Moods = Split(
        "entrenar gimnasio gym workout train training treinar academia entrainement "
            + "allenamento allenarsi correr running run courir laufen correre tranquilas "
            + "tranquila tranquilo calm chill relax relajante relajantes relajarme relajarse "
            + "relaxing calmas calma calmes calme ruhige entspannung tranquille rilassante "
            + "dormir sleep sleeping schlafen dormire estudiar study studying estudar etudier "
            + "lernen studiare concentrarme concentrarse focus trabajar work working trabalhar "
            + "travailler arbeiten lavorare fiesta party festa fete bailar dance dancing "
            + "dancar danser tanzen ballare tristes triste sad traurige tristi llorar alegres "
            + "alegre felices happy joyeuse frohliche allegre romanticas romantica romantic "
            + "romantiques romantische romantiche viajar conducir driving cocinar cooking"
    );

    private static string[] Split(string words) => words.Split(' ');

    internal bool HasYears => FromYear > 0;

    /// <returns>Null when the text looks like the name of something.</returns>
    /// <param name="findArtist">The known artist with that name, also misspelt, or null.</param>
    internal static SearchIntent Parse(string text, Func<string, string> findArtist)
    {
        string rest = " " + NameMatch.Normalize(text) + " ";
        bool isMine = Take(ref rest, MinePhrases) != null;
        string genre = "";
        foreach (var (known, spellings) in Genres)
            if (Take(ref rest, spellings) != null)
            {
                genre = known;
                break;
            }
        var (fromYear, toYear) = TakeYears(ref rest);
        var moods = new List<string>();
        while (Take(ref rest, Moods) is string found)
            moods.Add(found);
        string mood = string.Join(" ", moods);
        bool saysMusic = Take(ref rest, MusicWords) != null;
        // "My rock songs": the two words are apart.
        isMine |= saysMusic && Take(ref rest, OwnWords) != null;

        // "Rock", "1979" or "Dancing" alone are names. Two clues together are a request.
        int clues = (genre != "" ? 1 : 0) + (fromYear > 0 ? 1 : 0) + (mood != "" ? 1 : 0);
        string artist = "";
        string name = TrimLinks(rest);
        if (name != "")
        {
            artist = findArtist(name);
            // Words that nobody understands mean that this is a title.
            if (artist == null && !isMine)
                return null;
            artist ??= name;
        }
        bool isRequest = isMine || saysMusic && (clues > 0 || artist != "") || clues > 1;
        bool combinesArtist = artist != "" && clues > 0;
        return isRequest || combinesArtist
            ? new(genre, fromYear, toYear, mood, artist, isMine)
            : null;
    }

    /// <summary>Takes the first of these phrases out of the text.</summary>
    private static string Take(ref string rest, IEnumerable<string> phrases)
    {
        foreach (string phrase in phrases)
        {
            int place = rest.IndexOf(" " + phrase + " ", StringComparison.Ordinal);
            if (place < 0)
                continue;
            rest = rest.Remove(place, phrase.Length + 1);
            return phrase;
        }
        return null;
    }

    private static readonly Regex Decade = new(
        @" (?:los |anos |the |les annees |annees |anni |gli anni |den )?(?<year>(?:19|20)\d0|[1-9]0)(?: ?s| ?er)? "
    );
    private static readonly Regex SingleYear = new(@" (?<year>(?:19|20)\d\d) ");

    private static (int From, int To) TakeYears(ref string rest)
    {
        var decade = Decade.Match(rest);
        if (decade.Success)
        {
            int year = int.Parse(decade.Groups["year"].Value, CultureInfo.InvariantCulture);
            // "The 90s" are from 1990, and "the 20s" of today are from 2020.
            if (year < 100)
                year += year <= 20 ? 2000 : 1900;
            rest = rest.Remove(decade.Index, decade.Length).Insert(decade.Index, " ");
            return (year, year + 9);
        }
        var single = SingleYear.Match(rest);
        if (!single.Success)
            return default;
        rest = rest.Remove(single.Index, single.Length).Insert(single.Index, " ");
        int exact = int.Parse(single.Groups["year"].Value, CultureInfo.InvariantCulture);
        return (exact, exact);
    }

    /// <summary>Only the ends: "the" also belongs to the names of some artists.</summary>
    private static string TrimLinks(string rest)
    {
        var words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 0 && LinkWords.Contains(words[0]))
            words.RemoveAt(0);
        while (words.Count > 0 && LinkWords.Contains(words[^1]))
            words.RemoveAt(words.Count - 1);
        return string.Join(" ", words);
    }

    /// <summary>The filters that the search of Spotify documents.</summary>
    internal string BuildQuery()
    {
        var parts = new List<string>();
        if (Mood != "")
            parts.Add(Mood);
        if (Artist != "")
            parts.Add($"artist:\"{Artist}\"");
        if (Genre != "")
            // The search of playlists only understands words.
            parts.Add(Mood != "" ? Genre : $"genre:\"{Genre}\"");
        if (HasYears)
            parts.Add(FromYear == ToYear ? $"year:{FromYear}" : $"year:{FromYear}-{ToYear}");
        return string.Join(" ", parts);
    }

    /// <summary>What Aura understood, for example "Rock · 2000–2009".</summary>
    internal string Describe()
    {
        var parts = new List<string>();
        if (IsMine)
            parts.Add(Translate("Liked Songs"));
        if (Mood != "")
            parts.Add(string.Format(Translate("Playlists with “{0}”"), Mood));
        if (Genre != "")
            parts.Add(char.ToUpperInvariant(Genre[0]) + Genre[1..]);
        if (Artist != "")
            parts.Add(Artist);
        if (HasYears)
            parts.Add(FromYear == ToYear ? $"{FromYear}" : $"{FromYear}–{ToYear}");
        return string.Join("   ·   ", parts);
    }

    /// <param name="findGenres">The genres of an artist, by identifier.</param>
    internal List<Song> Filter(IEnumerable<Song> tracks, Func<string, string[]> findGenres)
    {
        string artist = NameMatch.Normalize(Artist);
        return tracks
            .Where(track =>
                (artist == "" || NameMatch.Normalize(track.Artist).Contains(artist))
                && (!HasYears || track.Year >= FromYear && track.Year <= ToYear)
                && (
                    Genre == ""
                    || findGenres(track.ArtistId)
                        .Any(genre =>
                            NameMatch.Normalize(genre).Contains(NameMatch.Normalize(Genre))
                        )
                )
            )
            .ToList();
    }
}
