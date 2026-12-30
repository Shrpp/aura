namespace Aura;

/// <summary>
/// Keeps on this PC, encrypted, the songs of the playlists made by Spotify. They are only known
/// after playing one, so without this they would be empty each time Aura opens.
/// </summary>
internal sealed partial class TrackListScreen
{
    internal sealed record SavedChart(DateTime ReadOn, List<Song> Tracks);

    private static string SavedChartsFolder => Path.Combine(DataFolder, "charts");

    private static string GetSavedChartFile(string id) =>
        Path.Combine(SavedChartsFolder, id + ".dat");

    /// <summary>The list from memory, or from this PC when Spotify does not share it.</summary>
    internal TrackList FindTrackList(Page page, MediaItem item)
    {
        string key = GetListKey(page, item);
        if (TrackLists.TryGetValue(key, out TrackList list))
            return list;
        bool isSaved =
            page == Page.Playlist && IsValidId(item?.Id) && SpotifyLists.IsOwnedBySpotify(item.Id);
        SavedChart saved = isSaved ? ReadSavedChart(item.Id) : null;
        if (saved?.Tracks is not { Count: > 0 } tracks)
            return null;
        return TrackLists[key] = new(
            tracks,
            tracks.Count,
            tracks.Count,
            false,
            NowMs,
            saved.ReadOn
        );
    }

    internal static SavedChart ReadSavedChart(string id)
    {
        try
        {
            string text = ServiceSecret.Read(GetSavedChartFile(id));
            return text == "" ? null : JsonSerializer.Deserialize<SavedChart>(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal void SaveChart(string id, List<Song> tracks)
    {
        // With the shuffle of Spotify, the songs do not arrive in the order of the list.
        if (Window.SpotifyShuffle || !IsValidId(id))
            return;
        try
        {
            SavedChart chart = new SavedChart(DateTime.Now, tracks);
            ServiceSecret.Save(GetSavedChartFile(id), JsonSerializer.Serialize(chart));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list is still in memory until Aura closes.
        }
    }

    internal static void ForgetSavedCharts()
    {
        if (Directory.Exists(SavedChartsFolder))
            Directory.Delete(SavedChartsFolder, true);
    }

    internal static string DescribeReadOn(DateTime readOn, DateTime today) =>
        (today - readOn.Date).Days switch
        {
            0 => Translate("Updated today"),
            1 => Translate("Updated yesterday"),
            _ => string.Format(
                Translate("Updated {0}"),
                readOn.ToString("d MMM yyyy", CurrentCulture)
            ),
        };
}
