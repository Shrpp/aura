namespace Aura;

/// <summary>
/// What the user reached from Search: a song, an artist, an album or a playlist. Only the text when they
/// pressed Enter and opened nothing.
/// </summary>
internal sealed record RecentSearch(
    string Text = "",
    Song Song = null,
    MediaItem Artist = null,
    MediaItem Playlist = null,
    MediaItem Album = null
)
{
    internal bool IsSameAs(RecentSearch other) =>
        Song?.Id == other.Song?.Id
        && Artist?.Id == other.Artist?.Id
        && Playlist?.Id == other.Playlist?.Id
        && Album?.Id == other.Album?.Id
        && string.Equals(Text, other.Text, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Versions before 0.33.4 only kept texts, and those lists are still read.</summary>
    internal static List<RecentSearch> ParseList(string json)
    {
        try
        {
            return (JsonNode.Parse(json) as JsonArray ?? [])
                .OfType<JsonNode>()
                .Select(node =>
                    node is JsonValue
                        ? new RecentSearch(node.ToString())
                        : node.Deserialize<RecentSearch>()
                )
                .ToList();
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next search.
            return [];
        }
    }
}
