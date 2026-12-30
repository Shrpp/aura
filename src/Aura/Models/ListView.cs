namespace Aura;

internal enum ListSort
{
    Original,
    Title,
    Artist,
    Album,
    Added,
    Duration,
}

/// <summary>How the user wants to see a list. The list itself never changes.</summary>
internal sealed record ListView(
    string Text = "",
    string Artist = "",
    int Decade = 0,
    string Genre = "",
    ListSort Sort = ListSort.Original,
    bool IsDescending = false
)
{
    internal bool HasFilters => Artist != "" || Decade != 0 || Genre != "";

    /// <summary>Whether the list looks different, apart from the text that is being typed.</summary>
    internal bool IsRefined => HasFilters || Sort != ListSort.Original;

    internal static int GetDecade(Song track) => track.Year / 10 * 10;

    /// <param name="findGenres">The genres of an artist, by identifier.</param>
    internal List<Song> Apply(IReadOnlyList<Song> tracks, Func<string, string[]> findGenres)
    {
        var shown = tracks.Where(track =>
            (Text == "" || MatchesText(track, Text))
            && (Artist == "" || track.PrimaryArtist == Artist)
            && (Decade == 0 || GetDecade(track) == Decade)
            && (Genre == "" || findGenres(track.ArtistId).Contains(Genre))
        );
        var byText = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);
        shown = Sort switch
        {
            ListSort.Title => OrderBy(shown, track => track.Title, byText),
            ListSort.Artist => OrderBy(shown, track => track.Artist, byText),
            ListSort.Album => OrderBy(shown, track => track.Album, byText),
            // Spotify writes the dates so that their texts sort like the dates.
            ListSort.Added => OrderBy(shown, track => track.Added, StringComparer.Ordinal),
            ListSort.Duration => OrderBy(shown, track => track.Duration, Comparer<int>.Default),
            _ => shown,
        };
        return shown.ToList();
    }

    private IEnumerable<Song> OrderBy<TValue>(
        IEnumerable<Song> tracks,
        Func<Song, TValue> getValue,
        IComparer<TValue> comparer
    ) =>
        IsDescending
            ? tracks.OrderByDescending(getValue, comparer)
            : tracks.OrderBy(getValue, comparer);

    /// <summary>Ignores case and accents, so "cancion" also finds "Canción".</summary>
    internal static bool MatchesText(Song track, string text)
    {
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return new[] { track.Title, track.Artist, track.Album }.Any(field =>
            compare.IndexOf(field, text.Trim(), options) >= 0
        );
    }
}
