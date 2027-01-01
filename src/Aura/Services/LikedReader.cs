namespace Aura;

/// <summary>
/// Reads all the Liked Songs once, page by page and without hurry, so that the shuffle and the DJ
/// choose from the whole list. It goes on while the user is elsewhere, and after closing Aura it
/// continues where it was.
/// </summary>
internal sealed class LikedReader(IAppHost host) : AppService(host)
{
    /// <param name="Offset">Where the next page starts. Spotify also counts songs that it cannot show.</param>
    internal sealed record Progress(int Total, int Offset, List<Song> Tracks);

    private const int PageSize = 50;

    // Spotify stops answering for hours when it is asked too much.
    private const int PauseMs = 1000;
    private const int PagesPerSave = 20;
    private const int FirstRetryMs = 60000;
    private const int LongestRetryMs = 15 * 60000;

    // Opening Aura already asks for several things.
    private const int ResumeDelayMs = 60000;

    private Progress _progress;
    private Task _fileWriting = Task.CompletedTask;

    private static string ProgressFile => ServiceSecret.GetFile("library-progress");

    /// <summary>It is on its way to the whole list, also while it waits.</summary>
    internal bool IsRunning { get; set; }

    /// <summary>Spotify does not answer, and Aura will ask again later.</summary>
    internal bool IsWaiting { get; private set; }

    internal bool IsReading => IsRunning && !IsWaiting;

    /// <summary>More songs are here.</summary>
    internal event Action<Progress> Advanced;

    /// <summary>The whole list is saved on this PC.</summary>
    internal event Action Completed;

    /// <summary>Goes on with a reading that was cut when Aura closed.</summary>
    internal async Task ResumeAsync()
    {
        if (!File.Exists(ProgressFile))
            return;
        await Task.Delay(ResumeDelayMs);
        if (!IsClosed && Spotify.Connected)
            await ReadAsync();
    }

    internal void Forget()
    {
        _progress = null;
        // Windows does not delete a file while it is being written.
        _fileWriting.Wait();
        ServiceSecret.Delete(ProgressFile);
    }

    internal async Task ReadAsync()
    {
        if (IsRunning)
            return;
        IsRunning = true;
        int sessionEpoch = Spotify.SessionEpoch;
        bool IsCurrent() => !IsClosed && sessionEpoch == Spotify.SessionEpoch;
        int retryMs = FirstRetryMs;
        int pagesRead = 0;
        // The list can have changed since the last time.
        bool mustCompare = true;
        try
        {
            if (_progress == null)
            {
                var saved = await Task.Run(ReadProgress);
                if (!IsCurrent())
                    return;
                _progress ??= saved;
            }
            while (true)
            {
                var before = _progress;
                int offset = mustCompare || before == null ? 0 : before.Offset;
                JsonNode page;
                try
                {
                    page = await Spotify.SendAsync(
                        $"{PlaybackSource.LikedPath}?limit={PageSize}&offset={offset}"
                    );
                    retryMs = FirstRetryMs;
                }
                catch (Exception ex)
                    when (ex
                            is InvalidOperationException
                                or HttpRequestException
                                or OperationCanceledException
                    )
                {
                    if (!IsCurrent() || !Spotify.Connected)
                        return;
                    var wait = ex is RateLimitedException limit
                        ? limit.Until - DateTime.UtcNow + TimeSpan.FromSeconds(1)
                        : TimeSpan.FromMilliseconds(retryMs);
                    retryMs = Math.Min(2 * retryMs, LongestRetryMs);
                    IsWaiting = true;
                    Invalidate();
                    await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
                    IsWaiting = false;
                    if (!IsCurrent())
                        return;
                    continue;
                }
                if (!IsCurrent())
                    return;
                // A heart was pressed meanwhile and moved the songs, so this page may not fit.
                if (_progress != before)
                    continue;
                int total = GetNumber(page, "total");
                var tracks = SpotifyClient.ParseTracks(page).ToList();
                if (offset == 0)
                {
                    _progress = Continue(before, tracks, total);
                    mustCompare = false;
                }
                else if (total != before.Total)
                {
                    mustCompare = true;
                    continue;
                }
                else
                    _progress = new(total, offset + PageSize, [.. before.Tracks, .. tracks]);
                LikedSongs.AddListed(tracks);
                Advanced?.Invoke(_progress);
                Invalidate();
                if (_progress.Offset >= total)
                {
                    await LikedSongs.SaveAsync(total, _progress.Tracks);
                    if (!IsCurrent())
                        return;
                    Forget();
                    Completed?.Invoke();
                    return;
                }
                if (++pagesRead % PagesPerSave == 0)
                {
                    var reached = _progress;
                    _fileWriting = Task.Run(() => WriteProgress(reached));
                    await _fileWriting;
                }
                if (!IsTestMode)
                    await Task.Delay(PauseMs);
                if (!IsCurrent())
                    return;
            }
        }
        finally
        {
            IsRunning = IsWaiting = false;
        }
    }

    /// <summary>Keeps what was read if new songs are the only difference, or starts again.</summary>
    private static Progress Continue(Progress before, List<Song> firstPage, int total)
    {
        if (
            before != null
            && LikedSongs.MergeFirstPage(before.Tracks, before.Total, firstPage, total)
                is { } merged
        )
            return new(total, before.Offset + total - before.Total, merged);
        return new(total, PageSize, firstPage);
    }

    /// <summary>A heart pressed in Aura, in the middle of the reading.</summary>
    internal void Apply(Song track, LikeChange change)
    {
        if (_progress is not { } progress)
            return;
        if (change.IsSaved)
        {
            _progress = new(progress.Total + 1, progress.Offset + 1, [track, .. progress.Tracks]);
            return;
        }
        var kept = progress.Tracks.Where(known => known.Id != change.TrackId).ToList();
        int removed = progress.Tracks.Count - kept.Count;
        _progress = new(progress.Total - 1, progress.Offset - removed, kept);
    }

    private static Progress ReadProgress()
    {
        try
        {
            string text = ServiceSecret.Read(ProgressFile);
            var saved = text == "" ? null : JsonSerializer.Deserialize<Progress>(text);
            return saved?.Tracks == null ? null : saved;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void WriteProgress(Progress progress)
    {
        try
        {
            ServiceSecret.Save(ProgressFile, JsonSerializer.Serialize(progress));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Closing Aura now would start the list again. Nothing else is lost.
        }
    }
}
