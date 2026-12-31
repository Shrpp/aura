namespace Aura;

/// <summary>
/// Chooses the songs of a shuffle: from the whole list, not only from the part that is on screen,
/// and with both the ones the user plays often and the ones they seldom do.
/// </summary>
internal sealed partial class Player
{
    private const int ShuffledTracks = 40;
    private const int ListPageSize = 50;

    // Up to 250 songs in one press. The next presses go on until the list is known whole.
    private const int PagesPerShuffle = 5;
    private const int PagesPauseMs = 10000;
    private const int KnownListMs = 30 * 60000;

    /// <summary>Which songs the user plays often, and which sounded in the last hours.</summary>
    internal readonly record struct Habits(Func<Song, bool> IsFrequent, Func<Song, bool> IsRecent);

    /// <summary>The DJ is who learns the taste of the user.</summary>
    internal Func<Habits> ReadHabits { get; set; }

    /// <summary>Pages of a list, chosen at random, so that no part of it has an advantage.</summary>
    private sealed class ListPages(string path, long startedAt)
    {
        internal string Path { get; } = path;
        internal long StartedAt { get; } = startedAt;
        internal long ReadAt { get; set; } = -PagesPauseMs;
        internal int PageCount { get; set; }
        internal SortedDictionary<int, List<Song>> Pages { get; } = [];

        /// <summary>It gives the size of the list, but it only counts if it was chosen.</summary>
        internal List<Song> FirstPage { get; set; }
    }

    private ListPages _listPages;
    private Task _pagesReading = Task.CompletedTask;

    private async Task<List<Song>> ReadWholeSourceAsync(PlaybackSource source, int sessionEpoch)
    {
        string path = source.GetListPath();
        if (path == null)
            return source.Items;
        if (path == PlaybackSource.LikedPath)
        {
            var saved = IsTestMode ? LikedSongs.ReadSaved() : await Task.Run(LikedSongs.ReadSaved);
            if (saved?.Tracks is { Count: > 0 })
                return saved.Tracks;
        }
        // Several quick presses share the same requests.
        await _pagesReading;
        if (IsClosed || sessionEpoch != Spotify.SessionEpoch)
            return source.Items;
        if (_listPages?.Path != path || NowMs - _listPages.StartedAt > KnownListMs)
            _listPages = new(path, NowMs);
        var list = _listPages;
        if (NowMs - list.ReadAt >= PagesPauseMs)
        {
            _pagesReading = ReadPagesAsync(list);
            await _pagesReading;
        }
        // Without an answer from Spotify, what Aura already has is better than nothing.
        return list.Pages.Count == 0
            ? source.Items
            : list.Pages.Values.SelectMany(tracks => tracks).ToList();
    }

    private async Task ReadPagesAsync(ListPages list)
    {
        async Task<List<Song>> ReadAsync(int page)
        {
            var answer = await Spotify.TrySendAsync(
                $"{list.Path}?limit={ListPageSize}&offset={page * ListPageSize}"
            );
            if (answer == null)
                return null;
            list.PageCount = (GetNumber(answer, "total") + ListPageSize - 1) / ListPageSize;
            return SpotifyClient.ParseTracks(answer).ToList();
        }
        list.FirstPage ??= await ReadAsync(0);
        if (list.FirstPage == null)
            return;
        int[] missing = Enumerable
            .Range(0, list.PageCount)
            .Where(page => !list.Pages.ContainsKey(page))
            .ToArray();
        Random.Shared.Shuffle(missing);
        var chosen = missing.Take(PagesPerShuffle).ToList();
        var pages = await Task.WhenAll(
            chosen.Select(page => page == 0 ? Task.FromResult(list.FirstPage) : ReadAsync(page))
        );
        for (int i = 0; i < chosen.Count; i++)
            if (pages[i] != null)
                list.Pages[chosen[i]] = pages[i];
        list.ReadAt = NowMs;
    }

    /// <param name="offered">What was coming next, which goes last if there are other songs.</param>
    internal static List<Song> ShuffleTracks(
        IEnumerable<Song> songs,
        string currentId,
        IReadOnlyList<Song> offered,
        Habits? habits = null,
        int count = ShuffledTracks
    )
    {
        var pool = songs
            .Where(track => track.Id != currentId)
            .DistinctBy(track => track.Id)
            .ToArray();
        Random.Shared.Shuffle(pool);
        var offeredIds = offered.Select(track => track.Id).ToHashSet();
        // The order is stable, so each half stays at random.
        var frequent = new List<Song>();
        var others = new List<Song>();
        foreach (
            var track in pool.OrderBy(track =>
                offeredIds.Contains(track.Id) || habits?.IsRecent(track) == true
            )
        )
            (habits?.IsFrequent(track) == true ? frequent : others).Add(track);
        count = Math.Min(count, pool.Length);
        int frequentCount = CountFrequent(frequent.Count, others.Count, count);
        Song[] chosen = [.. frequent.Take(frequentCount), .. others.Take(count - frequentCount)];
        Random.Shared.Shuffle(chosen);
        return SeparateArtists(chosen, offered.FirstOrDefault()?.Id);
    }

    /// <summary>
    /// Follows the list, but neither kind takes over. A small group gives half of its songs at
    /// most while there are others, or the same ones would come out on every press.
    /// </summary>
    private static int CountFrequent(int frequent, int others, int count)
    {
        if (frequent == 0 || others == 0)
            return Math.Min(frequent, count);
        double share = Math.Clamp((double)frequent / (frequent + others), .3, .6);
        int wanted = Math.Min((int)Math.Round(count * share), (frequent + 1) / 2);
        int fromOthers = Math.Min(count - wanted, (others + 1) / 2);
        wanted = Math.Min(frequent, count - fromOthers);
        return Math.Max(wanted, count - others);
    }

    /// <summary>Two songs of an artist go together only when there is no other choice.</summary>
    private static List<Song> SeparateArtists(IEnumerable<Song> order, string avoidFirstId)
    {
        var waiting = order.ToList();
        var result = new List<Song>();
        while (waiting.Count > 0)
        {
            int next = waiting.FindIndex(track =>
                result.Count == 0
                    ? track.Id != avoidFirstId
                    : track.PrimaryArtist != result[^1].PrimaryArtist
            );
            next = Math.Max(0, next);
            result.Add(waiting[next]);
            waiting.RemoveAt(next);
        }
        return result;
    }
}
