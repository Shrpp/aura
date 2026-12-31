namespace Aura;

/// <summary>
/// Reads a playlist whole and removes some copies of its songs. Spotify removes a song by name,
/// with every copy of it, so the copies that stay return to their places afterwards. It checks
/// each step, because a mistake here would lose songs of the user.
/// </summary>
/// <param name="pauseMs">Time between requests, so that Spotify does not refuse them.</param>
internal sealed class DuplicateRemover(SpotifyClient spotify, int pauseMs)
{
    private const int TracksPerPage = 50;
    private const int TracksPerRequest = 100;
    private const int CountAttempts = 4;

    private string _version = "";
    private int _generation;

    /// <summary>How many songs the playlist must have before the next ones return.</summary>
    private int _expectedTotal;

    internal MediaItem Playlist { get; private set; }
    internal List<PlaylistRow> Rows { get; private set; } = [];
    internal int Total { get; private set; }
    internal int ReadCount { get; private set; }
    internal bool IsLoading { get; private set; }
    internal bool IsRemoving { get; private set; }

    /// <summary>
    /// Songs that Spotify removed with their copies and that have not returned yet, from the first
    /// place to the last. It only stays full if a request failed.
    /// </summary>
    internal List<PlaylistRow> Missing { get; private set; } = [];

    internal event Action Changed;

    private string Path => "playlists/" + Playlist.Id;

    /// <summary>Stops reading. What was being removed always finishes.</summary>
    internal void Cancel()
    {
        _generation++;
        IsLoading = false;
    }

    /// <returns>Whether the playlist was read whole.</returns>
    internal async Task<bool> LoadAsync(MediaItem playlist)
    {
        int generation = ++_generation;
        Playlist = playlist;
        Rows = [];
        ReadCount = 0;
        Total = playlist.Count;
        IsLoading = true;
        Changed?.Invoke();
        try
        {
            string version = await ReadVersionAsync();
            List<PlaylistRow> rows = [];
            bool hasMore = true;
            for (int offset = 0; hasMore; )
            {
                if (generation != _generation)
                    return false;
                var page = await spotify.SendAsync(
                    $"{Path}/items?limit={TracksPerPage}&offset={offset}"
                );
                if (generation != _generation)
                    return false;
                var items = page?["items"] as JsonArray ?? [];
                rows.AddRange(ParseRows(items, offset));
                offset += items.Count;
                ReadCount = offset;
                Total = GetNumber(page, "total", offset);
                hasMore = items.Count > 0 && page["next"] != null;
                Changed?.Invoke();
                if (hasMore)
                    await Task.Delay(pauseMs);
            }
            _version = version;
            Rows = rows;
            return true;
        }
        finally
        {
            if (generation == _generation)
                IsLoading = false;
            Changed?.Invoke();
        }
    }

    internal static IEnumerable<PlaylistRow> ParseRows(JsonArray items, int offset)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var song = Song.Parse(items[i]?["item"] ?? items[i]?["track"]);
            if (song == null)
                continue;
            // The playlist holds the edition that it was given, not the one for this country.
            string id = song.Original != "" ? song.Original : song.Id;
            yield return new(
                song with
                {
                    Id = id,
                    Added = GetText(items[i], "added_at"),
                },
                offset + i
            );
        }
    }

    /// <summary>It changes each time that someone changes the playlist.</summary>
    private async Task<string> ReadVersionAsync() =>
        GetText(await spotify.SendAsync(Path + "?fields=snapshot_id"), "snapshot_id");

    /// <returns>False if the playlist changed since it was read, and nothing was removed.</returns>
    internal async Task<bool> RemoveAsync(List<PlaylistRow> removed)
    {
        if (IsRemoving || IsLoading || Missing.Count > 0 || removed.Count == 0)
            return true;
        IsRemoving = true;
        Changed?.Invoke();
        try
        {
            if (await ReadVersionAsync() != _version)
                return false;
            var ids = removed.Select(row => row.Song.Id).ToHashSet();
            var places = removed.Select(row => row.Position).ToHashSet();
            var staying = Rows.Where(row => !places.Contains(row.Position)).ToList();
            var returning = staying
                .Where(row => ids.Contains(row.Song.Id))
                .Select(row => row with { Position = GetNewPlace(row, removed) })
                .ToList();
            foreach (var group in ids.Chunk(TracksPerRequest))
            {
                var gone = group.ToHashSet();
                await spotify.SendAsync(
                    Path + "/items",
                    "DELETE",
                    new { items = group.Select(id => new { uri = id }).ToArray() }
                );
                // From now on these are missing, whatever happens with the next request.
                Total -= Rows.Count(row => gone.Contains(row.Song.Id));
                _expectedTotal = Total;
                Missing =
                [
                    .. Missing
                        .Concat(returning.Where(row => gone.Contains(row.Song.Id)))
                        .OrderBy(row => row.Position),
                ];
            }
            Rows = staying
                .Select(row => row with { Position = GetNewPlace(row, removed) })
                .ToList();
            await ReturnAsync();
            return true;
        }
        finally
        {
            IsRemoving = false;
            Changed?.Invoke();
        }
    }

    private static int GetNewPlace(PlaylistRow row, List<PlaylistRow> removed) =>
        row.Position - removed.Count(other => other.Position < row.Position);

    /// <summary>Tries again to return the songs that are missing.</summary>
    internal async Task ReturnMissingAsync()
    {
        if (IsRemoving)
            return;
        IsRemoving = true;
        Changed?.Invoke();
        try
        {
            await ReturnAsync();
        }
        finally
        {
            IsRemoving = false;
            Changed?.Invoke();
        }
    }

    private async Task ReturnAsync()
    {
        if (Missing.Count > 0 && !await HasExpectedTotalAsync())
            throw new InvalidOperationException(
                Translate("Spotify has not finished removing the copies. Try again in a moment.")
            );
        await InsertAsync(Missing);
        // Without it the next change reads the playlist again, which is safe.
        var answer = await spotify.TrySendAsync(Path + "?fields=snapshot_id");
        _version = GetText(answer, "snapshot_id");
    }

    /// <summary>
    /// The documentation does not say that every copy goes. If they did not, returning a song
    /// would make one more.
    /// </summary>
    private async Task<bool> HasExpectedTotalAsync()
    {
        for (int attempt = 0; attempt < CountAttempts; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(pauseMs * 2);
            var page = await spotify.SendAsync(Path + "/items?limit=1&offset=0");
            if (GetNumber(page, "total", -1) == _expectedTotal)
                return true;
        }
        return false;
    }

    /// <summary>Puts songs in their places. The list keeps only those that are not there yet.</summary>
    /// <param name="rows">From the first place to the last, which keeps the places right.</param>
    private async Task InsertAsync(List<PlaylistRow> rows)
    {
        while (rows.Count > 0)
        {
            // Songs that go together need one request.
            int start = rows[0].Position;
            int count = rows.Take(TracksPerRequest)
                .TakeWhile((row, i) => row.Position == start + i)
                .Count();
            await spotify.SendAsync(
                Path + "/items",
                "POST",
                new
                {
                    uris = rows.Take(count).Select(row => row.Song.Id).ToArray(),
                    position = start,
                }
            );
            rows.RemoveRange(0, count);
            _expectedTotal += count;
            Total += count;
        }
    }

    /// <summary>Returns the copies that were removed. The playlist is read again later.</summary>
    /// <returns>False if the playlist changed meanwhile, and nothing returned.</returns>
    internal async Task<bool> UndoAsync(List<PlaylistRow> removed)
    {
        if (IsRemoving || Missing.Count > 0)
            return false;
        IsRemoving = true;
        Changed?.Invoke();
        try
        {
            if (await ReadVersionAsync() != _version)
                return false;
            await InsertAsync(removed.OrderBy(row => row.Position).ToList());
            return true;
        }
        finally
        {
            IsRemoving = false;
            Changed?.Invoke();
        }
    }
}
