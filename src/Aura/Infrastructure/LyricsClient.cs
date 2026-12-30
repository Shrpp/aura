namespace Aura;

/// <summary>Finds lyrics in LRCLIB, a free service that needs no account or key.</summary>
internal static class LyricsClient
{
    private const string Service = "https://lrclib.net/api/";
    private const string UserAgent = "AuraWindows/0.25.1";

    // Another edition of the same length has the same timings. A longer one does not.
    private const double MaxDurationDifference = 3;

    private static readonly HttpClient Http = new(
        new HttpClientHandler { AllowAutoRedirect = false }
    )
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 4 * 1024 * 1024,
    };

    internal readonly record struct Result(Lyrics Lyrics, bool IsInstrumental);

    internal static async Task<Result> FindAsync(
        Song track,
        bool acceptsOtherVersions,
        CancellationToken cancellationToken
    )
    {
        var exact = await ReadAsync(BuildExactPath(track), cancellationToken);
        var best = exact == null ? default : ReadEntry(exact);
        bool isGood = best.IsInstrumental || best.Lyrics?.Times.Length > 0;
        if (!isGood && acceptsOtherVersions)
        {
            var matches = await ReadAsync(BuildSearchPath(track), cancellationToken);
            var other = ChooseMatch(track, matches as JsonArray);
            if (other != null)
                best = ReadEntry(other);
        }
        return best.Lyrics == null ? new(new(), false) : best;
    }

    private static async Task<JsonNode> ReadAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Service + path);
        request.Headers.UserAgent.ParseAdd(UserAgent);
        using var response = await Http.SendAsync(request, cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>Fails when the service cannot answer.</summary>
    internal static Task CheckAsync() =>
        ReadAsync("search?track_name=a&artist_name=a", CancellationToken.None);

    private static string GetArtist(Song track) =>
        track.Lead.Length == 0 ? track.Artist.Split(", ")[0] : track.Lead;

    internal static string BuildExactPath(Song track)
    {
        string path =
            "get?track_name="
            + Uri.EscapeDataString(track.Title)
            + "&artist_name="
            + Uri.EscapeDataString(GetArtist(track));
        if (track.Album.Length > 0)
            path += "&album_name=" + Uri.EscapeDataString(track.Album);
        if (track.Duration > 0)
            path += "&duration=" + Math.Max(1, (int)Math.Round(track.Duration / 1000.0));
        return path;
    }

    internal static string BuildSearchPath(Song track) =>
        "search?track_name="
        + Uri.EscapeDataString(GetBaseTitle(track.Title))
        + "&artist_name="
        + Uri.EscapeDataString(GetArtist(track));

    /// <summary>Removes edition notes, such as "Remastered 2011" or "feat. Someone".</summary>
    internal static string GetBaseTitle(string title)
    {
        string result = Regex.Replace(title, @"\s+-\s+.*$", "");
        result = Regex.Replace(result, @"\s*[\(\[][^\)\]]*[\)\]]", "");
        return string.IsNullOrWhiteSpace(result) ? title : result.Trim();
    }

    private static string Simplify(string text) =>
        string.Concat(
            GetBaseTitle(text)
                .Normalize(NormalizationForm.FormD)
                .Where(char.IsLetterOrDigit)
                .Select(char.ToLowerInvariant)
        );

    /// <summary>The best timed lyrics for the same song, artist and length, or null.</summary>
    internal static JsonNode ChooseMatch(Song track, JsonArray matches)
    {
        string title = Simplify(track.Title);
        string artist = Simplify(GetArtist(track));
        double seconds = track.Duration / 1000.0;
        double GetDifference(JsonNode match) =>
            Math.Abs((match["duration"]?.GetValue<double>() ?? 0) - seconds);
        return (matches ?? [])
            .Where(match =>
                Simplify(GetText(match, "trackName")) == title
                && Simplify(GetText(match, "artistName")).Contains(artist)
                && GetText(match, "syncedLyrics") != ""
                && GetDifference(match) <= MaxDurationDifference
            )
            .OrderByDescending(HasWordTimings)
            .ThenBy(GetDifference)
            .FirstOrDefault();
    }

    private static bool HasWordTimings(JsonNode entry) =>
        entry["hasWordSync"]?.GetValue<bool>() == true;

    internal static Result ReadEntry(JsonNode entry)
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
