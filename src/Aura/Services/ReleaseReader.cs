namespace Aura;

/// <summary>
/// The recent albums and singles of the artists of the user. Each artist takes one request, and
/// Spotify can answer with a limit of several hours, so Aura looks at a few artists each day and
/// keeps what it found.
/// </summary>
internal sealed class ReleaseReader(SpotifyClient spotify, bool isTestMode)
{
    internal const int ArtistsPerDay = 6;
    internal const int ArtistsPerVisit = 12;
    internal const int MaxAgeDays = 60;
    private const int FollowedPages = 4;
    private const int PauseMs = 1000;

    // The first song of some albums is only an introduction.
    private const int SongsPerAlbum = 5;
    private const int ShortestSongMs = 90000;

    // A favourite artist comes back sooner than another one that waited for the same days.
    private const int FavouriteWeight = 4;
    private const int DaysOfUncheckedArtist = 30;

    /// <param name="Song">The one that Home offers, or null until it is read.</param>
    internal sealed record Release(MediaItem Album, DateTime Date, Song Song = null);

    /// <param name="Day">When Home last looked for releases.</param>
    /// <param name="VisitDay">When their page last did.</param>
    /// <param name="Checked">When each artist was looked at. Versions before 0.35 have none.</param>
    internal sealed record Saved(
        DateTime Day,
        List<Release> Items,
        DateTime VisitDay = default,
        int ArtistCount = 0,
        Dictionary<string, DateTime> Checked = null
    );

    private Saved _saved = new(default, []);
    private List<(string Id, bool IsFavourite)> _artists = [];

    internal static string SavedFile => ServiceSecret.GetFile("releases");

    /// <summary>The newest first.</summary>
    internal List<Release> Items => _saved.Items;

    internal int ArtistCount => _saved.ArtistCount;

    internal int CheckedCount => _saved.Checked?.Count ?? 0;

    internal bool IsLoading { get; private set; }

    internal event Action Changed;

    internal void Forget()
    {
        ServiceSecret.Delete(SavedFile);
        _saved = new(default, []);
        _artists = [];
    }

    /// <returns>True when Home already looked for releases today.</returns>
    internal bool ReadSaved()
    {
        if (_saved.Day != DateTime.Today && !IsLoading)
        {
            try
            {
                string text = ServiceSecret.Read(SavedFile);
                var saved = text == "" ? null : JsonSerializer.Deserialize<Saved>(text);
                if (saved?.Items != null)
                    _saved = saved;
            }
            catch (JsonException)
            {
                // A damaged file is replaced with the next load.
            }
            Changed?.Invoke();
        }
        return _saved.Day == DateTime.Today;
    }

    internal Task LoadForHomeAsync(Func<bool> isCurrent) =>
        LoadAsync(ArtistsPerDay, isCurrent, saved => saved with { Day = DateTime.Today });

    /// <summary>The page looks at more artists, once a day.</summary>
    internal Task LoadForPageAsync(Func<bool> isCurrent)
    {
        ReadSaved();
        return _saved.VisitDay == DateTime.Today
            ? Task.CompletedTask
            : LoadAsync(ArtistsPerVisit, isCurrent, saved =>
                saved with
                {
                    VisitDay = DateTime.Today,
                }
            );
    }

    private async Task LoadAsync(int count, Func<bool> isCurrent, Func<Saved, Saved> finish)
    {
        if (IsLoading || spotify.IsLimited(MainWindow.ArtistAlbumsKind))
            return;
        IsLoading = true;
        Changed?.Invoke();
        try
        {
            var artists = await ReadArtistsAsync();
            if (!isCurrent())
                return;
            _artists = artists;
            bool hasAnswer = false;
            // One at a time, so that opening Aura does not use up Spotify's request limit.
            foreach (string id in ChooseArtists(count))
            {
                if (hasAnswer && !isTestMode)
                    await Task.Delay(PauseMs);
                if (!isCurrent())
                    return;
                var page = await spotify.TrySendAsync(
                    MainWindow.ArtistAlbumsKind.Replace("*", id)
                        + "?limit=5&include_groups=album,single"
                );
                if (!isCurrent())
                    return;
                if (spotify.IsLimited(MainWindow.ArtistAlbumsKind))
                    break;
                if (page == null)
                    continue;
                hasAnswer = true;
                Add(id, Parse(page, DateTime.Today));
                Changed?.Invoke();
            }
            // Without an answer from Spotify, it tries again on the next occasion.
            if (!hasAnswer)
                return;
            _saved = finish(_saved);
            Save();
        }
        finally
        {
            IsLoading = false;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Finds a song of each of these releases. It takes one request for each, only once, because
    /// the song is saved with the release.
    /// </summary>
    internal async Task LoadSongsAsync(IReadOnlyList<MediaItem> albums, Func<bool> isCurrent)
    {
        bool hasNew = false;
        foreach (var album in albums)
        {
            if (_saved.Items.Find(release => release.Album.Id == album.Id) is not { Song: null })
                continue;
            if (hasNew && !isTestMode)
                await Task.Delay(PauseMs);
            var page = await spotify.TrySendAsync(
                $"albums/{album.Id}/tracks?limit={SongsPerAlbum}"
            );
            if (!isCurrent())
                return;
            var songs = SpotifyClient.ParseTracks(page).ToList();
            var song = songs.Find(track => track.Duration >= ShortestSongMs)
                ?? songs.FirstOrDefault();
            // Another load may have changed the list meanwhile.
            int index = _saved.Items.FindIndex(release => release.Album.Id == album.Id);
            if (song == null || index < 0)
                continue;
            _saved.Items[index] = _saved.Items[index] with
            {
                Song = song with { Cover = album.Cover, Album = album.Name, AlbumId = album.Id },
            };
            hasNew = true;
            Changed?.Invoke();
        }
        if (hasNew)
            Save();
    }

    private void Add(string artistId, IEnumerable<Release> found)
    {
        var known = _artists.Select(artist => artist.Id).ToHashSet();
        // Whoever is no longer followed does not count.
        var dates = (_saved.Checked ?? []).Where(entry => known.Contains(entry.Key)).ToDictionary();
        dates[artistId] = DateTime.Today;
        _saved = _saved with
        {
            Checked = dates,
            ArtistCount = known.Count,
            Items = _saved
                .Items.Concat(found)
                .Where(release => (DateTime.Today - release.Date).Days <= MaxAgeDays)
                .DistinctBy(release => release.Album.Id)
                .OrderByDescending(release => release.Date)
                .ToList(),
        };
    }

    /// <summary>Those that have waited longest, except the ones already seen today.</summary>
    private List<string> ChooseArtists(int count)
    {
        int GetWait((string Id, bool IsFavourite) artist)
        {
            int days =
                _saved.Checked?.TryGetValue(artist.Id, out var day) == true
                    ? (DateTime.Today - day).Days
                    : DaysOfUncheckedArtist;
            return days * (artist.IsFavourite ? FavouriteWeight : 1);
        }
        return _artists
            .Where(artist => GetWait(artist) > 0)
            .OrderByDescending(GetWait)
            .Take(count)
            .Select(artist => artist.Id)
            .ToList();
    }

    private void Save()
    {
        try
        {
            ServiceSecret.Save(SavedFile, JsonSerializer.Serialize(_saved));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Aura asks Spotify again next time.
        }
    }

    private async Task<List<(string Id, bool IsFavourite)>> ReadArtistsAsync()
    {
        static List<string> ReadIds(JsonNode page) =>
            (page?["items"] as JsonArray ?? [])
                .Select(artist => GetText(artist, "id"))
                .Where(IsValidId)
                .ToList();
        List<(string, bool)> artists = [];
        if (spotify.CanReadTop)
            artists.AddRange(
                ReadIds(await spotify.TrySendAsync("me/top/artists?limit=8&time_range=short_term"))
                    .Select(id => (id, true))
            );
        string after = "";
        for (int i = 0; i < FollowedPages && spotify.CanReadFollowed; i++)
        {
            var page = (await spotify.TrySendAsync("me/following?type=artist&limit=50" + after))?[
                "artists"
            ];
            artists.AddRange(ReadIds(page).Select(id => (id, false)));
            string cursor = GetText(page?["cursors"], "after");
            if (cursor == "" || page["next"] == null)
                break;
            after = "&after=" + cursor;
        }
        return artists.DistinctBy(artist => artist.Item1).ToList();
    }

    internal static IEnumerable<Release> Parse(JsonNode page, DateTime today)
    {
        foreach (var album in page?["items"] as JsonArray ?? [])
        {
            // Old albums only give the year, so they are not new releases.
            bool hasDate = DateTime.TryParseExact(
                GetText(album, "release_date"),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date
            );
            if (
                !hasDate
                || !IsValidId(GetText(album, "id"))
                || (today - date).Days is < 0 or > MaxAgeDays
            )
                continue;
            yield return new(
                new(
                    GetText(album, "id"),
                    GetText(album, "name"),
                    GetImageUrl(album),
                    GetArtistNames(album)
                ),
                date
            );
        }
    }
}
