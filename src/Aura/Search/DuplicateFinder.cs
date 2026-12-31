namespace Aura;

/// <summary>A song in its place of the playlist.</summary>
/// <param name="Position">From zero, counting also what Aura cannot show, such as local files.</param>
internal sealed record PlaylistRow(Song Song, int Position);

/// <param name="IsExact">Every row is the same song of Spotify, not only the same recording.</param>
internal sealed record DuplicateGroup(bool IsExact, List<PlaylistRow> Rows)
{
    /// <summary>
    /// The later copies of a song that is there more than once. Two releases of a recording both
    /// stay until the user says otherwise.
    /// </summary>
    internal IEnumerable<PlaylistRow> ExtraCopies =>
        Rows.GroupBy(row => row.Song.Id).SelectMany(copies => copies.Skip(1));
}

/// <summary>
/// Finds the songs that a playlist has more than once: the same one of Spotify, or the same
/// recording by its code. Titles that look alike are never enough.
/// </summary>
internal static class DuplicateFinder
{
    private static readonly Regex Remaster = new(
        @"\b(remaster|remasteri[sz]ed|remasterizad[oa]|remasterisé|rimasterizzat[oa])",
        RegexOptions.IgnoreCase
    );

    internal static List<DuplicateGroup> Find(IEnumerable<PlaylistRow> rows) =>
        rows.GroupBy(row => GetKey(row.Song))
            .Select(group => group.ToList())
            .Where(group => group.Count > 1)
            .Select(group => new DuplicateGroup(
                group.All(row => row.Song.Id == group[0].Song.Id),
                group
            ))
            .ToList();

    /// <summary>
    /// Some labels give the code of the original to a remix, a concert or a remaster, so the title
    /// has to name the same edition too.
    /// </summary>
    private static string GetKey(Song song) =>
        song.Isrc == ""
            ? song.Id
            : string.Join(
                '|',
                song.Isrc,
                LyricsMatch.GetEdition(song.Title, ""),
                Remaster.IsMatch(song.Title)
            );
}
