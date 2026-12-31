namespace Aura;

/// <summary>
/// The version of each playlist that the user saw last, to mark those that changed since then.
/// Spotify gives the current one with the list of playlists, so it takes no more requests.
/// </summary>
internal sealed class PlaylistVersions
{
    private Dictionary<string, string> _seen;

    internal static string SavedFile => ServiceSecret.GetFile("playlist-versions");

    private Dictionary<string, string> Seen => _seen ??= ReadSaved();

    internal bool IsChanged(MediaItem playlist) =>
        playlist.Version != ""
        && Seen.TryGetValue(playlist.Id, out string seen)
        && seen != playlist.Version;

    /// <summary>A playlist that this PC did not know starts as seen.</summary>
    /// <param name="isComplete">Whether these are all, and then the others are forgotten.</param>
    internal void Learn(IReadOnlyCollection<MediaItem> playlists, bool isComplete)
    {
        bool isNew = false;
        foreach (var playlist in playlists)
            if (playlist.Version != "")
                isNew |= Seen.TryAdd(playlist.Id, playlist.Version);
        if (isComplete)
        {
            var known = playlists.Select(playlist => playlist.Id).ToHashSet();
            foreach (string id in Seen.Keys.Where(id => !known.Contains(id)).ToList())
                isNew |= Seen.Remove(id);
        }
        if (isNew)
            Save();
    }

    internal void MarkSeen(MediaItem playlist)
    {
        if (!IsChanged(playlist))
            return;
        Seen[playlist.Id] = playlist.Version;
        Save();
    }

    /// <summary>
    /// What the user changes in Aura is not news, so the next version counts as seen. A playlist
    /// that already had a mark keeps it.
    /// </summary>
    internal void ExpectOwnChange(MediaItem playlist)
    {
        if (!IsChanged(playlist) && Seen.Remove(playlist.Id))
            Save();
    }

    internal void Forget()
    {
        ServiceSecret.Delete(SavedFile);
        _seen = [];
    }

    private static Dictionary<string, string> ReadSaved()
    {
        try
        {
            string text = ServiceSecret.Read(SavedFile);
            return text == ""
                ? []
                : JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? [];
        }
        catch (JsonException)
        {
            // A damaged file only loses the marks.
            return [];
        }
    }

    private void Save()
    {
        try
        {
            ServiceSecret.Save(SavedFile, JsonSerializer.Serialize(Seen));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The marks still work until Aura closes.
        }
    }
}
