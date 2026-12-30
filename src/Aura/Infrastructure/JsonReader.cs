namespace Aura;

/// <summary>Tolerant reads: missing fields give an empty or fallback value.</summary>
internal static class JsonReader
{
    internal static string GetText(JsonNode node, string key) => node?[key]?.ToString() ?? "";

    internal static int GetNumber(JsonNode node, string key, int fallback = 0) =>
        int.TryParse(GetText(node, key), out var number) ? number : fallback;

    /// <summary>Smallest picture that still looks sharp in a list.</summary>
    internal static string GetImageUrl(JsonNode node) =>
        GetText(
            (node?["images"] as JsonArray)?.LastOrDefault(image => GetNumber(image, "width") >= 150)
                ?? (node?["images"] as JsonArray)?.FirstOrDefault(),
            "url"
        );

    internal static string GetArtistNames(JsonNode node) =>
        string.Join(
            ", ",
            (node?["artists"] as JsonArray ?? new()).Select(artist => GetText(artist, "name"))
        );

    /// <summary>Whether it can go in an address without changing it.</summary>
    internal static bool IsValidId(string id) =>
        !string.IsNullOrEmpty(id) && Regex.IsMatch(id, "^[a-zA-Z0-9]+$");
}
