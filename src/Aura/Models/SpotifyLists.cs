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

    internal sealed record Group(string Name, MediaItem[] Items);

    /// <summary>
    /// All the playlists, for their own page. The search of Spotify does not return its own ones to
    /// other apps, so they are written here. They were checked one by one on 2027-01-01.
    /// </summary>
    internal static readonly Group[] Groups =
    [
        new("Trending", Featured),
        CreateGroup(
            "Popular now",
            ("37i9dQZF1DX0kbJZpiYdZl", "Hot Hits USA"),
            ("37i9dQZF1DXbYM3nMM0oPk", "Mega Hit Mix"),
            ("37i9dQZF1DWUa8ZRTfalHk", "Pop Rising"),
            ("37i9dQZF1DX2Nc3B70tvx0", "Indie's Top 50"),
            ("37i9dQZF1DWTyiBJ6yEqeu", "Top Gaming Tracks"),
            ("37i9dQZF1DX4dyzvuaRJ0n", "mint")
        ),
        CreateGroup(
            "New music",
            ("37i9dQZF1DXdbXrPNafg9d", "All New Indie"),
            ("37i9dQZF1DX82GYcclJ3Ug", "the new alt"),
            ("37i9dQZF1DX8tZsk68tuDw", "Dance Rising"),
            ("37i9dQZF1DX4SrOBCjlfVi", "New Joints"),
            ("37i9dQZF1DX8S0uQvJ4gaa", "New Boots")
        ),
        CreateGroup(
            "Latin",
            ("37i9dQZF1DX10zKzsJ2jva", "Viva Latino"),
            ("37i9dQZF1DWY7IeIP1cdjF", "Baila Reggaeton"),
            ("37i9dQZF1DWZjqjZMudx9T", "Mansión Reggaetón"),
            ("37i9dQZF1DX8SfyqmSFDwe", "Old School Reggaeton"),
            ("37i9dQZF1DX3sCT1ItXgNd", "Pop con Ñ"),
            ("37i9dQZF1DX7SeoIaFyTmA", "Salsa Classics"),
            ("37i9dQZF1DXdSjVZQzv2tl", "Esquenta Sertanejo")
        ),
        CreateGroup(
            "Good mood",
            ("37i9dQZF1DX3rxVfibe1L0", "Mood Booster"),
            ("37i9dQZF1DXdPec7aLTmlC", "Happy Hits!"),
            ("37i9dQZF1DWYBO1MoTDhZI", "Good Vibes"),
            ("37i9dQZF1DX9XIFQuFvzM4", "Feelin' Good"),
            ("37i9dQZF1DWWMOmoXKqHTD", "Songs to Sing in the Car"),
            ("37i9dQZF1DWSqmBTGDYngZ", "Songs to Sing in the Shower"),
            ("37i9dQZF1DX2FsCLsHeMrM", "Kitchen Swagger")
        ),
        CreateGroup(
            "Workout and party",
            ("37i9dQZF1DX70RN3TfWWJh", "Workout"),
            ("37i9dQZF1DWUVpAXiEPK8P", "Power Workout"),
            ("37i9dQZF1DX76Wlfdnj7AP", "Beast Mode"),
            ("37i9dQZF1DX4eRPd9frC1m", "Hype"),
            ("37i9dQZF1DXaXB8fQg7xif", "Dance Party"),
            ("37i9dQZF1DXa8NOEUWPn9W", "Housewerk"),
            ("37i9dQZF1DWWY64wDtewQt", "phonk"),
            ("37i9dQZF1DX692WcMwL2yW", "All-Nighter")
        ),
        CreateGroup(
            "Focus and calm",
            ("37i9dQZF1DWWQRwui0ExPn", "lofi beats"),
            ("37i9dQZF1DWZeKCadgRdKQ", "Deep Focus"),
            ("37i9dQZF1DX8NTLI2TtZa6", "Intense Studying"),
            ("37i9dQZF1DWXLeA8Omikj7", "Brain Food"),
            ("37i9dQZF1DX4sWSpwq3LiO", "Peaceful Piano"),
            ("37i9dQZF1DWWEJlAGA9gs0", "Classical Essentials"),
            ("37i9dQZF1DX4WYpdgoIcn6", "Chill Hits"),
            ("37i9dQZF1DX889U0CL85jj", "Chill Vibes"),
            ("37i9dQZF1DWVqfgj8NZEp1", "Coffee Table Jazz"),
            ("37i9dQZF1DX6ziVCJnEm59", "Your Favorite Coffeehouse"),
            ("37i9dQZF1DX4E3UdUs7fUx", "Afternoon Acoustic"),
            ("37i9dQZF1DWZd79rJ6a7lp", "Sleep")
        ),
        CreateGroup(
            "Love and heartbreak",
            ("37i9dQZF1DX50QitC6Oqtn", "Love Pop"),
            ("37i9dQZF1DWTwnEm1IYyoj", "Soft Pop Hits"),
            ("37i9dQZF1DWZUAeYvs88zc", "Sad Bops"),
            ("37i9dQZF1DX3YSRoSdA634", "Life Sucks")
        ),
        CreateGroup(
            "Rap, rock and more",
            ("37i9dQZF1DX0XUsuxWHRQd", "RapCaviar"),
            ("37i9dQZF1DX4SBhb3fqCJd", "RNB X"),
            ("37i9dQZF1DX186v583rmzp", "I Love My '90s Hip-Hop"),
            ("37i9dQZF1DWVA1Gq4XHa6U", "Gold School"),
            ("37i9dQZF1DWXRqgorJj26U", "Rock Classics"),
            ("37i9dQZF1DWTcqUzwhNmKv", "Kickass Metal"),
            ("37i9dQZF1DX9qNs32fujYe", "Heavy Metal"),
            ("37i9dQZF1DX1lVhptIYRda", "Hot Country"),
            ("37i9dQZF1DX9tPFwDMOaN1", "K-Pop ON!"),
            ("37i9dQZF1DXbSbnqxMTGx9", "Reggae Classics"),
            ("37i9dQZF1DX0SM0LYsmbMT", "Jazz Vibes")
        ),
        CreateGroup(
            "Through the decades",
            ("37i9dQZF1DX5Ejj0EkURtP", "All Out 2010s"),
            ("37i9dQZF1DX4o1oenSJRJd", "All Out 2000s"),
            ("37i9dQZF1DXbTxeAdrVG2l", "All Out 90s"),
            ("37i9dQZF1DX4UtSsGT1Sbe", "All Out 80s"),
            ("37i9dQZF1DWTJ7xPn4vNaz", "All Out 70s"),
            ("37i9dQZF1DXaKIA8E7WcJj", "All Out 60s"),
            ("37i9dQZF1DWSV3Tk4GO2fq", "All Out 50s")
        ),
        new("Top 50 by country", Countries),
    ];

    private static Group CreateGroup(string name, params (string Id, string Name)[] items) =>
        new(
            name,
            items.Select(item => new MediaItem(item.Id, item.Name, Info: "Spotify")).ToArray()
        );

    internal static bool IsOwnedBySpotify(string id) => id.StartsWith(OwnedPrefix);

    private static MediaItem CreateCountry(string id, string code, string name) =>
        new(id, "Top 50 " + name, GetChartCover("daily", code), "Updated daily");

    private static string GetChartCover(string period, string region) =>
        $"https://charts-images.scdn.co/assets/locale_en/regional/{period}/region_{region}_default.jpg";
}
