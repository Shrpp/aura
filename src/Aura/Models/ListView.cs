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

internal enum ListFilter
{
    Artist,
    Album,
    Era,
    Added,
    Length,
}

/// <summary>A value of a filter.</summary>
/// <param name="Value">How the filter compares it.</param>
/// <param name="Example">One of its songs, which has its name and its cover.</param>
internal sealed record FilterChoice(string Value, int Count, Song Example);

/// <summary>How the user wants to see a list. The list itself never changes.</summary>
internal sealed record ListView(
    string Text = "",
    ListSort Sort = ListSort.Original,
    bool IsDescending = false
)
{
    internal const string LastWeek = "week";
    internal const string LastMonth = "month";
    internal const string Short = "short";
    internal const string Medium = "medium";
    internal const string Long = "long";
    private const int ShortMs = 3 * 60000;
    private const int LongMs = 5 * 60000;

    /// <summary>
    /// A song has to fit every filter, and any of the values chosen in each one.
    /// </summary>
    internal (ListFilter Filter, string Value)[] Chosen { get; init; } = [];

    internal bool HasFilters => Chosen.Length > 0;

    /// <summary>Whether the list looks different, apart from the text that is being typed.</summary>
    internal bool IsRefined => HasFilters || Sort != ListSort.Original;

    internal string[] GetChosen(ListFilter filter) =>
        Chosen.Where(entry => entry.Filter == filter).Select(entry => entry.Value).ToArray();

    internal ListView Toggle(ListFilter filter, string value) =>
        this with
        {
            Chosen = Chosen.Contains((filter, value))
                ? Chosen.Where(entry => entry != (filter, value)).ToArray()
                : [.. Chosen, (filter, value)],
        };

    internal ListView Without(ListFilter filter) =>
        this with
        {
            Chosen = Chosen.Where(entry => entry.Filter != filter).ToArray(),
        };

    /// <summary>What a song is for a filter. It is nothing when Spotify did not say it.</summary>
    internal static string[] GetValues(Song track, ListFilter filter, DateTime today)
    {
        switch (filter)
        {
            case ListFilter.Artist:
                return track.PrimaryArtist == "" ? [] : [track.PrimaryArtist];
            case ListFilter.Album:
                return track.AlbumId == "" || track.Album == "" ? [] : [track.AlbumId];
            case ListFilter.Era:
                return track.Year == 0 ? [] : [$"{track.Year / 10 * 10}"];
            case ListFilter.Length:
                return
                [
                    track.Duration < ShortMs ? Short
                    : track.Duration <= LongMs ? Medium
                    : Long,
                ];
            default:
                if (TrackListScreen.ParseAdded(track.Added) is not DateTime day)
                    return [];
                string year = $"{day.Year}";
                return (today - day).Days switch
                {
                    < 7 => [LastWeek, LastMonth, year],
                    < 30 => [LastMonth, year],
                    _ => [year],
                };
        }
    }

    private IEnumerable<Song> Filter(IEnumerable<Song> tracks, DateTime today)
    {
        foreach (var group in Chosen.GroupBy(entry => entry.Filter, entry => entry.Value))
        {
            var values = group.ToHashSet();
            tracks = tracks.Where(track => GetValues(track, group.Key, today).Any(values.Contains));
        }
        return Text == "" ? tracks : tracks.Where(track => MatchesText(track, Text));
    }

    /// <summary>
    /// The values that the songs have, and how many songs are left with each one. The other filters
    /// count, so that no value leads to an empty list.
    /// </summary>
    internal List<FilterChoice> CountChoices(
        IReadOnlyList<Song> tracks,
        ListFilter filter,
        DateTime today
    )
    {
        var counts = new Dictionary<string, FilterChoice>();
        foreach (var track in Without(filter).Filter(tracks, today))
        foreach (string value in GetValues(track, filter, today))
            counts[value] = counts.TryGetValue(value, out var known)
                ? known with
                {
                    Count = known.Count + 1,
                }
                : new(value, 1, track);
        string[] order = [LastWeek, LastMonth, Short, Medium, Long];
        return filter is ListFilter.Artist or ListFilter.Album
            ? counts.Values.OrderByDescending(choice => choice.Count).ToList()
            : counts
                .Values.OrderBy(choice => (uint)Array.IndexOf(order, choice.Value))
                .ThenByDescending(choice => choice.Value, StringComparer.Ordinal)
                .ToList();
    }

    internal List<Song> Apply(IReadOnlyList<Song> tracks, DateTime today)
    {
        var shown = Filter(tracks, today);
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

    internal static bool MatchesText(Song track, string text) =>
        new[] { track.Title, track.Artist, track.Album }.Any(field => MatchesText(field, text));

    /// <summary>Ignores case and accents, so "cancion" also finds "Canción".</summary>
    internal static bool MatchesText(string field, string text)
    {
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        return CultureInfo.InvariantCulture.CompareInfo.IndexOf(field, text.Trim(), options) >= 0;
    }
}
