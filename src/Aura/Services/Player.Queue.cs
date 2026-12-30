namespace Aura;

internal sealed partial class Player
{
    private const int MaxListTracks = 80;
    private int _shuffleTicket;
    private bool _queueConfirmed;
    internal string ShuffledTrackId { get; set; } = "";
    private long _shuffleGraceUntil;
    internal bool IsLoadingQueue { get; set; }
    private bool _queueMismatchReported;
    internal string QueueOwnerId { get; set; } = "";
    private int _queueTicket;
    private HashSet<string> _recommendedIds = [];
    internal PlaybackSource Source { get; set; }

    internal bool IsShuffling { get; set; }

    internal void ClearShuffle()
    {
        PendingShuffle = null;
        ShuffledTrackId = "";
        _shuffleGraceUntil = 0;
        _shuffleTicket++;
        IsShuffling = false;
        IsQueueEdited = false;
        _queueChanges.Clear();
    }

    internal async Task PlaySourceAsync(PlaybackSource source, int index)
    {
        if (index < 0 || index >= source.Items.Count)
            return;
        var track = source.Items[index];
        int sessionEpoch = Spotify.SessionEpoch;
        ClearShuffle();
        if (source.ContextUri != null)
            await SendCommandAsync(
                "/play",
                "PUT",
                new { context_uri = source.ContextUri, offset = new { uri = track.Id } },
                track
            );
        else
            await SendCommandAsync("/play", "PUT", GetTrackListCommand(source, index), track);
        if (sessionEpoch == Spotify.SessionEpoch && !IsClosed)
            Source = source;
    }

    /// <summary>
    /// Plays only the chosen track. Spotify then fills the queue with its own recommendations.
    /// </summary>
    internal async Task PlayWithRecommendationsAsync(PlaybackSource source, int index)
    {
        if (index < 0 || index >= source.Items.Count)
            return;
        var track = source.Items[index];
        int sessionEpoch = Spotify.SessionEpoch;
        bool usesRecommendations = false;
        ClearShuffle();
        await SendCommandAsync("/play", selected: track, transmit: async () =>
        {
            usesRecommendations = await Receiver.TryPlayAsync(track.Id);
            if (!usesRecommendations)
                await TransmitCommandAsync("/play", "PUT", GetTrackListCommand(source, index));
        });
        if (sessionEpoch != Spotify.SessionEpoch || IsClosed)
            return;
        Source = usesRecommendations ? null : source;
        if (usesRecommendations && !IsTestMode)
            RunAndReport(() => WaitForRecommendationsAsync(track.Id));
    }

    // Spotify adds the recommendations shortly after the track starts.
    private async Task WaitForRecommendationsAsync(string trackId)
    {
        foreach (int delayMs in new[] { 700, 1500, 3500 })
        {
            await Task.Delay(delayMs);
            if (IsClosed || CurrentTrack?.Id != trackId || ShuffledTrackId != "")
                return;
            // Soloist tells when they arrive. Only then is it worth asking Spotify.
            if ((await ReadRecommendedAsync()).Count == 0)
                continue;
            await ReadQueueAsync(false);
            return;
        }
    }

    private static object GetTrackListCommand(PlaybackSource source, int index)
    {
        // The DJ rewrites its list while it plays, so earlier tracks are sent too for Previous.
        int past = source.IsDj ? PlaybackSource.DjPastTracks : source.PastTracks;
        int start = Math.Max(0, index - past);
        var uris = source.Items.Skip(start).Take(MaxListTracks).Select(track => track.Id).ToArray();
        return start == index
            ? new { uris }
            : new { uris, offset = new { position = index - start } };
    }

    /// <summary>Changes what follows a track while it keeps its position.</summary>
    internal object GetContinueCommand(Song current, IReadOnlyList<Song> rest, int positionMs)
    {
        // Spotify ignores the position when the current track comes first in the new list. The
        // earlier track goes before it, which also lets Previous return to it. It must be another
        // track: with two copies of the current one, Spotify would play it again afterwards.
        var before = PreviousTrack?.Id != current.Id ? PreviousTrack : null;
        before ??= rest.LastOrDefault(track => track.Id != current.Id);
        List<Song> tracks = before == null ? [current, .. rest] : [before, current, .. rest];
        return new
        {
            uris = tracks.Select(track => track.Id).ToArray(),
            offset = new { position = before == null ? 0 : 1 },
            position_ms = positionMs,
        };
    }

    /// <summary>
    /// Spotify returns 20 tracks at most, and fewer right after a change. Only the first ones are
    /// compared because it can replace any track with another edition that has a different id.
    /// </summary>
    private static bool IsStartOf(List<Song> partial, List<Song> known)
    {
        int compared = Math.Min(3, partial.Count);
        return partial.Count < known.Count
            && partial
                .Take(compared)
                .Select(track => track.Id)
                .SequenceEqual(known.Take(compared).Select(track => track.Id));
    }

    /// <summary>
    /// Right after a list starts, Spotify may show only about four tracks. The rest comes from the
    /// list itself, as long as the answer is the start of what follows in it.
    /// </summary>
    internal void CompleteQueue(string current, List<Song> result)
    {
        if (Source == null || current == null || SpotifyShuffle || ShuffledTrackId != "")
            return;
        // Without a playlist or album, Spotify only received the first tracks of a long list.
        bool playsWholeList =
            Source.ContextUri != null || Source.IsDj || Source.Items.Count <= MaxListTracks;
        int index = Source.Items.FindIndex(track => track.Id == current);
        if (!playsWholeList || index < 0)
            return;
        var tail = Source.Items.Skip(index + 1).ToList();
        if (IsStartOf(result, tail))
            result.AddRange(tail.Skip(result.Count));
    }

    /// <summary>The tracks of the list can arrive after the queue was read.</summary>
    internal void CompleteShownQueue()
    {
        if (CurrentTrack != null && QueueOwnerId == CurrentTrack.Id)
            CompleteQueue(CurrentTrack.Id, Upcoming);
    }

    internal bool IsRecommended(Song track) => _recommendedIds.Contains(track.Id);

    /// <summary>
    /// Where the recommended tail of the queue starts, or the queue length if none.
    /// </summary>
    internal int FindRecommendedStart()
    {
        int start = Upcoming.Count;
        while (start > 0 && IsRecommended(Upcoming[start - 1]))
            start--;
        return start;
    }

    internal async Task PlayFromQueueAsync(Song track, int queueIndex)
    {
        if (queueIndex < 0 || queueIndex >= Upcoming.Count || Upcoming[queueIndex].Id != track.Id)
            return;
        PlaybackSource source = Source;
        if (
            (source?.IsDj == true || source?.FollowsQueue == true)
            && source.Items.FindIndex(t => t.Id == track.Id) is int djAt
            && djAt >= 0
        )
        {
            await PlaySourceAsync(source, djAt);
            return;
        }
        var snapshot = Upcoming.Skip(queueIndex).ToList();
        if (
            ShuffledTrackId == ""
            && source?.ContextUri != null
            && source.Items.FindIndex(t => t.Id == track.Id) is int index
            && index >= 0
        )
        {
            await PlaySourceAsync(source, index);
            return;
        }
        await PlaySourceAsync(new(Translate("Queue"), null, snapshot), 0);
    }

    private static List<Song> ShuffleTracks(
        IEnumerable<Song> songs,
        string currentId,
        string avoidFirstId,
        int count = 40
    )
    {
        var pool = songs
            .Where(track => track.Id != currentId)
            .DistinctBy(track => track.Id)
            .ToList();
        var result = new List<Song>();
        while (pool.Count > 0 && result.Count < count)
        {
            int first = Random.Shared.Next(pool.Count);
            int chosen = first;
            for (int step = 0; step < pool.Count; step++)
            {
                int candidate = (first + step) % pool.Count;
                if (
                    result.Count == 0
                        ? pool[candidate].Id != avoidFirstId
                        : pool[candidate].Artist != result[^1].Artist
                )
                {
                    chosen = candidate;
                    break;
                }
            }
            result.Add(pool[chosen]);
            pool.RemoveAt(chosen);
        }
        return result;
    }

    private async Task<List<Song>> LoadShufflePoolAsync(bool favorites, int sessionEpoch)
    {
        var pool = new List<Song>();
        var paths = new List<string> { "me/tracks?limit=50&offset=0" };
        if (!favorites)
            paths.AddRange(
                Library
                    .Playlists.Items.OrderBy(_ => Random.Shared.Next())
                    .Take(3)
                    .Select(item => "playlists/" + item.Id + "/items?limit=50&offset=0")
            );
        foreach (var path in paths)
        {
            if (IsClosed || sessionEpoch != Spotify.SessionEpoch)
                throw new OperationCanceledException();
            try
            {
                pool.AddRange(SpotifyClient.ParseTracks(await Spotify.SendAsync(path)));
            }
            catch (InvalidOperationException) when (path.StartsWith("playlists/")) { }
        }
        return pool;
    }

    private void ShowShuffledQueue(string id, List<Song> order)
    {
        _queueConfirmed = false;
        _queueTicket++;
        ShuffledTrackId = QueueOwnerId = id;
        _shuffleGraceUntil = NowMs + 5000;
        Upcoming.Clear();
        Upcoming.AddRange(order);
        QueueReplaced?.Invoke();
        Host.PrepareCovers(order.Take(3));
        Invalidate();
    }

    private async Task ConfirmShuffledQueueAsync(int ticket, string id)
    {
        foreach (int wait in new[] { 550, 1400, 3400 })
        {
            await Task.Delay(wait);
            if (
                IsClosed
                || ticket != _shuffleTicket
                || CurrentTrack?.Id != id
                || ShuffledTrackId != id
                || PendingShuffle != null
            )
                return;
            await ReadQueueAsync(false);
            if (_queueConfirmed)
                return;
        }
    }

    /// <param name="source">What to shuffle. Without it, the list that plays.</param>
    internal async Task ShuffleAsync(PlaybackSource source)
    {
        if (!Spotify.Connected)
        {
            Host.AskToSignIn();
            return;
        }
        int ticket = ++_shuffleTicket;
        int sessionEpoch = Spotify.SessionEpoch;
        string id = CurrentTrack?.Id;
        source ??= Source;
        var pool = source?.Items.Count > 0 ? source.Items.ToList() : Upcoming.ToList();
        var previous = Upcoming.ToList();
        IsShuffling = true;
        IsQueueEdited = false;
        _queueChanges.Clear();
        Invalidate();
        try
        {
            if (pool.Count(track => track.Id != id) < 2)
                pool.AddRange(await LoadShufflePoolAsync(false, sessionEpoch));
            if (
                ticket != _shuffleTicket
                || sessionEpoch != Spotify.SessionEpoch
                || IsClosed
                || CurrentTrack?.Id != id
            )
                return;
            var order = ShuffleTracks(pool, id, Upcoming.FirstOrDefault()?.Id);
            if (order.Count == 0)
            {
                ShowToast(Translate("Choose a list with more songs to shuffle."));
                return;
            }
            Shuffled?.Invoke();
            if (id == null)
            {
                await PlaySourceAsync(new(Translate("Shuffle"), null, order), 0);
                return;
            }
            await HoldQueueAsync(id, order);
            if (ticket == _shuffleTicket)
                Source = new(source?.Name ?? Translate("Shuffle"), null, pool);
        }
        catch
        {
            if (ticket != _shuffleTicket || sessionEpoch != Spotify.SessionEpoch)
                return;
            if (CurrentTrack?.Id == id)
            {
                Upcoming.Clear();
                Upcoming.AddRange(previous);
                ClearShuffle();
                if (!IsTestMode)
                    RunAndReport(() => ReadQueueAsync(false));
            }
            throw;
        }
        finally
        {
            if (ticket == _shuffleTicket)
                IsShuffling = false;
        }
    }

    internal async Task RefreshQueueOverlayAsync()
    {
        IsLoadingQueue = true;
        try
        {
            await ReadQueueAsync(true);
        }
        finally
        {
            IsLoadingQueue = false;
        }
    }

    private async Task<List<Song>> ReadRecommendedAsync()
    {
        if (!Output.PrefersLocalOutput || !Output.IsReceiverRunning)
            return [];
        try
        {
            return await Receiver.GetRecommendedAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            // Only the section title depends on this. The queue itself is still valid.
            return [];
        }
    }

    /// <summary>
    /// Spotify can name with another identifier the same track that Soloist plays.
    /// </summary>
    private static bool IsSameTrack(Song first, Song second) =>
        first.Id == second.Id
        || first.Original == second.Id
        || first.Title == second.Title && first.Artist == second.Artist;

    private void AddDetails(Song described)
    {
        if (described == null || CurrentTrack.Isrc != "")
            return;
        string otherId = described.Id != CurrentTrack.Id ? described.Id : described.Original;
        CurrentTrack = CurrentTrack with
        {
            Isrc = described.Isrc,
            Original = otherId,
            Year = described.Year,
        };
    }

    internal async Task RefreshQueueAsync() => await ReadQueueAsync(true);

    internal async Task ReadQueueAsync(bool report)
    {
        if (IsSuspended || CurrentTrack == null)
            return;
        int ticket = ++_queueTicket;
        string wanted = CurrentTrack?.Id;
        try
        {
            var result = await Spotify.SendAsync("me/player/queue");
            var recommended = await ReadRecommendedAsync();
            if (
                IsClosed
                || ticket != _queueTicket
                || wanted != CurrentTrack?.Id
                || IsSuspended
                || result?["queue"] is not JsonArray
            )
                return;
            var current = Song.Parse(result?["currently_playing"]);
            if (current != null && !IsSameTrack(current, CurrentTrack))
                return;
            AddDetails(current);
            var queue = new List<Song>();
            foreach (var row in result?["queue"] as JsonArray ?? new())
                if (Song.Parse(row) is Song track)
                    queue.Add(track);
            if (PendingShuffle != null || IsShuffling || IsReordering)
                return;
            if (ShuffledTrackId == wanted)
            {
                _queueConfirmed = queue
                    .Take(3)
                    .Select(t => t.Id)
                    .SequenceEqual(Upcoming.Take(3).Select(t => t.Id));
                if (!_queueConfirmed && NowMs < _shuffleGraceUntil)
                    return;
                if (!_queueConfirmed && !IsLoadingQueue && !_queueMismatchReported)
                {
                    _queueMismatchReported = true;
                    ShowToast(Translate("Spotify changed the order. This is the device queue."), 4);
                }
            }
            if (_keepsRestoredQueue && Upcoming.Count > 0 && queue.Count == 0)
                return;
            if (current == null && wanted != null)
                return;
            if ((_keepsRestoredQueue || ShuffledTrackId == wanted) && IsStartOf(queue, Upcoming))
                queue.AddRange(Upcoming.Skip(queue.Count));
            else
                _keepsRestoredQueue = false;
            CompleteQueue(wanted, queue);
            Upcoming.Clear();
            Upcoming.AddRange(queue);
            _recommendedIds = recommended.Select(track => track.Id).ToHashSet();
            if (recommended.Count > 0)
            {
                RecommendationsRead?.Invoke(CurrentTrack, recommended);
            }
            Host.PrepareCovers(queue.Take(3));
            // Predict the next track only once Spotify has confirmed the exact source.
            QueueOwnerId = current == null ? "" : wanted;
            SaveSession(true);
            QueueRead?.Invoke();
        }
        catch (Exception) when (!report) { }
    }
}
