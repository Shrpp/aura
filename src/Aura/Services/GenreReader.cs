namespace Aura;

/// <summary>
/// Genres belong to the artists. Spotify no longer documents them for personal apps, so Aura asks
/// once and hides the filter when they do not come.
/// </summary>
/// <param name="keepsFile">Whether the answers are kept on this PC, encrypted.</param>
internal sealed class GenreReader(SpotifyClient spotify, bool keepsFile)
{
    private const int ArtistsPerRequest = 50;
    private const int RetryDays = 30;
    private const int PauseMs = 350;

    private sealed record SavedGenres(DateTime? MissingSince, Dictionary<string, string[]> Artists);

    /// <summary>Genres of each artist, or null until the file is read.</summary>
    private Dictionary<string, string[]> _artists;

    internal bool IsUnavailable { get; private set; }

    private static string SavedFile => ServiceSecret.GetFile("genres");

    internal string[] Find(string artistId) => _artists?.GetValueOrDefault(artistId) ?? [];

    internal void ReadSaved()
    {
        if (_artists != null)
            return;
        SavedGenres saved = null;
        try
        {
            string text = keepsFile ? ServiceSecret.Read(SavedFile) : "";
            saved = text == "" ? null : JsonSerializer.Deserialize<SavedGenres>(text);
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next answer.
        }
        _artists = saved?.Artists ?? [];
        IsUnavailable =
            saved?.MissingSince is DateTime day && (DateTime.Today - day).Days < RetryDays;
    }

    internal void Forget()
    {
        ServiceSecret.Delete(SavedFile);
        _artists = null;
    }

    private void Save()
    {
        if (!keepsFile)
            return;
        try
        {
            DateTime? missingSince = IsUnavailable ? DateTime.Today : null;
            ServiceSecret.Save(
                SavedFile,
                JsonSerializer.Serialize(new SavedGenres(missingSince, _artists))
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Aura asks Spotify again next time.
        }
    }

    /// <summary>Asks for the artists that are not known yet.</summary>
    internal async Task LoadAsync(IEnumerable<string> artistIds)
    {
        ReadSaved();
        var artists = _artists;
        var missing = artistIds
            .Where(id => IsValidId(id) && !artists.ContainsKey(id))
            .Distinct()
            .ToArray();
        foreach (var ids in missing.Chunk(ArtistsPerRequest))
        {
            var answer = await spotify.SendAsync("artists?ids=" + string.Join(",", ids));
            // The user signed out meanwhile.
            if (_artists != artists)
                return;
            // An artist without genres is remembered too, so that it is not asked again.
            foreach (string id in ids)
                artists[id] = [];
            foreach (var artist in answer?["artists"] as JsonArray ?? [])
                artists[GetText(artist, "id")] = (artist?["genres"] as JsonArray ?? [])
                    .Select(genre => genre?.ToString() ?? "")
                    .Where(genre => genre != "")
                    .ToArray();
            if (artists.Values.All(genres => genres.Length == 0))
            {
                artists.Clear();
                IsUnavailable = true;
                break;
            }
            if (keepsFile)
                await Task.Delay(PauseMs);
        }
        if (missing.Length > 0)
            Save();
    }
}
