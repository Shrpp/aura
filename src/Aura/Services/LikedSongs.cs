namespace Aura;

/// <summary>What changed after pressing the heart of a song.</summary>
/// <param name="TrackId">The edition that was saved or removed, which may not be the one shown.</param>
internal readonly record struct LikeChange(string TrackId, bool IsSaved);

/// <summary>
/// Knows which songs are in Liked Songs and changes them. A song counts as saved when another
/// edition of the same recording is.
/// </summary>
/// <param name="keepsFile">Whether the complete list is kept on this PC, encrypted.</param>
/// <param name="getCurrent">The song that plays. Only for that one are other editions searched.</param>
/// <param name="getShown">Songs whose hearts must not be forgotten.</param>
internal sealed class LikedSongs(
    SpotifyClient spotify,
    bool keepsFile,
    Func<Song> getCurrent,
    Func<IEnumerable<Song>> getShown
) : IDisposable
{
    internal sealed record SavedList(int Total, List<Song> Tracks);

    // A change made on the phone shows up here after this time at most.
    private const int FreshMs = 10 * 60000;
    private const int RetryMs = 60000;
    private const int ReadAhead = 20;
    private const int TracksPerRequest = 40;
    private const int MaxKnown = 1700;

    // A song liked on another device appears here once Liked opens again.
    private const int KnownEditionsDays = 7;

    private readonly Dictionary<string, bool> _likes = [];
    private readonly HashSet<string> _saving = [];
    private readonly Dictionary<string, string> _savedEditions = [];
    private readonly Dictionary<string, long> _checkedAt = [];
    private readonly Dictionary<string, int> _changes = [];
    private readonly HashSet<string> _editionChecks = [];

    // Searching for other editions takes two requests, so each track is searched only once.
    private readonly HashSet<string> _checkedEditions = [];
    private int _revision;
    private Dictionary<string, string> _editions;
    private readonly HashSet<string> _listedIds = [];
    private bool _hasReadEditions;
    private bool _isPreparing;
    private Task _fileChange = Task.CompletedTask;
    private bool _isDisposed;

    internal event Action Changed;

    /// <summary>How many songs Spotify says there are.</summary>
    internal int Total { get; set; }

    private static string SavedFile => ServiceSecret.GetFile("library");

    /// <summary>
    /// The liked track of each recording code. It saves a search for every song that is not in
    /// Liked, to know whether another edition is. Null when the list on this PC is missing or old.
    /// </summary>
    internal Dictionary<string, string> Editions
    {
        get
        {
            if (_hasReadEditions || !keepsFile)
                return _editions;
            _hasReadEditions = true;
            if ((DateTime.Now - File.GetLastWriteTime(SavedFile)).Days < KnownEditionsDays)
                UseList(ReadSaved()?.Tracks);
            return _editions;
        }
        set => _editions = value;
    }

    internal static Dictionary<string, string> GetEditions(List<Song> tracks) =>
        tracks
            ?.Where(track => track.Isrc != "")
            .DistinctBy(track => track.Isrc)
            .ToDictionary(track => track.Isrc, track => track.Id);

    private void UseList(List<Song> tracks)
    {
        _editions = GetEditions(tracks);
        AddListed(tracks ?? []);
    }

    /// <summary>Songs that were in Liked when this PC saved them, not long ago.</summary>
    internal void AddListed(IEnumerable<Song> tracks) =>
        _listedIds.UnionWith(tracks.Select(track => track.Id));

    /// <summary>
    /// Asks once for the hearts of the queue. Spotify would be asked for the same songs later,
    /// when they play, so it costs little.
    /// </summary>
    internal async Task LoadQueueAsync(IEnumerable<Song> upcoming)
    {
        await PrepareAsync();
        var unknown = upcoming
            .Take(TracksPerRequest)
            .Where(track => !IsFresh(track) && FindSavedEdition(track) == null)
            .ToList();
        if (unknown.Count > 0)
            await LoadAsync(unknown);
    }

    /// <summary>
    /// Reads the list of this PC without stopping the window, to show hearts without asking
    /// Spotify. It only works once.
    /// </summary>
    internal async Task PrepareAsync()
    {
        if (_isPreparing || _hasReadEditions || !keepsFile)
            return;
        _isPreparing = true;
        int sessionEpoch = spotify.SessionEpoch;
        var saved = await Task.Run(() =>
            (DateTime.Now - File.GetLastWriteTime(SavedFile)).Days < KnownEditionsDays
                ? ReadSaved()
                : null
        );
        if (IsOutdated(sessionEpoch) || _hasReadEditions)
            return;
        _hasReadEditions = true;
        UseList(saved?.Tracks);
        Changed?.Invoke();
    }

    internal SavedList ReadSaved()
    {
        if (!keepsFile)
            return null;
        try
        {
            string text = ServiceSecret.Read(SavedFile);
            var saved = text == "" ? null : JsonSerializer.Deserialize<SavedList>(text);
            return saved?.Tracks == null ? saved : saved with { Tracks = ShareTexts(saved.Tracks) };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Thousands of songs repeat artists and albums, so each text is kept only once.</summary>
    private static List<Song> ShareTexts(List<Song> tracks)
    {
        var texts = new HashSet<string>();
        string Share(string text)
        {
            if (texts.TryGetValue(text, out string known))
                return known;
            texts.Add(text);
            return text;
        }
        return tracks.ConvertAll(track =>
            track with
            {
                Artist = Share(track.Artist),
                Lead = Share(track.Lead),
                ArtistId = Share(track.ArtistId),
                Album = Share(track.Album),
                AlbumId = Share(track.AlbumId),
                Cover = Share(track.Cover),
            }
        );
    }

    /// <summary>
    /// Only a complete list should be saved. It works in another thread, because thousands of
    /// songs would stop the window.
    /// </summary>
    internal async Task SaveAsync(int total, List<Song> tracks)
    {
        int sessionEpoch = spotify.SessionEpoch;
        bool isSaved = false;
        if (keepsFile)
            await ChangeFileAsync(() => isSaved = Write(new(total, tracks)));
        if (!isSaved || IsOutdated(sessionEpoch))
            return;
        UseList(tracks);
        _hasReadEditions = true;
    }

    /// <summary>
    /// Writes a pressed heart in the list of this PC. Otherwise the counts would not match and
    /// the whole list would have to be read again.
    /// </summary>
    internal Task UpdateSavedAsync(Song track, LikeChange change) =>
        !keepsFile
            ? Task.CompletedTask
            : ChangeFileAsync(() =>
            {
                if (ReadSaved() is not { Tracks: { } tracks } saved)
                    return;
                int removed = tracks.RemoveAll(known => known.Id == change.TrackId);
                if (change.IsSaved)
                    tracks.Insert(0, track);
                Write(new(saved.Total - removed + (change.IsSaved ? 1 : 0), tracks));
            });

    /// <summary>One change after another, because each one rewrites the file.</summary>
    private Task ChangeFileAsync(Action change)
    {
        int sessionEpoch = spotify.SessionEpoch;
        return _fileChange = _fileChange.ContinueWith(
            _ =>
            {
                // After signing out, the file must not come back.
                if (sessionEpoch == spotify.SessionEpoch)
                    change();
            },
            TaskScheduler.Default
        );
    }

    private static bool Write(SavedList list)
    {
        try
        {
            ServiceSecret.Save(SavedFile, JsonSerializer.Serialize(list));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list is read from Spotify next time.
            return false;
        }
    }

    internal void ForgetSaved()
    {
        // Windows does not delete a file while it is being written.
        _fileChange.Wait();
        ServiceSecret.Delete(SavedFile);
        _editions = null;
        _listedIds.Clear();
        _hasReadEditions = _isPreparing = false;
    }

    internal void Reset()
    {
        _likes.Clear();
        _savedEditions.Clear();
        _checkedAt.Clear();
        _changes.Clear();
        _editionChecks.Clear();
        _checkedEditions.Clear();
        _revision++;
    }

    internal void Remember(Song track, bool isSaved)
    {
        _likes[track.Id] = isSaved;
        _checkedAt[track.Id] = NowMs;
        if (isSaved && track.Isrc != "")
        {
            _savedEditions[track.Isrc] = track.Id;
            _editions?.TryAdd(track.Isrc, track.Id);
        }
        if (!isSaved && _savedEditions.GetValueOrDefault(track.Isrc) == track.Id)
            _savedEditions.Remove(track.Isrc);
    }

    internal bool IsSaving(Song track) => _saving.Contains(track.Id);

    /// <summary>The saved track that is this song, or null.</summary>
    internal string FindSavedEdition(Song track) =>
        FindCheckedEdition(track) ?? FindListedEdition(track);

    /// <summary>
    /// According to the list of this PC, which can be some days old. What Spotify answered later
    /// counts more.
    /// </summary>
    private string FindListedEdition(Song track)
    {
        string id =
            _listedIds.Contains(track.Id) ? track.Id
            : track.Isrc != "" ? _editions?.GetValueOrDefault(track.Isrc)
            : null;
        return id != null && _likes.GetValueOrDefault(id, true) ? id : null;
    }

    private string FindCheckedEdition(Song track)
    {
        if (_likes.GetValueOrDefault(track.Id))
            return track.Id;
        if (track.Original != "" && _likes.GetValueOrDefault(track.Original))
            return track.Original;
        return _savedEditions.GetValueOrDefault(track.Isrc);
    }

    private bool IsFresh(Song track) =>
        _checkedAt.TryGetValue(track.Id, out long checkedAt) && NowMs - checkedAt < FreshMs;

    /// <summary>Whether the heart of the song that plays has to be asked again.</summary>
    internal bool NeedsCheck(Song track) => !IsFresh(track) && !_editionChecks.Contains(track.Id);

    /// <summary>
    /// Checks the current track together with the next ones, so that most track changes need no
    /// request of their own.
    /// </summary>
    internal async Task RefreshAsync(Song current, IEnumerable<Song> upcoming)
    {
        if (!IsFresh(current))
        {
            var next = upcoming.Take(ReadAhead).Where(track => !IsFresh(track));
            await LoadAsync([current, .. next]);
            return;
        }
        if (FindCheckedEdition(current) != null)
            return;
        try
        {
            await CheckOtherEditionsAsync(current);
            Changed?.Invoke();
        }
        catch (Exception ex)
            when (ex
                    is InvalidOperationException
                        or HttpRequestException
                        or OperationCanceledException
            )
        {
            // The heart stays empty and the next change of track tries again.
        }
    }

    internal async Task LoadAsync(IEnumerable<Song> batch)
    {
        int sessionEpoch = spotify.SessionEpoch;
        var items = batch.DistinctBy(track => track.Id).ToArray();
        foreach (var group in items.Chunk(TracksPerRequest))
        {
            int revision = _revision;
            try
            {
                var ids = group.Select(track => track.Id).ToArray();
                var flags = await spotify.AreSavedAsync(ids);
                if (IsOutdated(sessionEpoch))
                    return;
                for (int i = 0; i < ids.Length; i++)
                    if (!_saving.Contains(ids[i]) && _changes.GetValueOrDefault(ids[i]) <= revision)
                        Remember(group[i], flags[i]);
                var current = getCurrent();
                if (IsIn(group, current) && FindCheckedEdition(current) == null)
                    await CheckOtherEditionsAsync(current, sessionEpoch, revision);
                ForgetOldest();
                if (!_isDisposed)
                    Changed?.Invoke();
            }
            catch (Exception)
            {
                if (IsOutdated(sessionEpoch))
                    return;
                var current = getCurrent();
                if (IsIn(group, current))
                    _checkedAt[current.Id] = NowMs - FreshMs + RetryMs;
                return;
            }
        }
    }

    private static bool IsIn(Song[] group, Song track) =>
        track != null && group.Any(item => item.Id == track.Id);

    private bool IsOutdated(int sessionEpoch) =>
        _isDisposed || sessionEpoch != spotify.SessionEpoch;

    private void ForgetOldest()
    {
        if (_likes.Count <= MaxKnown)
            return;
        var keep = getShown().Select(track => track.Id).ToHashSet();
        string currentId = getCurrent()?.Id;
        var old = _likes.Keys.Where(id => id != currentId && !keep.Contains(id)).Take(500);
        foreach (string id in old.ToArray())
        {
            _likes.Remove(id);
            _checkedAt.Remove(id);
        }
    }

    internal Task CheckOtherEditionsAsync(Song track) =>
        CheckOtherEditionsAsync(track, spotify.SessionEpoch, _revision);

    private async Task CheckOtherEditionsAsync(Song track, int sessionEpoch, int revision)
    {
        if (
            track.Isrc == "" && track.Original == ""
            || _checkedEditions.Contains(track.Id)
            || !_editionChecks.Add(track.Id)
        )
            return;
        try
        {
            string[] options = await FindOtherEditionsAsync(track);
            if (options.Length == 0 && sessionEpoch == spotify.SessionEpoch)
                _checkedEditions.Add(track.Id);
            if (options.Length == 0 || IsOutdated(sessionEpoch))
                return;
            var flags = await spotify.AreSavedAsync(options);
            if (
                IsOutdated(sessionEpoch)
                || _changes.GetValueOrDefault(track.Id) > revision
                || _likes.GetValueOrDefault(track.Id)
            )
                return;
            _checkedEditions.Add(track.Id);
            for (int i = 0; i < options.Length; i++)
            {
                if (_changes.GetValueOrDefault(options[i]) > revision)
                    continue;
                _likes[options[i]] = flags[i];
                if (!flags[i])
                    continue;
                if (track.Isrc != "")
                    _savedEditions[track.Isrc] = options[i];
                break;
            }
        }
        finally
        {
            _editionChecks.Remove(track.Id);
        }
    }

    private async Task<string[]> FindOtherEditionsAsync(Song track)
    {
        var ids = new List<string>();
        var known = Editions;
        if (known != null)
        {
            if (known.TryGetValue(track.Isrc, out string liked) && liked != track.Id)
                ids.Add(liked);
            return [.. ids];
        }
        if (track.Original.StartsWith("spotify:track:"))
            ids.Add(track.Original);
        if (track.Isrc != "")
        {
            var matches = await spotify.SendAsync(
                "search?type=track&limit=10&q=isrc%3A" + Uri.EscapeDataString(track.Isrc)
            );
            ids.AddRange(
                SpotifyClient
                    .ParseTracks(matches?["tracks"])
                    .Where(match => match.Isrc == track.Isrc && match.Id != track.Id)
                    .Select(match => match.Id)
            );
        }
        return ids.Distinct().ToArray();
    }

    /// <summary>Saves or removes a song. Returns null when nothing changed here.</summary>
    internal async Task<LikeChange?> ToggleAsync(Song track)
    {
        if (!_saving.Add(track.Id))
            return null;
        int sessionEpoch = spotify.SessionEpoch;
        try
        {
            Changed?.Invoke();
            string savedId = FindSavedEdition(track);
            string target = savedId ?? track.Id;
            bool actual = (await spotify.AreSavedAsync([target]))[0];
            if (IsOutdated(sessionEpoch))
                return null;
            // Only remove it if the heart was shown as filled when it was clicked.
            bool save = savedId == null;
            if (save != actual)
                await spotify.SetSavedAsync(target, save);
            if (IsOutdated(sessionEpoch))
                return null;
            _changes[track.Id] = _changes[target] = ++_revision;
            _likes[target] = save;
            if (!save)
                _savedEditions.Remove(track.Isrc);
            Remember(track, save);
            Total = Math.Max(0, Total + (save ? 1 : -1));
            return new(target, save);
        }
        finally
        {
            _saving.Remove(track.Id);
        }
    }

    public void Dispose() => _isDisposed = true;

    /// <summary>
    /// Puts a new first page on top of a known list. Songs are only added at the start, so the
    /// rest continues after the last song of that page.
    /// </summary>
    /// <returns>Null when the counts do not match and the list must be read again.</returns>
    internal static List<Song> MergeFirstPage(
        List<Song> known,
        int knownTotal,
        List<Song> firstPage,
        int total
    )
    {
        if (firstPage.Count == 0)
            return null;
        string last = firstPage[^1].Id;
        int position = known.FindIndex(track => track.Id == last);
        if (position < 0)
            return null;
        List<Song> merged = [.. firstPage, .. known.Skip(position + 1)];
        return merged.Count - known.Count == total - knownTotal ? merged : null;
    }
}
