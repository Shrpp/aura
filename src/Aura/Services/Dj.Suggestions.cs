namespace Aura;

/// <summary>
/// A few songs for Home by artists close to those of the user. They are looked for once a day,
/// because each artist takes one request.
/// </summary>
internal sealed partial class Dj
{
    private sealed record SavedSuggestions(DateTime Day, List<Song> Tracks);

    private const int SuggestedArtists = 4;
    private const int SuggestionsPerArtist = 3;

    private DateTime _suggestedOn;

    private static string SuggestionsFile => ServiceSecret.GetFile("suggestions");

    /// <summary>In another order each time Aura opens.</summary>
    internal List<Song> Suggestions { get; private set; } = [];

    internal bool HasTodaysSuggestions => _suggestedOn == DateTime.Today;

    internal void ReadSuggestions()
    {
        if (_suggestedOn != default)
            return;
        try
        {
            string text = ServiceSecret.Read(SuggestionsFile);
            var saved = text == "" ? null : JsonSerializer.Deserialize<SavedSuggestions>(text);
            if (saved?.Tracks == null)
                return;
            _suggestedOn = saved.Day;
            ShowSuggestions(saved.Tracks);
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next search.
        }
    }

    internal async Task FindSuggestionsAsync(Func<bool> isCurrent)
    {
        var leader = DailyMix.FirstOrDefault();
        if (DailyMixer == null || leader == null)
            return;
        var found = await SearchNewAsync(DailyMixer, leader, null, SuggestedArtists);
        if (!isCurrent())
            return;
        await LikedSongs.LoadAsync(found);
        if (!isCurrent())
            return;
        var tracks = found
            .Where(track => DailyMixer.IsNew(track, Taste))
            .DistinctBy(ListeningTaste.GetTrackKey)
            .GroupBy(track => track.PrimaryArtist)
            .SelectMany(songs => songs.Take(SuggestionsPerArtist))
            .ToList();
        // Without an answer from Spotify, it tries again on the next occasion.
        if (tracks.Count == 0)
            return;
        _suggestedOn = DateTime.Today;
        ShowSuggestions(tracks);
        try
        {
            ServiceSecret.Save(
                SuggestionsFile,
                JsonSerializer.Serialize(new SavedSuggestions(_suggestedOn, tracks))
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // They are looked for again the next time Aura opens.
        }
    }

    internal void ShowSuggestions(List<Song> tracks)
    {
        Suggestions = IsTestMode ? tracks : [.. tracks.OrderBy(_ => Random.Shared.Next())];
        Invalidate();
    }

    internal void ForgetSuggestions()
    {
        ServiceSecret.Delete(SuggestionsFile);
        Suggestions = [];
        _suggestedOn = default;
    }
}
