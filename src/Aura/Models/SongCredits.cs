namespace Aura;

/// <summary>
/// What Spotify tells other programs about who made a song. Writers and producers only appear
/// in its own application.
/// </summary>
/// <param name="Artists">Everyone who performs the song, with the identifier of their page.</param>
internal sealed record SongCredits(
    List<MediaItem> Artists,
    string Released,
    string Label,
    string Copyright,
    string Recording
)
{
    /// <param name="album">Answer of the album, which brings its first songs.</param>
    internal static SongCredits Parse(JsonNode album, Song song)
    {
        string songId = song.Id.Split(':')[^1];
        var tracks = album?["tracks"]?["items"] as JsonArray ?? [];
        var track = tracks.FirstOrDefault(item => GetText(item, "id") == songId)
            ?? tracks.FirstOrDefault(item => GetText(item, "name") == song.Title);
        var artists = (track?["artists"] as JsonArray ?? [])
            .Select(artist => new MediaItem(GetText(artist, "id"), GetText(artist, "name")))
            .Where(artist => artist.Name != "")
            .ToList();
        return new(
            artists,
            GetText(album, "release_date"),
            GetText(album, "label"),
            GetRight(album, "C"),
            GetRight(album, "P")
        );
    }

    private static string GetRight(JsonNode album, string type)
    {
        var rights = (album?["copyrights"] as JsonArray ?? [])
            .Where(right => GetText(right, "type") == type)
            // Some texts repeat the symbol that Aura already shows.
            .Select(right => Regex.Replace(GetText(right, "text"), @"^\s*(\([CP]\)|©|℗)\s*", ""))
            .Where(text => text != "")
            .Distinct();
        return string.Join("\n", rights);
    }

    /// <summary>Old albums only have the year, or the year and the month.</summary>
    internal static string FormatDate(string date, CultureInfo culture)
    {
        string format = date.Length switch
        {
            10 => "D",
            7 => "Y",
            _ => "",
        };
        string pattern = date.Length == 10 ? "yyyy-MM-dd" : "yyyy-MM";
        if (
            format == ""
            || !DateTime.TryParseExact(
                date,
                pattern,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var day
            )
        )
            return date;
        return format == "D" ? day.ToString("d MMM yyyy", culture) : day.ToString("Y", culture);
    }
}
