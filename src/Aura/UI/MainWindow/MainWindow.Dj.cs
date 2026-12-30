namespace Aura;

internal sealed partial class MainWindow
{
    private const string DjSourceName = "Aura DJ";
    private const int DjPastTracks = 10;
    private const int DjTracksBeforeExtending = 4;

    private int _djTicket;
    private bool _isBuildingDj;
    private bool _isExtendingDj;
    private int _djPoolSize;
    private DjMixer _djMixer;
    private DjLevel _djLevel;
    private ListeningTaste _taste;

    private ListeningTaste Taste =>
        _taste ??= _isTestMode
            ? new()
            : ListeningTaste.Load(_spotify.ClientId, ListeningTaste.DefaultFile);

    private void SaveTaste()
    {
        if (_isTestMode || !_spotify.Connected)
            return;
        try
        {
            Taste.Save(_spotify.ClientId, ListeningTaste.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Playback matters more. The next change tries again.
        }
    }

    private void ForgetDj()
    {
        _djMixer = null;
        _taste = null;
        if (_isTestMode)
            return;
        try
        {
            File.Delete(ListeningTaste.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast(Translate("Windows couldn't delete what the DJ learned."));
        }
    }

    /// <summary>Each press should start differently from what was already coming next.</summary>
    private void AvoidNextTrack(List<Song> order)
    {
        if (order.Count > 1 && order[0].Id == _upcoming.FirstOrDefault()?.Id)
            (order[0], order[1]) = (order[1], order[0]);
    }

    /// <summary>The track that will sound first if the user starts the DJ now.</summary>
    private Song GetNextOpener()
    {
        var order = _dailyMix.Where(track => track.Id != _currentTrack?.Id).Take(2).ToList();
        AvoidNextTrack(order);
        return order.FirstOrDefault();
    }

    private async Task StartDjAsync(bool likedOnly)
    {
        if (_isBuildingDj)
            return;
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        int ticket = ++_djTicket;
        bool startedFromHome = _overlay == Overlay.None;
        int sessionEpoch = _spotify.SessionEpoch;
        bool IsCurrent() =>
            !IsDisposed
            && sessionEpoch == _spotify.SessionEpoch
            && ticket == _djTicket
            && (_overlay == Overlay.Dj || startedFromHome);
        _djPoolSize = 0;
        _isBuildingDj = true;
        Invalidate();
        try
        {
            var level = likedOnly ? DjLevel.Familiar : Taste.Level;
            // Home already prepared this mix and shows its first track.
            var order = likedOnly ? [] : TakeDailyMix();
            var mixer = _dailyMixer;
            if (order.Count == 0)
            {
                mixer = await BuildDjMixerAsync(likedOnly, IsCurrent);
                if (mixer == null)
                    return;
                order = mixer.Build(
                    level,
                    Taste,
                    DjMixer.SessionLength,
                    DateTimeOffset.UtcNow,
                    excluded: new[] { _currentTrack }.OfType<Song>()
                );
            }
            AvoidNextTrack(order);
            if (order.Count == 0)
            {
                ShowToast(Translate("Like more songs or try another mix."));
                return;
            }
            if (_overlay != Overlay.None)
                CloseOverlay();
            if (_spotifyShuffle)
                await SendPlayerCommandAsync("/shuffle?state=false");
            _spotifyShuffle = false;
            ClearShuffle();
            var opener = order[0];
            await SendPlayerCommandAsync("/play", selected: opener, transmit: async () =>
            {
                int openerPositionMs = 0;
                if (level != DjLevel.Familiar)
                    (order, openerPositionMs) = await AddDiscoveriesAsync(mixer, level, order);
                await TransmitCommandAsync(
                    "/play",
                    "PUT",
                    GetContinueCommand(opener, order.Skip(1).ToList(), openerPositionMs)
                );
            });
            if (sessionEpoch != _spotify.SessionEpoch || IsDisposed)
                return;
            _djMixer = mixer;
            _djLevel = level;
            ShowDjQueue(order, opener);
            ShowToast(
                new Toast(
                    Translate("Mix ready"),
                    FormatTrackCount(order.Count),
                    opener.Cover,
                    Translate("View queue"),
                    () =>
                    {
                        if (_overlay != Overlay.Queue)
                            ToggleOverlay(Overlay.Queue);
                    }
                ),
                6
            );
            PlanDailyMix();
        }
        finally
        {
            if (ticket == _djTicket)
                _isBuildingDj = false;
        }
    }

    /// <summary>
    /// Starts the first track, mixes in what Spotify recommends after it and rebuilds the rest.
    /// Returns the position too, because the first track is already playing.
    /// </summary>
    private async Task<(List<Song> Order, int PositionMs)> AddDiscoveriesAsync(
        DjMixer mixer,
        DjLevel level,
        List<Song> order
    )
    {
        var opener = order[0];
        int? positionMs = null;
        var sincePosition = new Stopwatch();
        if (_prefersLocalOutput && IsReceiverRunning)
        {
            ShowToast(Translate("Finding songs for you…"), 8);
            try
            {
                (var recommended, positionMs) = await _receiver.PlayAndRecommendAsync(opener.Id);
                sincePosition.Start();
                mixer.AddRecommended(recommended);
                Taste.RecordRelated(opener, recommended);
                SaveTaste();
            }
            catch (Exception ex)
                when (ex is InvalidOperationException or OperationCanceledException)
            {
                // The mix is still valid without them.
            }
        }
        if (!mixer.HasNewTracks)
            await AddArtistTracksAsync(mixer);
        HideToast();
        order =
        [
            opener,
            .. mixer.Build(
                level,
                Taste,
                DjMixer.SessionLength - 1,
                DateTimeOffset.UtcNow,
                [opener],
                new[] { _previousTrack }.OfType<Song>()
            ),
        ];
        return (
            order,
            positionMs is int startMs
                ? startMs + (int)sincePosition.ElapsedMilliseconds + PlayCommandLatencyMs
                : 0
        );
    }

    /// <summary>Less adventurous than recommendations, but works on any output.</summary>
    private async Task AddArtistTracksAsync(DjMixer mixer)
    {
        var artists = mixer.PickArtists(3);
        var results = await Task.WhenAll(
            artists.Select(artist => TryReadAsync(BuildArtistTracksPath(artist.PrimaryArtist)))
        );
        for (int i = 0; i < artists.Count; i++)
            mixer.AddRecommended(
                SpotifyClient
                    .ParseTracks(results[i]?["tracks"])
                    .Where(track => track.ArtistId == artists[i].ArtistId)
                    .ToList()
            );
    }

    private void ShowDjQueue(List<Song> items, Song current)
    {
        _playbackSource = new(DjSourceName, null, items);
        if (_currentTrack?.Id != current.Id)
            return;
        _upcoming.Clear();
        _upcoming.AddRange(items.Skip(items.IndexOf(current) + 1));
        _queueOwnerId = current.Id;
        Invalidate();
    }

    /// <summary>
    /// After an early skip, chooses again what follows. It uses the track change the user already
    /// asked for, so the music is not interrupted twice.
    /// </summary>
    private async Task<bool> TryReplanDjAsync(Song skipped)
    {
        PlaybackSource source = _playbackSource;
        if (
            source?.Name != DjSourceName
            || _djMixer == null
            || _spotifyShuffle
            || _upcoming.Count == 0
            || _queueOwnerId != skipped.Id
        )
            return false;
        int index = source.Items.FindIndex(track => track.Id == skipped.Id);
        if (index < 0)
            return false;
        // Keep the visible next track unless it is by the artist that was just skipped.
        var next = _upcoming[0];
        List<Song> opening = next.PrimaryArtist == skipped.PrimaryArtist ? [] : [next];
        var rest = _djMixer.Build(
            _djLevel,
            Taste,
            DjMixer.SessionLength - opening.Count,
            DateTimeOffset.UtcNow,
            opening,
            [skipped]
        );
        List<Song> planned = [.. opening, .. rest];
        if (planned.Count == 0)
            return false;
        var past = source.Items.Take(index + 1).TakeLast(DjPastTracks).ToList();
        List<Song> items = [.. past, .. planned];
        await PlaySourceAsync(new(DjSourceName, null, items), past.Count);
        ShowDjQueue(items, planned[0]);
        return true;
    }

    private bool IsDjEnding()
    {
        if (
            _playbackSource?.Name != DjSourceName
            || !_isPlaying
            || _isExtendingDj
            || _spotify.IsPlayerLimited
            || _spotifyShuffle
            || _shuffledTrackId != ""
        )
            return false;
        int index = _playbackSource.Items.FindIndex(track => track.Id == _currentTrack?.Id);
        return index >= 0 && _playbackSource.Items.Count - index - 1 <= DjTracksBeforeExtending;
    }

    /// <summary>Adds more tracks when few remain, right after a track starts.</summary>
    private async Task ExtendDjAsync()
    {
        _isExtendingDj = true;
        PlaybackSource source = _playbackSource;
        var current = _currentTrack;
        int sessionEpoch = _spotify.SessionEpoch;
        bool IsCurrent() =>
            !IsDisposed
            && sessionEpoch == _spotify.SessionEpoch
            && _playbackSource == source
            && _currentTrack?.Id == current.Id
            && _isPlaying;
        try
        {
            if (_djMixer == null)
            {
                // The session was restored after closing Aura.
                _djLevel = Taste.Level;
                _djMixer = await BuildDjMixerAsync(false, IsCurrent);
            }
            if (_djMixer == null || !IsCurrent())
                return;
            int index = source.Items.FindIndex(track => track.Id == current.Id);
            var kept = source.Items.Skip(Math.Max(0, index - DjPastTracks)).ToList();
            var added = _djMixer.Build(
                _djLevel,
                Taste,
                DjMixer.SessionLength,
                DateTimeOffset.UtcNow,
                kept
            );
            if (added.Count == 0)
                return;
            List<Song> items = [.. kept, .. added];
            await SendPlayerCommandAsync(
                "/play",
                "PUT",
                new
                {
                    uris = items.Select(track => track.Id).ToArray(),
                    offset = new { position = kept.FindIndex(track => track.Id == current.Id) },
                    position_ms = ProgressMs,
                }
            );
            if (IsCurrent())
                ShowDjQueue(items, kept.First(track => track.Id == current.Id));
        }
        finally
        {
            _isExtendingDj = false;
        }
    }

    private async Task<JsonNode> TryReadAsync(string path)
    {
        try
        {
            return await _spotify.SendAsync(path);
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            return null;
        }
    }

    private static (DjLevel Level, string Name)[] DjLevels =>
        [
            (DjLevel.Familiar, Translate("My music")),
            (DjLevel.Balanced, Translate("Balanced")),
            (DjLevel.Discover, Translate("Discover")),
        ];
}
