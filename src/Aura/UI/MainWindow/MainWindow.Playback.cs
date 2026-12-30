namespace Aura;

internal sealed partial class MainWindow
{
    // Time Spotify needs to apply an order on Aura PC. Used to continue a track where it will be
    // by then. Raise it if the track jumps back, lower it if it jumps ahead.
    private const int PlayCommandLatencyMs = 250;

    internal Song CurrentTrack { get; set; }
    private int _positionMs;
    private int _commandId;
    internal bool IsPlaying { get; set; }
    internal bool IsSendingCommand { get; set; }
    private bool _isPolling;
    private bool _readsLocally;
    private long _positionUpdatedAt;
    private long _nextPollAt;
    internal PendingTrackChange PendingChange { get; set; }
    private long _confirmedAt;
    internal Song PreviousTrack { get; set; }
    private int _syncTicket;
    private readonly SemaphoreSlim _commandGate = new(1, 1);
    private static readonly int[] ConfirmationDelaysMs = [90, 190, 370, 700, 1250];

    internal int ProgressMs =>
        CurrentTrack == null
            ? 0
            : NativeEngine.GetProgress(
                _positionMs,
                (int)Math.Clamp(NowMs - _positionUpdatedAt, 0, int.MaxValue),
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
        _isPolling = false;
        _nextPollAt = NowMs + 400;
    }

    private void ResetPlayback()
    {
        ClearShuffle();
        Source = null;
        InvalidatePlayback();
        PendingChange = null;
        PreviousTrack = null;
        _queueOwnerId = "";
        Upcoming.Clear();
    }

    private void SetPlaybackState(Song value, int positionMs, bool running)
    {
        bool changed = CurrentTrack?.Id != value?.Id;
        CurrentTrack = value;
        _positionMs = Math.Max(0, positionMs);
        _positionUpdatedAt = NowMs;
        IsPlaying = running;
        if (changed)
            NowPlayingScreen.RefreshLyrics();
        ShowPlaybackInTitle();
        Invalidate();
    }

    /// <summary>The taskbar and Alt Tab show the title of the window.</summary>
    private void ShowPlaybackInTitle() =>
        Text = IsPlaying && CurrentTrack != null ? $"Aura · {Translate("Now playing")}" : "Aura";

    private Song PredictTrack(string action, Song selected)
    {
        if (selected != null)
            return selected;
        if (
            action == "/next"
            && CurrentTrack != null
            && _queueOwnerId == CurrentTrack.Id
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
            _queueOwnerId = predicted.Id;
        }
        else
        {
            _queueOwnerId = "";
            Upcoming.Clear();
        }
        if (before != null && action != "/previous")
            PreviousTrack = before;
        else
            PreviousTrack = null;
        SetPlaybackState(predicted, 0, true);
    }

    private async Task LoadSourceTracksAsync(PlaybackSource source, string id)
    {
        try
        {
            var tracks = await Spotify.SendAsync("playlists/" + id + "/items?limit=50&offset=0");
            if (Source == source && !IsDisposed)
            {
                source.Items.AddRange(SpotifyClient.ParseTracks(tracks));
                CompleteShownQueue();
                Invalidate();
            }
        }
        catch (Exception) { }
    }

    private bool IsCurrentSync(int id, int ticket) =>
        !IsDisposed && ticket == _syncTicket && id == _commandId;

    internal async Task SyncPlaybackAsync(bool report)
    {
        if (_isPolling || !Spotify.Connected || IsSendingCommand)
            return;
        _isPolling = true;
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
                    SoloistScreen.PrefersLocalOutput
                    && output == SoloistReceiver.DeviceName
                    && GetText(state?["device"], "id") != ""
                    && state?["device"]?["is_restricted"]?.GetValue<bool>() != true
                )
                {
                    SoloistScreen.ReceiverDeviceId = DevicesScreen.ActiveDeviceId = GetText(
                        state["device"],
                        "id"
                    );
                    DevicesScreen.IsReceiverRestricted = false;
                    SoloistScreen.ReceiverScanUntil = 0;
                }
                if (
                    SoloistScreen.PrefersLocalOutput
                    && output != SoloistReceiver.DeviceName
                    && (
                        SoloistScreen.ReceiverDeviceId == ""
                        || GetText(state?["device"], "id") != SoloistScreen.ReceiverDeviceId
                    )
                )
                    state = null;
                var current = KeepDetails(Song.Parse(state?["item"]));
                int remoteMs = GetNumber(state, "progress_ms");
                bool running = current != null && state?["is_playing"]?.GetValue<bool>() == true;
                if (change != null && change.IsStale(current, remoteMs, running))
                {
                    if (attempt + 1 < attempts)
                        continue;
                    // After several stale states, allow one last attempt on the next tick.
                    if (NowMs - change.SentAt < 4200 && !IsTestMode)
                    {
                        _nextPollAt = NowMs + 1250;
                        return;
                    }
                }
                if (state == null && change == null && IsPlaying && NowMs - _confirmedAt < 12000)
                {
                    _nextPollAt = NowMs + 1200;
                    return;
                }
                if (current == null)
                {
                    if (state != null)
                        DevicesScreen.OutputName = output;
                    else if (!SoloistScreen.PrefersLocalOutput)
                        DevicesScreen.OutputName = "";
                    SuspendSession();
                    _nextPollAt = NowMs + GetPollInterval();
                    return;
                }
                if (IsSuspended && !running && current.Id == CurrentTrack?.Id)
                {
                    if (remoteMs > 1200 && Math.Abs(_positionMs - remoteMs) > 2000)
                    {
                        _positionMs = remoteMs;
                        _positionUpdatedAt = NowMs;
                        Invalidate();
                    }
                    DevicesScreen.OutputName = output;
                    _nextPollAt = NowMs + GetPollInterval();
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
                        && _queueOwnerId == CurrentTrack?.Id;
                    if (next)
                    {
                        Upcoming.RemoveAt(0);
                        _queueOwnerId = current.Id;
                    }
                    else
                    {
                        _keepsRestoredQueue = false;
                        Upcoming.Clear();
                        _queueOwnerId = "";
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
                        Taste.RecordEnd(CurrentTrack, ProgressMs, DateTimeOffset.UtcNow);
                        SaveTaste();
                    }
                }
                if (state != null)
                {
                    Volume = Math.Clamp(
                        GetNumber(state["device"], "volume_percent", Volume),
                        0,
                        100
                    );
                    RepeatMode = GetText(state, "repeat_state") switch
                    {
                        "track" => 2,
                        "context" => 1,
                        _ => 0,
                    };
                    SpotifyShuffle = state["shuffle_state"]?.GetValue<bool>() == true;
                }
                DevicesScreen.OutputName =
                    state != null ? output
                    : SoloistScreen.PrefersLocalOutput && SoloistScreen.ReceiverDeviceId != ""
                        ? SoloistReceiver.DeviceName
                    : "";
                PendingChange = null;
                _confirmedAt = NowMs;
                if (_shuffledTrackId != "" && current?.Id != _shuffledTrackId)
                    ClearShuffle();
                var context = GetText(state?["context"], "uri");
                if (
                    change == null
                    && context.StartsWith("spotify:playlist:")
                    && context != Source?.ContextUri
                    && _shuffledTrackId == ""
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
                    if (NowPlayingScreen.ShowsLyrics && current != null)
                        NowPlayingScreen.UpdateLyricsPage();
                    if (!IsTestMode && IsDjEnding())
                        RunAndReport(ExtendDjAsync);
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
                _nextPollAt = NowMs + interval;
                return;
            }
        }
        catch (Exception ex)
        {
            if (!IsCurrentSync(command, ticket))
                return;
            _nextPollAt = NowMs + (PendingChange == null ? 9000 : 1800);
            if (PendingChange != null && NowMs - PendingChange.SentAt > 9000)
                PendingChange = null;
            if (report || PendingChange != null)
                Notices.ShowError(ex);
        }
        finally
        {
            if (ticket == _syncTicket)
                _isPolling = false;
        }
    }

    internal async Task SendPlayerCommandAsync(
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
            GuideScreen.OpenWelcome();
            return;
        }
        int sessionEpoch = Spotify.SessionEpoch;
        // Send clicks one at a time, but never wait for a state read before skipping.
        await _commandGate.WaitAsync();
        try
        {
            if (IsDisposed || sessionEpoch != Spotify.SessionEpoch || !Spotify.Connected)
                return;
            IsSendingCommand = true;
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
                if (IsDisposed || sessionEpoch != Spotify.SessionEpoch)
                    return;
                if (changes && PendingChange != null)
                    PendingChange = PendingChange with { SentAt = NowMs };
                if (action.StartsWith("/queue"))
                {
                    Notices.Show(Translate("Added to the Spotify queue."));
                    _queueOwnerId = "";
                    if (!IsTestMode)
                        RunAndReport(() => ReadQueueAsync(false));
                }
                if (action.StartsWith("/shuffle"))
                {
                    _queueOwnerId = "";
                    if (!IsTestMode)
                        RunAndReport(() => ReadQueueAsync(false));
                }
            }
            catch
            {
                if (!IsDisposed && sessionEpoch == Spotify.SessionEpoch && changes)
                {
                    PendingChange = null;
                    PreviousTrack = null;
                    _queueOwnerId = "";
                    IsSuspended = wasRestored;
                    _keepsRestoredQueue = wasProtected;
                    if (previousQueue != null)
                    {
                        Upcoming.Clear();
                        Upcoming.AddRange(previousQueue);
                        _queueOwnerId = before?.Id ?? "";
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
            if (PendingChange != null && !IsDisposed && Spotify.Connected)
                RunAndReport(() => SyncPlaybackAsync(false));
        }
    }

    internal bool CanControlLocally =>
        SoloistScreen.PrefersLocalOutput && DevicesScreen.IsReceiverRunning;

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
                var state = await Receiver.TryReadPlaybackAsync(SoloistScreen.ReceiverDeviceId);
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

    /// <summary>Soloist does not tell the recording code, which the heart and the taste use.</summary>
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
        if (CurrentTrack != null && !IsDisposed)
            await LikedSongs.RefreshAsync(CurrentTrack, Upcoming);
    }

    private int GetPollInterval() =>
        WindowState == FormWindowState.Minimized ? 30000
        : _readsLocally ? 4000
        : IsPlaying ? 15000
        : 30000;

    /// <summary>Goes straight to Soloist when it can, and to the Web API otherwise.</summary>
    private async Task TransmitCommandAsync(string action, string method, object data)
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
                Notices.Show(
                    Translate("Spotify is limiting Aura. Recommendations will follow this song.")
                );
        }
    }

    private async Task TransmitThroughSpotifyAsync(string action, string method, object data)
    {
        string target = await SoloistScreen.ResolveOutputAsync(action);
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
                    && SoloistScreen.PrefersLocalOutput
                    && action != ""
                    && DevicesScreen.IsReceiverRunning
            )
        {
            if (action == "")
                throw;
            if (SoloistScreen.PrefersLocalOutput && DevicesScreen.IsReceiverRunning)
            {
                SoloistScreen.WatchForReceiver();
                string updated = await SoloistScreen.ResolveOutputAsync(action, true);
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
                    SoloistScreen.Open();
                    throw new InvalidOperationException(
                        Translate("Choose a song from your playlists or check Aura PC again.")
                    );
                }
            }
            else
            {
                SoloistScreen.Open();
                throw new InvalidOperationException(
                    Translate("There's no active output. Set up this PC or choose another device.")
                );
            }
        }
    }
}
