namespace Aura;

internal sealed partial class MainWindow
{
    // Time Spotify needs to apply an order on Aura PC. Used to continue a track where it will be
    // by then. Raise it if the track jumps back, lower it if it jumps ahead.
    private const int PlayCommandLatencyMs = 250;

    private Song _currentTrack;
    private int _positionMs;
    private int _commandId;
    private bool _isPlaying;
    private bool _isSendingCommand;
    private bool _isPolling;
    private bool _readsLocally;
    private long _positionUpdatedAt;
    private long _nextPollAt;
    private PendingTrackChange _pendingChange;
    private long _confirmedAt;
    private Song _previousTrack;
    private int _syncTicket;
    private readonly SemaphoreSlim _commandGate = new(1, 1);
    private static readonly int[] ConfirmationDelaysMs = [90, 190, 370, 700, 1250];

    private int ProgressMs =>
        _currentTrack == null
            ? 0
            : NativeEngine.GetProgress(
                _positionMs,
                (int)Math.Clamp(NowMs - _positionUpdatedAt, 0, int.MaxValue),
                _currentTrack.Duration,
                _isPlaying
            );

    private sealed record PendingTrackChange(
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

    private bool IsWaitingForTrack => _pendingChange != null && _currentTrack == null;

    private void InvalidatePlayback()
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
        _playbackSource = null;
        InvalidatePlayback();
        _pendingChange = null;
        _previousTrack = null;
        _queueOwnerId = "";
        _upcoming.Clear();
    }

    private void SetPlaybackState(Song value, int positionMs, bool running)
    {
        bool changed = _currentTrack?.Id != value?.Id;
        _currentTrack = value;
        _positionMs = Math.Max(0, positionMs);
        _positionUpdatedAt = NowMs;
        _isPlaying = running;
        if (changed)
            RefreshLyrics();
        ShowPlaybackInTitle();
        Invalidate();
    }

    /// <summary>The taskbar and Alt Tab show the title of the window.</summary>
    private void ShowPlaybackInTitle() =>
        Text = _isPlaying && _currentTrack != null ? $"Aura · {Translate("Now playing")}" : "Aura";

    private Song PredictTrack(string action, Song selected)
    {
        if (selected != null)
            return selected;
        if (
            action == "/next"
            && _currentTrack != null
            && _queueOwnerId == _currentTrack.Id
            && _upcoming.Count > 0
        )
            return _upcoming[0];
        if (action == "/previous" && !_spotifyShuffle && ProgressMs < RestartTrackMs)
            return _previousTrack;
        return null;
    }

    private void BeginTrackChange(string action, Song selected)
    {
        var before = _currentTrack;
        _queueMismatchReported = false;
        var predicted = PredictTrack(action, selected);
        _pendingChange = new PendingTrackChange(
            before?.Id,
            predicted?.Id,
            ProgressMs,
            NowMs,
            selected != null
        );
        if (action == "/next" && predicted != null)
        {
            _upcoming.RemoveAt(0);
            _queueOwnerId = predicted.Id;
        }
        else
        {
            _queueOwnerId = "";
            _upcoming.Clear();
        }
        if (before != null && action != "/previous")
            _previousTrack = before;
        else
            _previousTrack = null;
        SetPlaybackState(predicted, 0, true);
    }

    private async Task LoadSourceTracksAsync(PlaybackSource source, string id)
    {
        try
        {
            var tracks = await _spotify.SendAsync("playlists/" + id + "/items?limit=50&offset=0");
            if (_playbackSource == source && !IsDisposed)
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

    private async Task SyncPlaybackAsync(bool report)
    {
        if (_isPolling || !_spotify.Connected || _isSendingCommand)
            return;
        _isPolling = true;
        int command = _commandId;
        int ticket = ++_syncTicket;
        try
        {
            PendingTrackChange change = _pendingChange;
            int attempts = change != null ? ConfirmationDelaysMs.Length : 1;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                if (change != null && !_isTestMode)
                    await Task.Delay(ConfirmationDelaysMs[attempt]);
                if (!IsCurrentSync(command, ticket))
                    return;
                var state = await ReadPlaybackAsync();
                if (!IsCurrentSync(command, ticket))
                    return;
                string output = GetText(state?["device"], "name");
                if (
                    _prefersLocalOutput
                    && output == SoloistReceiver.DeviceName
                    && GetText(state?["device"], "id") != ""
                    && state?["device"]?["is_restricted"]?.GetValue<bool>() != true
                )
                {
                    _receiverDeviceId = _activeDeviceId = GetText(state["device"], "id");
                    _isReceiverRestricted = false;
                    _receiverScanUntil = 0;
                }
                if (
                    _prefersLocalOutput
                    && output != SoloistReceiver.DeviceName
                    && (
                        _receiverDeviceId == ""
                        || GetText(state?["device"], "id") != _receiverDeviceId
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
                    if (NowMs - change.SentAt < 4200 && !_isTestMode)
                    {
                        _nextPollAt = NowMs + 1250;
                        return;
                    }
                }
                if (state == null && change == null && _isPlaying && NowMs - _confirmedAt < 12000)
                {
                    _nextPollAt = NowMs + 1200;
                    return;
                }
                if (current == null)
                {
                    if (state != null)
                        _outputName = output;
                    else if (!_prefersLocalOutput)
                        _outputName = "";
                    SuspendSession();
                    _nextPollAt = NowMs + GetPollInterval();
                    return;
                }
                if (_isSuspended && !running && current.Id == _currentTrack?.Id)
                {
                    if (remoteMs > 1200 && Math.Abs(_positionMs - remoteMs) > 2000)
                    {
                        _positionMs = remoteMs;
                        _positionUpdatedAt = NowMs;
                        Invalidate();
                    }
                    _outputName = output;
                    _nextPollAt = NowMs + GetPollInterval();
                    return;
                }
                if (change == null && running && HasMissedTrackEnd(current))
                {
                    RunAndReport(PlayPendingQueueAsync);
                    return;
                }
                bool waking = _isSuspended;
                _isSuspended = false;
                if (current.Id != _currentTrack?.Id)
                {
                    bool next =
                        _upcoming.Count > 0
                        && _upcoming[0].Id == current.Id
                        && _queueOwnerId == _currentTrack?.Id;
                    if (next)
                    {
                        _upcoming.RemoveAt(0);
                        _queueOwnerId = current.Id;
                    }
                    else
                    {
                        _keepsRestoredQueue = false;
                        _upcoming.Clear();
                        _queueOwnerId = "";
                    }
                }
                if (
                    current != null
                    && _currentTrack?.Id == current.Id
                    && string.IsNullOrEmpty(current.Cover)
                    && !string.IsNullOrEmpty(_currentTrack.Cover)
                )
                    current = current with { Cover = _currentTrack.Cover };
                bool different = current?.Id != _currentTrack?.Id;
                if (change == null && different)
                {
                    _previousTrack = _currentTrack;
                    if (_currentTrack != null && !waking)
                    {
                        Taste.RecordEnd(_currentTrack, ProgressMs, DateTimeOffset.UtcNow);
                        SaveTaste();
                    }
                }
                if (state != null)
                {
                    _volume = Math.Clamp(
                        GetNumber(state["device"], "volume_percent", _volume),
                        0,
                        100
                    );
                    _repeatMode = GetText(state, "repeat_state") switch
                    {
                        "track" => 2,
                        "context" => 1,
                        _ => 0,
                    };
                    _spotifyShuffle = state["shuffle_state"]?.GetValue<bool>() == true;
                }
                _outputName =
                    state != null ? output
                    : _prefersLocalOutput && _receiverDeviceId != "" ? SoloistReceiver.DeviceName
                    : "";
                _pendingChange = null;
                _confirmedAt = NowMs;
                if (_shuffledTrackId != "" && current?.Id != _shuffledTrackId)
                    ClearShuffle();
                var context = GetText(state?["context"], "uri");
                if (
                    change == null
                    && context.StartsWith("spotify:playlist:")
                    && context != _playbackSource?.ContextUri
                    && _shuffledTrackId == ""
                )
                {
                    MediaItem found = _playlists.FirstOrDefault(item =>
                        "spotify:playlist:" + item.Id == context
                    );
                    _playbackSource = found == null ? null : new(found.Name, context, []);
                    if (found != null && !_isTestMode)
                        RunAndReport(() => LoadSourceTracksAsync(_playbackSource, found.Id));
                }
                else if (
                    change == null
                    && different
                    && _playbackSource?.ContextUri == null
                    && _playbackSource != null
                    && !_playbackSource.Items.Any(track => track.Id == current?.Id)
                )
                    _playbackSource = null;
                SetPlaybackState(current, remoteMs, running);
                if (different || change != null || waking)
                {
                    SaveSession(true);
                    if (!_isTestMode && current != null)
                    {
                        RunAndReport(ReadTrackDetailsAsync);
                    }
                    if (ShowsLyrics && current != null)
                        UpdateLyricsPage();
                    if (!_isTestMode && IsDjEnding())
                        RunAndReport(ExtendDjAsync);
                }
                else if (
                    !_isTestMode
                    && current != null
                    && !IsLikeFresh(current)
                    && !_editionChecks.Contains(current.Id)
                )
                    RunAndReport(() => RefreshCurrentLikeAsync(current));
                int interval = GetPollInterval();
                if (_isPlaying && current.Duration > 0)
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
            _nextPollAt = NowMs + (_pendingChange == null ? 9000 : 1800);
            if (_pendingChange != null && NowMs - _pendingChange.SentAt > 9000)
                _pendingChange = null;
            if (report || _pendingChange != null)
                ShowError(ex);
        }
        finally
        {
            if (ticket == _syncTicket)
                _isPolling = false;
        }
    }

    private async Task SendPlayerCommandAsync(
        string action,
        string method = "PUT",
        object data = null,
        Song selected = null,
        Func<Task> transmit = null,
        bool startsList = false
    )
    {
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        int sessionEpoch = _spotify.SessionEpoch;
        // Send clicks one at a time, but never wait for a state read before skipping.
        await _commandGate.WaitAsync();
        try
        {
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch || !_spotify.Connected)
                return;
            _isSendingCommand = true;
            InvalidatePlayback();
            var before = _currentTrack;
            int positionMs = ProgressMs;
            bool wasPlaying = _isPlaying;
            bool wasRestored = _isSuspended;
            bool wasProtected = _keepsRestoredQueue;
            var previousQueue = (wasRestored || wasProtected) ? _upcoming.ToArray() : null;
            bool changes = action is "/next" or "/previous" || selected != null || startsList;
            if (changes)
            {
                _isSuspended = _keepsRestoredQueue = false;
                BeginTrackChange(action, selected);
            }
            try
            {
                if (transmit == null)
                    await TransmitCommandAsync(action, method, data);
                else
                    await transmit();
                if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                    return;
                if (changes && _pendingChange != null)
                    _pendingChange = _pendingChange with { SentAt = NowMs };
                if (action.StartsWith("/queue"))
                {
                    ShowToast(Translate("Added to the Spotify queue."));
                    _queueOwnerId = "";
                    if (!_isTestMode)
                        RunAndReport(() => ReadQueueAsync(false));
                }
                if (action.StartsWith("/shuffle"))
                {
                    _queueOwnerId = "";
                    if (!_isTestMode)
                        RunAndReport(() => ReadQueueAsync(false));
                }
            }
            catch
            {
                if (!IsDisposed && sessionEpoch == _spotify.SessionEpoch && changes)
                {
                    _pendingChange = null;
                    _previousTrack = null;
                    _queueOwnerId = "";
                    _isSuspended = wasRestored;
                    _keepsRestoredQueue = wasProtected;
                    if (previousQueue != null)
                    {
                        _upcoming.Clear();
                        _upcoming.AddRange(previousQueue);
                        _queueOwnerId = before?.Id ?? "";
                    }
                    SetPlaybackState(before, positionMs, wasPlaying);
                    if (!_isTestMode && !_isSuspended)
                        RunAndReport(() => ReadQueueAsync(false));
                }
                throw;
            }
        }
        finally
        {
            _isSendingCommand = false;
            _commandGate.Release();
            if (_pendingChange != null && !IsDisposed && _spotify.Connected)
                RunAndReport(() => SyncPlaybackAsync(false));
        }
    }

    private bool CanControlLocally => _prefersLocalOutput && IsReceiverRunning;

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
                var state = await _receiver.TryReadPlaybackAsync(_receiverDeviceId);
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
        return await _spotify.SendAsync("me/player");
    }

    /// <summary>Soloist does not tell the recording code, which the heart and the taste use.</summary>
    private Song KeepDetails(Song incoming)
    {
        if (incoming == null || incoming.Isrc != "")
            return incoming;
        var known =
            _currentTrack?.Id == incoming.Id
                ? _currentTrack
                : _upcoming.Find(track => track.Id == incoming.Id);
        return known == null ? incoming : known with { Duration = incoming.Duration };
    }

    /// <summary>
    /// The queue brings the recording code of the current track and the next ones, so that one
    /// request about hearts covers them all.
    /// </summary>
    private async Task ReadTrackDetailsAsync()
    {
        await ReadQueueAsync(false);
        if (_currentTrack != null && !IsDisposed)
            await RefreshCurrentLikeAsync(_currentTrack);
    }

    private int GetPollInterval() =>
        WindowState == FormWindowState.Minimized ? 30000
        : _readsLocally ? 4000
        : _isPlaying ? 15000
        : 30000;

    /// <summary>Goes straight to Soloist when it can, and to the Web API otherwise.</summary>
    private async Task TransmitCommandAsync(string action, string method, object data)
    {
        if (CanControlLocally && data == null)
        {
            try
            {
                if (await _receiver.TryControlActiveAsync(action))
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
            if (!await _receiver.TryTransmitAsync(action, details))
                throw;
            if (details?["uris"] != null)
                ShowToast(
                    Translate("Spotify is limiting Aura. Recommendations will follow this song.")
                );
        }
    }

    private async Task TransmitThroughSpotifyAsync(string action, string method, object data)
    {
        string target = await ResolveOutputAsync(action);
        try
        {
            await _spotify.SendAsync(
                "me/player" + SoloistReceiver.AppendDeviceId(action, target),
                method,
                data
            );
        }
        catch (Exception ex)
            when (ex is NoOutputException
                || ex is PlaybackDeniedException
                    && _prefersLocalOutput
                    && action != ""
                    && IsReceiverRunning
            )
        {
            if (action == "")
                throw;
            if (_prefersLocalOutput && IsReceiverRunning)
            {
                WatchForReceiver();
                string updated = await ResolveOutputAsync(action, true);
                if (updated != "" && target != updated)
                    await _spotify.SendAsync(
                        "me/player" + SoloistReceiver.AppendDeviceId(action, updated),
                        method,
                        data
                    );
                else if (ex is PlaybackDeniedException)
                    throw;
                else
                {
                    OpenLocalAudio();
                    throw new InvalidOperationException(
                        Translate("Choose a song from your playlists or check Aura PC again.")
                    );
                }
            }
            else
            {
                OpenLocalAudio();
                throw new InvalidOperationException(
                    Translate("There's no active output. Set up this PC or choose another device.")
                );
            }
        }
    }
}
