namespace Aura;

/// <summary>The requests and replies of LRCLIB, which other services copy.</summary>
internal static class LrclibFormat
{
    internal static string BuildExactPath(Song track)
    {
        string path =
            "get?track_name="
            + Uri.EscapeDataString(track.Title)
            + "&artist_name="
            + Uri.EscapeDataString(LyricsMatch.GetArtist(track));
        if (track.Album.Length > 0)
            path += "&album_name=" + Uri.EscapeDataString(track.Album);
        if (track.Duration > 0)
            path += "&duration=" + Math.Max(1, (int)Math.Round(track.Duration / 1000.0));
        return path;
    }

    internal static string BuildSearchPath(Song track) =>
        "search?track_name="
        + Uri.EscapeDataString(LyricsMatch.GetBaseTitle(track.Title))
        + "&artist_name="
        + Uri.EscapeDataString(LyricsMatch.GetArtist(track));

    /// <summary>The best timed lyrics for the same song, artist and length, or null.</summary>
    internal static JsonNode ChooseMatch(Song track, JsonArray matches) =>
        (matches ?? [])
            .Where(match => GetText(match, "syncedLyrics") != "" && IsSameSong(track, match))
            .OrderByDescending(HasWordTimings)
            .ThenByDescending(match => LyricsMatch.IsSameAlbum(track, GetText(match, "albumName")))
            .ThenBy(match => LyricsMatch.GetDifference(track, GetSeconds(match)))
            .FirstOrDefault();

    internal static bool IsSameSong(Song track, JsonNode entry) =>
        LyricsMatch.IsSameSong(
            track,
            GetText(entry, "trackName"),
            GetText(entry, "artistName"),
            GetText(entry, "albumName"),
            GetSeconds(entry)
        );

    private static double GetSeconds(JsonNode entry) => entry["duration"]?.GetValue<double>() ?? 0;

    private static bool HasWordTimings(JsonNode entry) =>
        entry["hasWordSync"]?.GetValue<bool>() == true;

    internal static LyricsResult ReadEntry(JsonNode entry)
    {
        if (entry["instrumental"]?.GetValue<bool>() == true)
            return new(new(), true);
        if (HasWordTimings(entry))
        {
            var words = LyricsFile.Parse(GetText(entry, "lyricsfile"));
            if (words.Lines.Length > 0)
                return new(words, false);
        }
        var timed = Lyrics.Parse(GetText(entry, "syncedLyrics"));
        return new(
            timed.Times.Length > 0 ? timed : Lyrics.Parse(GetText(entry, "plainLyrics")),
            false
        );
    }
}
