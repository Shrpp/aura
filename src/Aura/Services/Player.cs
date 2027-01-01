namespace Aura;

/// <summary>
/// What plays and what follows. It sends the orders of the user to Spotify or Soloist, and
/// keeps the state that the screens show.
/// </summary>
internal sealed partial class Player(IAppHost host) : AppService(host)
{
    // Time Spotify needs to apply an order on Aura PC. Used to continue a track where it will be
    // by then. Raise it if the track jumps back, lower it if it jumps ahead.
    internal const int PlayCommandLatencyMs = 250;
    internal int PositionMs { get; set; }
    private int _commandId;
    internal bool IsPolling { get; set; }
    private bool _readsLocally;
    internal long PositionUpdatedAt { get; set; }
    internal long NextPollAt { get; set; }
    internal long ConfirmedAt { get; set; }
    private int _syncTicket;
    private readonly SemaphoreSlim _commandGate = new(1, 1);

    // How long a silence of Spotify or Soloist is believed to be a pause between two songs.
    private const int StaleStateMs = 4200;
    private const int MissingSongMs = 12000;
    private static readonly int[] ConfirmationDelaysMs = [90, 190, 370, 700, 1250];
    internal List<Song> Upcoming { get; } = [];

    /// <summary>Unlike the position on screen, it goes on past the end of the song.</summary>
    internal long RunningPositionMs => PositionMs + (long)((NowMs - PositionUpdatedAt) * Speed);

    /// <summary>1 is the normal one. Spotify changes it in the playlists that it mixes.</summary>
    internal double Speed { get; private set; } = 1;

    /// <summary>The address of the playlist or album that Spotify plays, or an empty text.</summary>
    internal string ContextUri { get; set; } = "";

    /// <summary>Spotify mixes the songs that play now.</summary>
    internal bool IsMixing => CurrentTrack != null && Library.Mixed.Contains(ContextUri);

    internal Song CurrentTrack { get; set; }

    internal bool IsPlaying { get; set; }

    internal bool IsSendingCommand { get; set; }

    /// <summary>Changes with each order, except the volume, to know if the user did something.</summary>
    internal int OrderCount { get; private set; }

    internal PendingTrackChange PendingChange { get; set; }

    internal Song PreviousTrack { get; set; }

    /// <summary>Another song is on screen. Spotify may not have confirmed it yet.</summary>
    internal event Action TrackChanged;

    /// <summary>Spotify confirmed the song that plays.</summary>
    internal event Action TrackConfirmed;

    /// <summary>The song, its position or whether it sounds.</summary>
    internal event Action StateChanged;

    /// <summary>The user moved to another point of the song.</summary>
    internal event Action Sought;

    /// <summary>Aura decided another order for what follows.</summary>
    internal event Action QueueReplaced;

    /// <summary>The user asked for another order, and it is ready.</summary>
    internal event Action Shuffled;

    /// <summary>Spotify told what follows.</summary>
    internal event Action QueueRead;

    /// <summary>The song that ended or was skipped, and where it was.</summary>
    internal event Action<Song, int> TrackEnded;
    internal event Action<Song, int> TrackSkipped;

    /// <summary>What Spotify recommends after a song.</summary>
    internal event Action<Song, List<Song>> RecommendationsRead;

    /// <summary>The DJ can answer a skip with other songs. Then it returns true.</summary>
    internal Func<Song, Task<bool>> ReplanAfterSkip { get; set; }

    internal int ProgressMs =>
        CurrentTrack == null
            ? 0
            : NativeEngine.GetProgress(
                PositionMs,
                (int)Math.Clamp((NowMs - PositionUpdatedAt) * Speed, 0, int.MaxValue),
                CurrentTrack.Duration,
                IsPlaying
            );

    internal sealed record PendingTrackChange(
        string PreviousId,
        string ExpectedId,
        int PreviousPositionMs,
        long SentAt,
        bool IsExplicit
    )
    {
        internal bool IsStale(Song incoming, int positionMs, bool running)
        {
            if (incoming == null)
                return true;
            if (IsExplicit && incoming.Id != ExpectedId)
                return true;
            if (incoming.Id != PreviousId)
                return false;
            // Previous can restart the same track, and the queue can contain duplicates.
            return !(running && positionMs < 3500 && PreviousPositionMs > positionMs + 900);
        }
    }

    internal bool IsWaitingForTrack => PendingChange != null && CurrentTrack == null;

    internal void InvalidatePlayback()
    {
        _commandId++;
        _syncTicket++;
        _queueTicket++;
        IsPolling = false;
        NextPollAt = NowMs + 400;
    }

    internal void ResetPlayback()
    {
        ClearShuffle();
        Source = null;
        InvalidatePlayback();
        PendingChange = null;
        PreviousTrack = null;
        QueueOwnerId = "";
        Upcoming.Clear();
    }

    internal void SetPlaybackState(Song value, int positionMs, bool running)
    {
        bool changed = CurrentTrack?.Id != value?.Id;
        CurrentTrack = value;
        PositionMs = Math.Max(0, positionMs);
        PositionUpdatedAt = NowMs;
        IsPlaying = running;
        if (changed)
            TrackChanged?.Invoke();
        StateChanged?.Invoke();
        Invalidate();
    }

    private Song PredictTrack(string action, Song selected)
    {
        if (selected != null)
            return selected;
        if (
            action == "/next"
            && CurrentTrack != null
            && QueueOwnerId == CurrentTrack.Id
            && Upcoming.Count > 0
        )
            return Upcoming[0];
        if (action == "/previous" && !SpotifyShuffle && ProgressMs < RestartTrackMs)
            return PreviousTrack;
        return null;
    }

    private void BeginTrackChange(string action, Song selected)
    {
        var before = CurrentTrack;
        _queueMismatchReported = false;
        var predicted = PredictTrack(action, selected);
        PendingChange = new PendingTrackChange(
            before?.Id,
            predicted?.Id,
            ProgressMs,
            NowMs,
            selected != null
        );
        if (action == "/next" && predicted != null)
        {
            Upcoming.RemoveAt(0);
            QueueOwnerId = predicted.Id;
        }
        else
        {
            QueueOwnerId = "";
            Upcoming.Clear();
        }
        if (before != null && action != "/previous")
            PreviousTrack = before;
        else
            PreviousTrack = null;
        Speed = 1;
        SetPlaybackState(predicted, 0, true);
    }

    internal async Task LoadSourceTracksAsync(PlaybackSource source, string id)
    {
        try
        {
            var tracks = await Spotify.SendAsync("playlists/" + id + "/items?limit=50&offset=0");
            if (Source == source && !IsClosed)
            {
                source.Items.AddRange(SpotifyClient.ParseTracks(tracks));
                CompleteShownQueue();
                Invalidate();
            }
        }
        catch (Exception) { }
    }

    private bool IsCurrentSync(int id, int ticket) =>
        !IsClosed && ticket == _syncTicket && id == _commandId;

    internal async Task SyncAsync(bool report)
    {
        if (IsPolling || !Spotify.Connected || IsSendingCommand)
            return;
        IsPolling = true;
        int command = _commandId;
        int ticket = ++_syncTicket;
        try
        {
            PendingTrackChange change = PendingChange;
            int attempts = change != null ? ConfirmationDelaysMs.Length : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (change != null && !IsTestMode)
                    await Task.Delay(ConfirmationDelaysMs[attempt]);
                if (!IsCurrentSync(command, ticket))
                    return;
                var state = await ReadPlaybackAsync();
                if (!IsCurrentSync(command, ticket))
                    return;
                string output = GetText(state?["device"], "name");
                if (
                    Output.PrefersLocalOutput
                    && output == SoloistReceiver.DeviceName
                    && GetText(state?["device"], "id") != ""
                    && state?["device"]?["is_restricted"]?.GetValue<bool>() != true
                )
                {
                    Output.ReceiverDeviceId = Output.ActiveDeviceId = GetText(
                        state["device"],
                        "id"
                    );
                    Output.IsReceiverRestricted = false;
                    Output.ReceiverScanUntil = 0;
                }
                if (
                    Output.PrefersLocalOutput
                    && output != SoloistReceiver.DeviceName
                    && (
                        Output.ReceiverDeviceId == ""
                        || GetText(state?["device"], "id") != Output.ReceiverDeviceId
                    )
                )
                    state = null;
                var current = KeepDetails(Song.Parse(state?["item"]));
                int remoteMs = GetNumber(state, "progress_ms");
                bool running = current != null && state?["is_playing"]?.GetValue<bool>() == true;
                // Soloist says that it plays before it knows the song. It is not a stop: taking it for
                // one emptied the queue and ended the mix of the DJ.
                bool isLoadingSong =
                    current == null && state?["is_playing"]?.GetValue<bool>() == true;
                if (change != null && change.IsStale(current, remoteMs, running))
                {
                    if (attempt + 1 < attempts)
                        continue;
                    // After several stale states, allow one last attempt on the next tick.
                    int waitedMs = (int)(NowMs - change.SentAt);
                    if (
                        isLoadingSong && waitedMs < MissingSongMs
                        || !IsTestMode && waitedMs < StaleStateMs
                    )
                    {
                        NextPollAt = NowMs + 1250;
                        return;
                    }
                }
                if (
                    (state == null || isLoadingSong)
                    && change == null
                    && IsPlaying
                    && NowMs - ConfirmedAt < MissingSongMs
                )
                {
                    NextPollAt = NowMs + 1200;
                    return;
                }
                if (current == null)
                {
                    if (state != null)
                        Output.Name = output;
                    else if (!Output.PrefersLocalOutput)
                        Output.Name = "";
                    SuspendSession();
                    NextPollAt = NowMs + GetPollInterval();
                    return;
                }
                if (IsSuspended && !running && current.Id == CurrentTrack?.Id)
                {
                    if (remoteMs > 1200 && Math.Abs(PositionMs - remoteMs) > 2000)
                    {
                        PositionMs = remoteMs;
                        PositionUpdatedAt = NowMs;
                        Invalidate();
                    }
                    Output.Name = output;
                    NextPollAt = NowMs + GetPollInterval();
                    return;
                }
                if (change == null && running && HasMissedTrackEnd(current))
                {
                    RunAndReport(PlayPendingQueueAsync);
                    return;
                }
                bool waking = IsSuspended;
                IsSuspended = false;
                if (current.Id != CurrentTrack?.Id)
                {
                    bool next =
                        Upcoming.Count > 0
                        && Upcoming[0].Id == current.Id
                        && QueueOwnerId == CurrentTrack?.Id;
                    if (next)
                    {
                        Upcoming.RemoveAt(0);
                        QueueOwnerId = current.Id;
                    }
                    else
                    {
                        _keepsRestoredQueue = false;
                        Upcoming.Clear();
                        QueueOwnerId = "";
                    }
                }
                if (
                    current != null
                    && CurrentTrack?.Id == current.Id
                    && string.IsNullOrEmpty(current.Cover)
                    && !string.IsNullOrEmpty(CurrentTrack.Cover)
                )
                    current = current with { Cover = CurrentTrack.Cover };
                bool different = current?.Id != CurrentTrack?.Id;
                if (change == null && different)
                {
                    PreviousTrack = CurrentTrack;
                    if (CurrentTrack != null && !waking)
                    {
                        TrackEnded?.Invoke(CurrentTrack, ProgressMs);
                    }
                }
                if (state != null)
                {
                    Volume = Math.Clamp(
                        GetNumber(state["device"], "volume_percent", Volume),
                        0,
                        100
                    );
                    RememberVolume(current != null && output == SoloistReceiver.DeviceName);
                    RepeatMode = GetText(state, "repeat_state") switch
                    {
                        "track" => 2,
                        "context" => 1,
                        _ => 0,
                    };
                    SpotifyShuffle = state["shuffle_state"]?.GetValue<bool>() == true;
                }
                Output.Name =
                    state != null ? output
                    : Output.PrefersLocalOutput && Output.ReceiverDeviceId != ""
                        ? SoloistReceiver.DeviceName
                    : "";
                PendingChange = null;
                ConfirmedAt = NowMs;
                if (ShuffledTrackId != "" && current?.Id != ShuffledTrackId)
                    ClearShuffle();
                var context = GetText(state?["context"], "uri");
                ContextUri = context;
                // Only Soloist says it. A podcast can have another speed because the user chose it.
                double? speed = state?["speed"]?.GetValue<double>();
                Speed = speed > 0 ? speed.Value : 1;
                if (speed != null && current.Id.StartsWith("spotify:track:"))
                    Library.Mixed.Learn(context, Speed, change == null && different && !waking);
                if (
                    change == null
                    && context.StartsWith("spotify:playlist:")
                    && context != Source?.ContextUri
                    && ShuffledTrackId == ""
                )
                {
                    MediaItem found = Library.Playlists.Items.FirstOrDefault(item =>
                        "spotify:playlist:" + item.Id == context
                    );
                    Source = found == null ? null : new(found.Name, context, []);
                    if (found != null && !IsTestMode)
                        RunAndReport(() => LoadSourceTracksAsync(Source, found.Id));
                }
                else if (
                    change == null
                    && different
                    && Source?.ContextUri == null
                    && Source != null
                    && !Source.Items.Any(track => track.Id == current?.Id)
                )
                    Source = null;
                SetPlaybackState(current, remoteMs, running);
                if (different || change != null || waking)
                {
                    SaveSession(true);
                    if (!IsTestMode && current != null)
                    {
                        RunAndReport(ReadTrackDetailsAsync);
                    }
                    if (current != null)
                        TrackConfirmed?.Invoke();
                }
                else if (!IsTestMode && current != null && LikedSongs.NeedsCheck(current))
                    RunAndReport(() => LikedSongs.RefreshAsync(current, Upcoming));
                int interval = GetPollInterval();
                if (IsPlaying && current.Duration > 0)
                {
                    int remainingMs = current.Duration - remoteMs;
                    interval = Math.Min(
                        interval,
                        remainingMs > 0 ? Math.Max(450, remainingMs + 100) : 1200
                    );
                }
                NextPollAt = NowMs + interval;
                return;
            }
        }
        catch (Exception ex)
        {
            if (!IsCurrentSync(command, ticket))
                return;
            NextPollAt = NowMs + (PendingChange == null ? 9000 : 1800);
            if (PendingChange != null && NowMs - PendingChange.SentAt > 9000)
                PendingChange = null;
            if (report || PendingChange != null)
                Host.ShowError(ex);
        }
        finally
        {
            if (ticket == _syncTicket)
                IsPolling = false;
        }
    }

    internal async Task SendCommandAsync(
        string action,
        string method = "PUT",
        object data = null,
        Song selected = null,
        Func<Task> transmit = null,
        bool startsList = false
    )
    {
        if (!Spotify.Connected)
        {
            Host.AskToSignIn();
            return;
        }
        int sessionEpoch = Spotify.SessionEpoch;
        // Send clicks one at a time, but never wait for a state read before skipping.
        await _commandGate.WaitAsync();
        try
        {
            if (IsClosed || sessionEpoch != Spotify.SessionEpoch || !Spotify.Connected)
                return;
            IsSendingCommand = true;
            if (!action.StartsWith("/volume"))
                OrderCount++;
            InvalidatePlayback();
            var before = CurrentTrack;
            int positionMs = ProgressMs;
            bool wasPlaying = IsPlaying;
            bool wasRestored = IsSuspended;
            bool wasProtected = _keepsRestoredQueue;
            var previousQueue = (wasRestored || wasProtected) ? Upcoming.ToArray() : null;
            bool changes = action is "/next" or "/previous" || selected != null || startsList;
            if (changes)
            {
                IsSuspended = _keepsRestoredQueue = false;
                BeginTrackChange(action, selected);
            }
            try
            {
                if (transmit == null)
                    await TransmitCommandAsync(action, method, data);
                else
                    await transmit();
                if (IsClosed || sessionEpoch != Spotify.SessionEpoch)
                    return;
                if (changes && PendingChange != null)
                    PendingChange = PendingChange with { SentAt = NowMs };
                if (action.StartsWith("/queue"))
                {
                    ShowToast(Translate("Added to the Spotify queue."));
                    QueueOwnerId = "";
                    if (!IsTestMode)
                        RunAndReport(() => ReadQueueAsync(false));
                }
                if (action.StartsWith("/shuffle"))
                {
                    QueueOwnerId = "";
                    if (!IsTestMode)
                        RunAndReport(() => ReadQueueAsync(false));
                }
            }
            catch
            {
                if (!IsClosed && sessionEpoch == Spotify.SessionEpoch && changes)
                {
                    PendingChange = null;
                    PreviousTrack = null;
                    QueueOwnerId = "";
                    IsSuspended = wasRestored;
                    _keepsRestoredQueue = wasProtected;
                    if (previousQueue != null)
                    {
                        Upcoming.Clear();
                        Upcoming.AddRange(previousQueue);
                        QueueOwnerId = before?.Id ?? "";
                    }
                    SetPlaybackState(before, positionMs, wasPlaying);
                    if (!IsTestMode && !IsSuspended)
                        RunAndReport(() => ReadQueueAsync(false));
                }
                throw;
            }
        }
        finally
        {
            IsSendingCommand = false;
            _commandGate.Release();
            if (PendingChange != null && !IsClosed && Spotify.Connected)
                RunAndReport(() => SyncAsync(false));
        }
    }

    internal bool CanControlLocally => Output.PrefersLocalOutput && Output.IsReceiverRunning;

    /// <summary>
    /// Soloist knows what plays on this PC. Asking it instead of Spotify saves most of the
    /// requests of Aura, which Spotify counts to limit it.
    /// </summary>
    private async Task<JsonNode> ReadPlaybackAsync()
    {
        _readsLocally = false;
        if (CanControlLocally)
        {
            try
            {
                var state = await Receiver.TryReadPlaybackAsync(Output.ReceiverDeviceId);
                _readsLocally = state != null;
                if (_readsLocally)
                    return state;
            }
            catch (Exception ex)
                when (ex is InvalidOperationException or OperationCanceledException)
            {
                // The Web API knows the state too.
            }
        }
        return await Spotify.SendAsync("me/player");
    }

    /// <summary>
    /// Soloist does not tell the recording code, which the heart and the taste use.
    /// </summary>
    private Song KeepDetails(Song incoming)
    {
        if (incoming == null || incoming.Isrc != "")
            return incoming;
        var known =
            CurrentTrack?.Id == incoming.Id
                ? CurrentTrack
                : Upcoming.Find(track => track.Id == incoming.Id);
        return known == null ? incoming : known with { Duration = incoming.Duration };
    }

    /// <summary>
    /// The queue brings the recording code of the current track and the next ones, so that one
    /// request about hearts covers them all.
    /// </summary>
    private async Task ReadTrackDetailsAsync()
    {
        await ReadQueueAsync(false);
        if (CurrentTrack != null && !IsClosed)
            await LikedSongs.RefreshAsync(CurrentTrack, Upcoming);
    }

    private int GetPollInterval() =>
        Host.IsMinimized ? 30000
        : _readsLocally ? 4000
        : IsPlaying ? 15000
        : 30000;

    /// <summary>Goes straight to Soloist when it can, and to the Web API otherwise.</summary>
    internal async Task TransmitCommandAsync(string action, string method, object data)
    {
        if (CanControlLocally && data == null)
        {
            try
            {
                if (await Receiver.TryControlActiveAsync(action))
                    return;
            }
            catch (InvalidOperationException)
            {
                // Soloist refused. Spotify may still accept it, or explain why not.
            }
        }
        try
        {
            await TransmitThroughSpotifyAsync(action, method, data);
        }
        catch (Exception ex)
            when (CanControlLocally && ex is (RateLimitedException or ReceiverNotListedException))
        {
            var details = data == null ? null : JsonSerializer.SerializeToNode(data);
            if (!await Receiver.TryTransmitAsync(action, details))
                throw;
            if (details?["uris"] != null)
                ShowToast(
                    Translate("Spotify is limiting Aura. Recommendations will follow this song.")
                );
        }
    }

    private async Task TransmitThroughSpotifyAsync(string action, string method, object data)
    {
        string target = await Output.ResolveAsync(action);
        try
        {
            await Spotify.SendAsync(
                "me/player" + SoloistReceiver.AppendDeviceId(action, target),
                method,
                data
            );
        }
        catch (Exception ex)
            when (ex is NoOutputException
                || ex is PlaybackDeniedException
                    && Output.PrefersLocalOutput
                    && action != ""
                    && Output.IsReceiverRunning
            )
        {
            if (action == "")
                throw;
            if (Output.PrefersLocalOutput && Output.IsReceiverRunning)
            {
                Output.WatchForReceiver();
                string updated = await Output.ResolveAsync(action, true);
                if (updated != "" && target != updated)
                    await Spotify.SendAsync(
                        "me/player" + SoloistReceiver.AppendDeviceId(action, updated),
                        method,
                        data
                    );
                else if (ex is PlaybackDeniedException)
                    throw;
                else
                {
                    Host.AskForOutput();
                    throw new InvalidOperationException(
                        Translate("Choose a song from your playlists or check Aura PC again.")
                    );
                }
            }
            else
            {
                Host.AskForOutput();
                throw new InvalidOperationException(
                    Translate("There's no active output. Set up this PC or choose another device.")
                );
            }
        }
    }
}
