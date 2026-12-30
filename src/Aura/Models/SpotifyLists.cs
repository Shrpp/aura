namespace Aura;

/// <summary>
/// Playlists made by Spotify. They are the same for everyone, so their identifiers never change.
/// Spotify does not share their tracks with other apps, but it does let them play.
/// </summary>
internal static class SpotifyLists
{
    private const string OwnedPrefix = "37i9dQZ";

    /// <summary>Charts, trends and new music, in the order they appear in Home.</summary>
    internal static readonly MediaItem[] Featured =
    [
        new(
            "37i9dQZEVXbMDoHDwVN2tF",
            "Top 50 Global",
            GetChartCover("daily", "global"),
            "Most played today"
        ),
        new(
            "37i9dQZEVXbNG2KDcFcKOF",
            "Global weekly top",
            GetChartCover("weekly", "global"),
            "The week in review"
        ),
        new("37i9dQZF1DXcBWIGoYBM5M", "Today’s Top Hits", Info: "Today's biggest hits"),
        new("37i9dQZF1DX2L0iB23Enbq", "Viral Hits", Info: "Trending"),
        new("37i9dQZF1DX4JAvHpjipBk", "New Music Friday", Info: "This week's releases"),
        new("37i9dQZF1DWWjGdmeTyeJ6", "Fresh Finds", Info: "New discoveries"),
    ];

    /// <summary>The 50 most played tracks of each country, updated every day.</summary>
    internal static readonly MediaItem[] Countries =
    [
        CreateCountry("37i9dQZEVXbNFJfN1Vw8d9", "es", "Spain"),
        CreateCountry("37i9dQZEVXbO3qyFxbkOE1", "mx", "Mexico"),
        CreateCountry("37i9dQZEVXbMMy2roB9myp", "ar", "Argentina"),
        CreateCountry("37i9dQZEVXbOa2lmxNORXQ", "co", "Colombia"),
        CreateCountry("37i9dQZEVXbL0GavIqMTeb", "cl", "Chile"),
        CreateCountry("37i9dQZEVXbJfdy5b0KP7W", "pe", "Peru"),
        CreateCountry("37i9dQZEVXbJlM6nvL1nD1", "ec", "Ecuador"),
        CreateCountry("37i9dQZEVXbNLrliB10ZnX", "ve", "Venezuela"),
        CreateCountry("37i9dQZEVXbMJJi3wgRbAy", "uy", "Uruguay"),
        CreateCountry("37i9dQZEVXbKAbrMR8uuf7", "do", "Dominican Republic"),
        CreateCountry("37i9dQZEVXbLRQDuF5jeBp", "us", "United States"),
        CreateCountry("37i9dQZEVXbMXbN3EUUhlg", "br", "Brazil"),
        CreateCountry("37i9dQZEVXbLnolsZ8PSNw", "gb", "United Kingdom"),
        CreateCountry("37i9dQZEVXbIPWwFssbupI", "fr", "France"),
        CreateCountry("37i9dQZEVXbJiZcmkrIHGU", "de", "Germany"),
        CreateCountry("37i9dQZEVXbIQnj7RRhdSX", "it", "Italy"),
        CreateCountry("37i9dQZEVXbKXQ4mDTEBXq", "jp", "Japan"),
        CreateCountry("37i9dQZEVXbLdGSmz6xilI", "vn", "Vietnam"),
    ];

    internal static bool IsOwnedBySpotify(string id) => id.StartsWith(OwnedPrefix);

    private static MediaItem CreateCountry(string id, string code, string name) =>
        new(id, "Top 50 " + name, GetChartCover("daily", code), "Updated daily");

    private static string GetChartCover(string period, string region) =>
        $"https://charts-images.scdn.co/assets/locale_en/regional/{period}/region_{region}_default.jpg";
}
