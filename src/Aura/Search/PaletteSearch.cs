namespace Aura;

/// <summary>A row of a palette.</summary>
/// <param name="Song">The song of the row, if it is one.</param>
/// <param name="Item">The list or the artist of the row, with the page that shows it.</param>
internal sealed record PaletteEntry(
    string Name,
    string Detail,
    string Icon,
    Action Run,
    string Cover = null,
    string Keys = "",
    Song Song = null,
    MediaItem Item = null,
    Page Page = Page.Home
);

/// <summary>
/// Finds rows by name among what this PC knows. The palette of the window and the one over the
/// other apps share it. It is only in memory while one of them is open.
/// </summary>
internal sealed class PaletteSearch
{
    /// <summary>Songs never fill the whole palette, so that a setting is always close.</summary>
    private const int MaxSongs = 5;

    private List<Song> _songs = [];
    private string[][] _songWords = [];

    internal List<Song> Songs
    {
        get => _songs;
        set
        {
            _songs = value;
            _songWords = new string[value.Count][];
        }
    }

    /// <summary>How many of the first songs are the Liked Songs, in their order.</summary>
    internal int LikedCount { get; set; }

    /// <summary>Reads the songs of this PC in another thread. The window has to be the caller.</summary>
    /// <param name="nearby">Songs that are already in memory.</param>
    internal static async Task<(List<Song> Songs, int LikedCount)> ReadSongsAsync(
        LikedSongs likedSongs,
        Song[] nearby
    ) =>
        await Task.Run(() =>
        {
            var liked = likedSongs.ReadSaved()?.Tracks ?? [];
            var mixed = Dj.ReadSavedMusic()?.Groups.SelectMany(group => group.Tracks) ?? [];
            var known = liked.Concat(nearby).Concat(mixed).DistinctBy(track => track.Id).ToList();
            return (known, liked.DistinctBy(track => track.Id).Count());
        });

    /// <summary>The order is stable: first entries, songs and last entries that match as well.</summary>
    internal List<PaletteEntry> Find(
        string text,
        int room,
        List<PaletteEntry> first,
        List<PaletteEntry> last,
        Func<Song, int, PaletteEntry> createSongEntry
    )
    {
        List<(int Rank, Func<PaletteEntry> CreateRow)> RankAll(Func<PaletteName, int?> rank) =>
            [
                .. RankEntries(first, rank),
                .. RankSongs(rank, createSongEntry),
                .. RankEntries(last, rank),
            ];

        var found = RankAll(entry => NameMatch.Rank(entry.Name, entry.Detail, text));
        // Names with mistakes only fill the room that the good ones leave.
        if (found.Count < room)
        {
            string[] typed = NameMatch.SplitWords(text);
            found.AddRange(
                RankAll(entry =>
                    NameMatch.Rank(entry.Name, entry.Detail, text) == null
                        ? NameMatch.RankWithMistakes(entry.GetWords(), typed)
                        : null
                )
            );
        }
        return found
            .OrderBy(match => match.Rank)
            .Take(room)
            .Select(match => match.CreateRow())
            .ToList();
    }

    /// <summary>What the search compares. The words are prepared only if there are mistakes.</summary>
    private readonly record struct PaletteName(string Name, string Detail, Func<string[]> GetWords);

    private static IEnumerable<(int Rank, Func<PaletteEntry> CreateRow)> RankEntries(
        List<PaletteEntry> entries,
        Func<PaletteName, int?> rank
    )
    {
        foreach (var entry in entries)
            if (
                rank(new(entry.Name, entry.Detail, () => NameMatch.SplitWords(entry.Name)))
                is int place
            )
                yield return (place, () => entry);
    }

    private IEnumerable<(int Rank, Func<PaletteEntry> CreateRow)> RankSongs(
        Func<PaletteName, int?> rank,
        Func<Song, int, PaletteEntry> createSongEntry
    ) =>
        Songs
            .Select(
                (song, index) =>
                    (Rank: rank(new(song.Title, song.Artist, () => GetSongWords(index))), index)
            )
            .Where(match => match.Rank != null)
            .OrderBy(match => match.Rank)
            .Take(MaxSongs)
            .Select(match =>
                (
                    match.Rank.Value,
                    (Func<PaletteEntry>)(() => createSongEntry(Songs[match.index], match.index))
                )
            );

    /// <summary>Kept while the palette is open, because each key asks for all of them again.</summary>
    private string[] GetSongWords(int index)
    {
        var song = Songs[index];
        return _songWords[index] ??= NameMatch.SplitWords(song.Title + " " + song.Artist);
    }
}
