namespace Aura;

internal sealed partial class MainWindow
{
    internal const string DjSourceName = "Aura DJ";
    private const int DjPastTracks = 10;
    private const int DjTracksBeforeExtending = 4;

    private int _djTicket;
    internal bool IsBuildingDj { get; set; }
    private bool _isExtendingDj;
    internal int DjPoolSize { get; set; }
    private DjMixer _djMixer;
    private DjLevel _djLevel;
    private ListeningTaste _taste;

    internal ListeningTaste Taste =>
        _taste ??= IsTestMode
            ? new()
            : ListeningTaste.Load(Spotify.ClientId, ListeningTaste.DefaultFile);

    private void SaveTaste()
    {
        if (IsTestMode || !Spotify.Connected)
            return;
        try
        {
            Taste.Save(Spotify.ClientId, ListeningTaste.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Playback matters more. The next change tries again.
        }
    }

    internal void ForgetDj()
    {
        _djMixer = null;
        _taste = null;
        if (IsTestMode)
            return;
        try
        {
            File.Delete(ListeningTaste.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notices.Show(Translate("Windows couldn't delete what the DJ learned."));
        }
    }

    /// <summary>Each press should start differently from what was already coming next.</summary>
    private void AvoidNextTrack(List<Song> order)
    {
        if (order.Count > 1 && order[0].Id == Upcoming.FirstOrDefault()?.Id)
            (order[0], order[1]) = (order[1], order[0]);
    }

    /// <summary>The track that will sound first if the user starts the DJ now.</summary>
    internal Song GetNextOpener()
    {
        var order = DailyMix.Where(track => track.Id != CurrentTrack?.Id).Take(2).ToList();
        AvoidNextTrack(order);
        return order.FirstOrDefault();
    }

    internal async Task StartDjAsync(bool likedOnly)
    {
        if (IsBuildingDj)
            return;
        if (!Spotify.Connected)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        int ticket = ++_djTicket;
        bool startedFromHome = OpenOverlay == Overlay.None;
        int sessionEpoch = Spotify.SessionEpoch;
        bool IsCurrent() =>
            !IsDisposed
            && sessionEpoch == Spotify.SessionEpoch
            && ticket == _djTicket
            && (OpenOverlay == Overlay.Dj || startedFromHome);
        DjPoolSize = 0;
        IsBuildingDj = true;
        Invalidate();
        try
        {
            var level = likedOnly ? DjLevel.Familiar : Taste.Level;
            // Home already prepared this mix and shows its first track.
            var order = likedOnly ? [] : TakeDailyMix();
            var mixer = DailyMixer;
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
                    excluded: new[] { CurrentTrack }.OfType<Song>()
                );
            }
            AvoidNextTrack(order);
            if (order.Count == 0)
            {
                Notices.Show(Translate("Like more songs or try another mix."));
                return;
            }
            if (OpenOverlay != Overlay.None)
                CloseOverlay();
            if (SpotifyShuffle)
                await SendPlayerCommandAsync("/shuffle?state=false");
            SpotifyShuffle = false;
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
            if (sessionEpoch != Spotify.SessionEpoch || IsDisposed)
                return;
            _djMixer = mixer;
            _djLevel = level;
            ShowDjQueue(order, opener);
            Notices.Show(
                new Toast(
                    Translate("Mix ready"),
                    FormatTrackCount(order.Count),
                    opener.Cover,
                    Translate("View queue"),
                    () =>
                    {
                        if (OpenOverlay != Overlay.Queue)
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
                IsBuildingDj = false;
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
        if (SoloistScreen.PrefersLocalOutput && DevicesScreen.IsReceiverRunning)
        {
            Notices.Show(Translate("Finding songs for you…"), 8);
            try
            {
                (var recommended, positionMs) = await Receiver.PlayAndRecommendAsync(opener.Id);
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
        Notices.Hide();
        order =
        [
            opener,
            .. mixer.Build(
                level,
                Taste,
                DjMixer.SessionLength - 1,
                DateTimeOffset.UtcNow,
                [opener],
                new[] { PreviousTrack }.OfType<Song>()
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
            artists.Select(artist =>
                Spotify.TrySendAsync(ArtistScreen.BuildArtistTracksPath(artist.PrimaryArtist))
            )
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
        Source = new(DjSourceName, null, items);
        if (CurrentTrack?.Id != current.Id)
            return;
        Upcoming.Clear();
        Upcoming.AddRange(items.Skip(items.IndexOf(current) + 1));
        _queueOwnerId = current.Id;
        Invalidate();
    }

    /// <summary>
    /// After an early skip, chooses again what follows. It uses the track change the user already
    /// asked for, so the music is not interrupted twice.
    /// </summary>
    private async Task<bool> TryReplanDjAsync(Song skipped)
    {
        PlaybackSource source = Source;
        if (
            source?.Name != DjSourceName
            || _djMixer == null
            || SpotifyShuffle
            || Upcoming.Count == 0
            || _queueOwnerId != skipped.Id
        )
            return false;
        int index = source.Items.FindIndex(track => track.Id == skipped.Id);
        if (index < 0)
            return false;
        // Keep the visible next track unless it is by the artist that was just skipped.
        var next = Upcoming[0];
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
            Source?.Name != DjSourceName
            || !IsPlaying
            || _isExtendingDj
            || Spotify.IsPlayerLimited
            || SpotifyShuffle
            || _shuffledTrackId != ""
        )
            return false;
        int index = Source.Items.FindIndex(track => track.Id == CurrentTrack?.Id);
        return index >= 0 && Source.Items.Count - index - 1 <= DjTracksBeforeExtending;
    }

    /// <summary>Adds more tracks when few remain, right after a track starts.</summary>
    private async Task ExtendDjAsync()
    {
        _isExtendingDj = true;
        PlaybackSource source = Source;
        var current = CurrentTrack;
        int sessionEpoch = Spotify.SessionEpoch;
        bool IsCurrent() =>
            !IsDisposed
            && sessionEpoch == Spotify.SessionEpoch
            && Source == source
            && CurrentTrack?.Id == current.Id
            && IsPlaying;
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

    internal static (DjLevel Level, string Name)[] DjLevels =>
        [
            (DjLevel.Familiar, Translate("My music")),
            (DjLevel.Balanced, Translate("Balanced")),
            (DjLevel.Discover, Translate("Discover")),
        ];
}
