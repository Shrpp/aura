namespace Aura;

internal record Song(
    string Id,
    string Title,
    string Artist,
    int Duration,
    string Cover = "",
    string Album = "",
    string AlbumId = "",
    string ArtistId = "",
    string Lead = "",
    string Isrc = "",
    string Original = "",
    int Year = 0,
    string Added = ""
)
{
    internal string PrimaryArtist => Lead.Length > 0 ? Lead : Artist;
    internal string RecordingKey => Isrc != "" ? Isrc : Id;

    /// <summary>Reads a track as Soloist describes it, which differs from the Web API.</summary>
    internal static Song ParseSoloist(JsonNode item)
    {
        var details = item?["decorations"];
        string uri = GetText(item, "uri");
        string title = GetText(details?["identity"], "name");
        if (!uri.StartsWith("spotify:track:") || string.IsNullOrWhiteSpace(title))
            return null;
        static string GetName(JsonNode entity) =>
            GetText(entity?["decorations"]?["identity"], "name");
        static string GetId(JsonNode entity) => GetText(entity, "uri").Split(':')[^1];
        var artists = (details["creators"] as JsonArray ?? new())
            .Select(creator => creator?["entity"])
            .ToList();
        var covers = details["visual_identity"]?["cover"] as JsonArray;
        var cover = covers?.FirstOrDefault(image => GetText(image, "size") == "default")
            ?? covers?.FirstOrDefault();
        var album = details["parent"]?["entity"];
        return new(
            uri,
            title,
            string.Join(", ", artists.Select(GetName)),
            GetNumber(details["playback"], "duration_ms"),
            GetText(cover, "url"),
            GetName(album),
            GetId(album),
            GetId(artists.FirstOrDefault()),
            GetName(artists.FirstOrDefault())
        );
    }

    /// <summary>Old albums only give the year, and others the whole date.</summary>
    private static int ReadYear(string date) =>
        date.Length >= 4 && int.TryParse(date[..4], out int year) ? year : 0;

    internal static Song Parse(JsonNode node)
    {
        if (node == null)
            return null;
        var uri = GetText(node, "uri");
        if (!uri.StartsWith("spotify:track:") || string.IsNullOrWhiteSpace(GetText(node, "name")))
            return null;
        var art = (node["album"]?["images"] as JsonArray)?.LastOrDefault(image =>
            GetNumber(image, "width") >= 200
        )
            ?? (node["album"]?["images"] as JsonArray)?.FirstOrDefault();
        var primary = (node["artists"] as JsonArray)?.FirstOrDefault();
        return new(
            uri,
            GetText(node, "name"),
            GetArtistNames(node),
            GetNumber(node, "duration_ms"),
            GetText(art, "url"),
            GetText(node["album"], "name"),
            GetText(node["album"], "id"),
            GetText(primary, "id"),
            GetText(primary, "name"),
            GetText(node["external_ids"], "isrc").ToUpperInvariant(),
            GetText(node["linked_from"], "uri"),
            ReadYear(GetText(node["album"], "release_date"))
        );
    }
}
