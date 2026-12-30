namespace Aura;

/// <summary>
/// Genres belong to the artists. Spotify no longer documents them for personal apps, so Aura asks
/// once and hides the filter when they do not come.
/// </summary>
internal sealed partial class MainWindow
{
    private const int ArtistsPerRequest = 50;
    private const int GenresRetryDays = 30;

    private sealed record SavedGenres(DateTime? MissingSince, Dictionary<string, string[]> Artists);

    private Dictionary<string, string[]> _genres;
    private bool _genresUnavailable;

    private static string GenresFile => ServiceSecret.GetFile("genres");

    private string[] FindGenres(string artistId) => _genres?.GetValueOrDefault(artistId) ?? [];

    private void ReadSavedGenres()
    {
        if (_genres != null)
            return;
        SavedGenres saved = null;
        try
        {
            string text = _isTestMode ? "" : ServiceSecret.Read(GenresFile);
            saved = text == "" ? null : JsonSerializer.Deserialize<SavedGenres>(text);
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next answer.
        }
        _genres = saved?.Artists ?? [];
        _genresUnavailable =
            saved?.MissingSince is DateTime day && (DateTime.Today - day).Days < GenresRetryDays;
    }

    private void SaveGenres()
    {
        if (_isTestMode)
            return;
        try
        {
            DateTime? missingSince = _genresUnavailable ? DateTime.Today : null;
            ServiceSecret.Save(
                GenresFile,
                JsonSerializer.Serialize(new SavedGenres(missingSince, _genres))
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Aura asks Spotify again next time.
        }
    }

    private List<(string Text, ListView View)> GetGenreChoices() =>
        CountChoices(
            _tracks.SelectMany(track => FindGenres(track.ArtistId)),
            genre => char.ToUpper(genre[0], CurrentCulture) + genre[1..],
            genre => _listView with { Genre = genre }
        );

    private async Task LoadGenresAsync()
    {
        ReadSavedGenres();
        var missing = _tracks
            .Select(track => track.ArtistId)
            .Where(id => IsValidId(id) && !_genres.ContainsKey(id))
            .Distinct()
            .ToArray();
        foreach (var ids in missing.Chunk(ArtistsPerRequest))
        {
            var answer = await _spotify.SendAsync("artists?ids=" + string.Join(",", ids));
            if (IsDisposed)
                return;
            // An artist without genres is remembered too, so that it is not asked again.
            foreach (string id in ids)
                _genres[id] = [];
            foreach (var artist in answer?["artists"] as JsonArray ?? [])
                _genres[GetText(artist, "id")] = (artist?["genres"] as JsonArray ?? [])
                    .Select(genre => genre?.ToString() ?? "")
                    .Where(genre => genre != "")
                    .ToArray();
            if (_genres.Values.All(genres => genres.Length == 0))
            {
                _genres.Clear();
                _genresUnavailable = true;
                ShowToast(Translate("Spotify no longer shares genres with personal apps."), 7);
                break;
            }
            if (!_isTestMode)
                await Task.Delay(WholeListPauseMs);
        }
        if (missing.Length > 0)
            SaveGenres();
    }
}
