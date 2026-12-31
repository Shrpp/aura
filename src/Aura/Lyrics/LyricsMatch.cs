namespace Aura;

/// <summary>Decides whether some lyrics belong to a song and to the same edition of it.</summary>
internal static class LyricsMatch
{
    // Another edition of the same length has the same timings. A longer one does not.
    private const double MaxDurationDifference = 3;

    private static readonly Regex Notes = new(@"\s+-\s+.*$|\s*[\(\[][^\)\]]*[\)\]]");

    // Editions that are sung in another way or at another moment. A remaster, a deluxe album or a
    // guest artist are not here, because their lyrics are the same.
    private static readonly (string Name, Regex Pattern)[] Editions =
    [
        ("live", Create("live|en vivo|ao vivo|en directo|en concert|dal vivo")),
        ("acoustic", Create("acoustic|ac[uú]stic[ao]|acoustique|akustik|unplugged")),
        ("remix", Create("remix|rework|bootleg|nightcore|(club|dance|extended|dub) mix")),
        ("instrumental", Create("instrumental|karaoke")),
        ("speed", Create("sped up|speed up|slowed")),
        ("demo", Create("demo")),
        ("cover", Create("cover|a ?cappella|orchestral")),
        ("rerecorded", Create("re-?recorded|taylor['’]s version")),
    ];

    // "Live Through This" is a studio album, so the word alone is not enough here.
    private static readonly Regex LiveAlbum = Create(
        "live (at|in|from|on)|en vivo|ao vivo|en directo|dal vivo"
    );

    private static Regex Create(string words) => new($@"\b({words})\b", RegexOptions.IgnoreCase);

    internal static string GetArtist(Song track) =>
        track.Lead.Length == 0 ? track.Artist.Split(", ")[0] : track.Lead;

    /// <summary>Removes edition notes, such as "Remastered 2011" or "feat. Someone".</summary>
    internal static string GetBaseTitle(string title)
    {
        string result = Notes.Replace(title, "");
        return string.IsNullOrWhiteSpace(result) ? title : result.Trim();
    }

    internal static bool IsSameEdition(Song track, string title, string album) =>
        GetEdition(track.Title, track.Album) == GetEdition(title, album);

    internal static bool IsSameSong(
        Song track,
        string title,
        string artist,
        string album,
        double seconds
    ) =>
        Simplify(title) == Simplify(track.Title)
        && Simplify(artist).Contains(Simplify(GetArtist(track)))
        && GetDifference(track, seconds) <= MaxDurationDifference
        && IsSameEdition(track, title, album);

    internal static bool IsSameAlbum(Song track, string album) =>
        track.Album.Length > 0 && Simplify(album) == Simplify(track.Album);

    /// <summary>Seconds between the two lengths, or zero when the length is not known.</summary>
    internal static double GetDifference(Song track, double seconds) =>
        track.Duration <= 0 ? 0 : Math.Abs(seconds - track.Duration / 1000.0);

    /// <summary>The kind of version that the notes of the title name, or nothing.</summary>
    internal static string GetEdition(string title, string album)
    {
        string notes = string.Concat(Notes.Matches(title).Select(match => match.Value));
        var names = Editions
            .Where(edition => edition.Pattern.IsMatch(notes))
            .Select(edition => edition.Name)
            .ToHashSet();
        if (LiveAlbum.IsMatch(album))
            names.Add("live");
        // Two remixes of a song only share the lyrics if they are the same remix.
        if (names.Contains("remix"))
            names.Add(KeepLetters(notes));
        return string.Join("|", names.Order(StringComparer.Ordinal));
    }

    private static string Simplify(string text) => KeepLetters(GetBaseTitle(text));

    private static string KeepLetters(string text) =>
        string.Concat(
            text.Normalize(NormalizationForm.FormD)
                .Where(char.IsLetterOrDigit)
                .Select(char.ToLowerInvariant)
        );
}
