namespace Aura;

/// <summary>
/// Chooses what to play from the music of the user and what Spotify recommends, and goes on
/// while it sounds.
/// </summary>
internal sealed partial class Dj(IAppHost host, Player player) : AppService(host)
{
    private const int TracksBeforeExtending = 4;
    internal int _ticket { get; set; }
    private bool _isExtending;
    private DjMixer SessionMixer;
    private DjLevel SessionLevel;
    private ListeningTaste LoadedTaste;
    internal bool IsBuilding { get; set; }

    internal int PoolSize { get; set; }

    internal ListeningTaste Taste =>
        LoadedTaste ??= IsTestMode
            ? new()
            : ListeningTaste.Load(Spotify.ClientId, ListeningTaste.DefaultFile);

    internal void SaveTaste()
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

    internal void Forget()
    {
        SessionMixer = null;
        LoadedTaste = null;
        if (IsTestMode)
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
        if (order.Count > 1 && order[0].Id == player.Upcoming.FirstOrDefault()?.Id)
            (order[0], order[1]) = (order[1], order[0]);
    }

    /// <summary>The track that will sound first if the user starts the DJ now.</summary>
    internal Song GetNextOpener()
    {
        var order = DailyMix.Where(track => track.Id != player.CurrentTrack?.Id).Take(2).ToList();
        AvoidNextTrack(order);
        return order.FirstOrDefault();
    }

    /// <summary>The songs are known, and the music is about to change.</summary>
    internal event Action MixChosen;

    internal event Action<List<Song>> MixStarted;

    /// <summary>Follows what the user plays, to learn from it and to go on with the mix.</summary>
    internal void Follow()
    {
        player.TrackSkipped += (track, positionMs) =>
            Learn(() => Taste.RecordSkip(track, positionMs, DateTimeOffset.UtcNow));
        player.TrackEnded += (track, positionMs) =>
            Learn(() => Taste.RecordEnd(track, positionMs, DateTimeOffset.UtcNow));
        player.RecommendationsRead += (track, recommended) =>
            Learn(() => Taste.RecordRelated(track, recommended));
        player.ReplanAfterSkip = TryReplanAsync;
        player.TrackConfirmed += () =>
        {
            if (!IsTestMode && IsEnding())
                RunAndReport(ExtendAsync);
        };
    }

    private void Learn(Action record)
    {
        record();
        SaveTaste();
    }

    /// <summary>The user closed the panel before the mix was ready.</summary>
    internal void Cancel()
    {
        _ticket++;
        IsBuilding = false;
    }

    internal Task StartAsync(bool likedOnly) => StartAsync(likedOnly, null);

    /// <summary>A mix that opens with this song and stays close to it.</summary>
    internal Task StartFromAsync(Song seed) => StartAsync(false, () => Task.FromResult(seed));

    internal Task StartFromAsync(MediaItem artist) =>
        StartAsync(false, () => FindArtistTrackAsync(artist));

    /// <summary>Not always the same song, so that each mix of an artist starts differently.</summary>
    private async Task<Song> FindArtistTrackAsync(MediaItem artist)
    {
        const int bestKnown = 5;
        var result = await Spotify.SendAsync(ArtistScreen.BuildArtistTracksPath(artist.Name));
        var tracks = SpotifyClient
            .ParseTracks(result?["tracks"])
            .Where(track => track.ArtistId == artist.Id && track.Id != player.CurrentTrack?.Id)
            .Take(bestKnown)
            .ToList();
        return tracks.Count == 0 ? null : tracks[Random.Shared.Next(tracks.Count)];
    }

    /// <param name="findSeed">Gives the song that opens the mix. Without it, the DJ chooses.</param>
    private async Task StartAsync(bool likedOnly, Func<Task<Song>> findSeed)
    {
        if (IsBuilding)
            return;
        if (!Spotify.Connected)
        {
            Host.AskToSignIn();
            return;
        }
        int ticket = ++_ticket;
        int sessionEpoch = Spotify.SessionEpoch;
        bool IsCurrent() => !IsClosed && sessionEpoch == Spotify.SessionEpoch && ticket == _ticket;
        PoolSize = 0;
        IsBuilding = true;
        Invalidate();
        try
        {
            var level = likedOnly ? DjLevel.Familiar : Taste.Level;
            Song seed = null;
            if (findSeed != null)
            {
                ShowToast(Translate("Finding songs for you…"), 8);
                seed = await findSeed();
                if (!IsCurrent())
                    return;
                if (seed == null)
                {
                    ShowToast(Translate("Spotify has no songs to start this mix."));
                    return;
                }
            }
            // Home already prepared this mix and shows its first track.
            var order = likedOnly || seed != null ? [] : TakeDailyMix();
            var mixer = DailyMixer;
            if (seed != null)
            {
                mixer = await BuildMixerAsync(false, IsCurrent);
                if (mixer == null)
                    return;
                order = [seed];
            }
            else if (order.Count == 0)
            {
                mixer = await BuildMixerAsync(likedOnly, IsCurrent);
                if (mixer == null)
                    return;
                order = mixer.Build(
                    level,
                    Taste,
                    DjMixer.SessionLength,
                    DateTimeOffset.UtcNow,
                    excluded: new[] { player.CurrentTrack }.OfType<Song>()
                );
            }
            AvoidNextTrack(order);
            if (order.Count == 0)
            {
                ShowToast(Translate("Like more songs or try another mix."));
                return;
            }
            MixChosen?.Invoke();
            if (player.SpotifyShuffle)
                await player.SendCommandAsync("/shuffle?state=false");
            player.SpotifyShuffle = false;
            player.ClearShuffle();
            var opener = order[0];
            // A mix from the song that sounds goes on from the same second.
            bool goesOn = opener.Id == player.CurrentTrack?.Id && player.IsPlaying;
            await player.SendCommandAsync(
                "/play",
                selected: goesOn ? null : opener,
                transmit: async () =>
                {
                    int openerPositionMs = 0;
                    // What Spotify relates to the seed also tells which songs of the user fit with it.
                    if (level != DjLevel.Familiar || seed != null)
                        (order, openerPositionMs) = await AddDiscoveriesAsync(
                            mixer,
                            level,
                            order,
                            seed,
                            goesOn
                        );
                    if (goesOn)
                        openerPositionMs = player.ProgressMs;
                    await player.TransmitCommandAsync(
                        "/play",
                        "PUT",
                        player.GetContinueCommand(opener, order.Skip(1).ToList(), openerPositionMs)
                    );
                }
            );
            if (sessionEpoch != Spotify.SessionEpoch || IsClosed)
                return;
            SessionMixer = mixer;
            SessionLevel = level;
            ShowQueue(order, opener);
            MixStarted?.Invoke(order);
            PlanDailyMix();
        }
        finally
        {
            if (ticket == _ticket)
                IsBuilding = false;
        }
    }

    /// <summary>
    /// Starts the first track, mixes in what Spotify recommends after it and rebuilds the rest.
    /// Returns the position too, because the first track is already playing.
    /// </summary>
    private async Task<(List<Song> Order, int PositionMs)> AddDiscoveriesAsync(
        DjMixer mixer,
        DjLevel level,
        List<Song> order,
        Song seed,
        bool goesOn
    )
    {
        var opener = order[0];
        int? positionMs = null;
        var sincePosition = new Stopwatch();
        // Soloist only recommends after it starts the song again.
        if (!goesOn && Output.PrefersLocalOutput && Output.IsReceiverRunning)
        {
            ShowToast(Translate("Finding songs for you…"), 8);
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
            await AddArtistTracksAsync(mixer, seed);
        Host.HideToast();
        order =
        [
            opener,
            .. mixer.Build(
                level,
                Taste,
                DjMixer.SessionLength - 1,
                DateTimeOffset.UtcNow,
                [opener],
                new[] { player.PreviousTrack }.OfType<Song>()
            ),
        ];
        return (
            order,
            positionMs is int startMs
                ? startMs + (int)sincePosition.ElapsedMilliseconds + Player.PlayCommandLatencyMs
                : 0
        );
    }

    /// <summary>Less adventurous than recommendations, but works on any output.</summary>
    private async Task AddArtistTracksAsync(DjMixer mixer, Song seed)
    {
        const int artistCount = 3;
        var artists =
            seed == null
                ? mixer.PickArtists(artistCount).Select(track => track.PrimaryArtist).ToList()
                : Taste
                    .GetRelatedArtists(seed)
                    .Prepend(seed.PrimaryArtist)
                    .Distinct()
                    .Take(artistCount)
                    .ToList();
        var results = await Task.WhenAll(
            artists.Select(artist =>
                Spotify.TrySendAsync(ArtistScreen.BuildArtistTracksPath(artist))
            )
        );
        for (int i = 0; i < artists.Count; i++)
            mixer.AddRecommended(
                SpotifyClient
                    .ParseTracks(results[i]?["tracks"])
                    .Where(track => track.PrimaryArtist == artists[i])
                    .ToList()
            );
    }

    private void ShowQueue(List<Song> items, Song current)
    {
        player.Source = new(PlaybackSource.DjName, null, items);
        if (player.CurrentTrack?.Id != current.Id)
            return;
        player.Upcoming.Clear();
        player.Upcoming.AddRange(items.Skip(items.IndexOf(current) + 1));
        player.QueueOwnerId = current.Id;
        Invalidate();
    }

    /// <summary>
    /// After an early skip, chooses again what follows. It uses the track change the user already
    /// asked for, so the music is not interrupted twice.
    /// </summary>
    internal async Task<bool> TryReplanAsync(Song skipped)
    {
        PlaybackSource source = player.Source;
        if (
            source?.IsDj != true
            || SessionMixer == null
            || player.SpotifyShuffle
            || player.Upcoming.Count == 0
            || player.QueueOwnerId != skipped.Id
        )
            return false;
        int index = source.Items.FindIndex(track => track.Id == skipped.Id);
        if (index < 0)
            return false;
        // Keep the visible next track unless it is by the artist that was just skipped.
        var next = player.Upcoming[0];
        List<Song> opening = next.PrimaryArtist == skipped.PrimaryArtist ? [] : [next];
        var rest = SessionMixer.Build(
            SessionLevel,
            Taste,
            DjMixer.SessionLength - opening.Count,
            DateTimeOffset.UtcNow,
            opening,
            [skipped]
        );
        List<Song> planned = [.. opening, .. rest];
        if (planned.Count == 0)
            return false;
        var past = source.Items.Take(index + 1).TakeLast(PlaybackSource.DjPastTracks).ToList();
        List<Song> items = [.. past, .. planned];
        await player.PlaySourceAsync(new(PlaybackSource.DjName, null, items), past.Count);
        ShowQueue(items, planned[0]);
        return true;
    }

    internal bool IsEnding()
    {
        if (
            player.Source?.IsDj != true
            || !player.IsPlaying
            || _isExtending
            || Spotify.IsPlayerLimited
            || player.SpotifyShuffle
            || player.ShuffledTrackId != ""
        )
            return false;
        int index = player.Source.Items.FindIndex(track => track.Id == player.CurrentTrack?.Id);
        return index >= 0 && player.Source.Items.Count - index - 1 <= TracksBeforeExtending;
    }

    /// <summary>Adds more tracks when few remain, right after a track starts.</summary>
    internal async Task ExtendAsync()
    {
        _isExtending = true;
        PlaybackSource source = player.Source;
        var current = player.CurrentTrack;
        int sessionEpoch = Spotify.SessionEpoch;
        bool IsCurrent() =>
            !IsClosed
            && sessionEpoch == Spotify.SessionEpoch
            && player.Source == source
            && player.CurrentTrack?.Id == current.Id
            && player.IsPlaying;
        try
        {
            if (SessionMixer == null)
            {
                // The session was restored after closing Aura.
                SessionLevel = Taste.Level;
                SessionMixer = await BuildMixerAsync(false, IsCurrent);
            }
            if (SessionMixer == null || !IsCurrent())
                return;
            int index = source.Items.FindIndex(track => track.Id == current.Id);
            var kept = source.Items.Skip(Math.Max(0, index - PlaybackSource.DjPastTracks)).ToList();
            var added = SessionMixer.Build(
                SessionLevel,
                Taste,
                DjMixer.SessionLength,
                DateTimeOffset.UtcNow,
                kept
            );
            if (added.Count == 0)
                return;
            List<Song> items = [.. kept, .. added];
            await player.SendCommandAsync(
                "/play",
                "PUT",
                new
                {
                    uris = items.Select(track => track.Id).ToArray(),
                    offset = new { position = kept.FindIndex(track => track.Id == current.Id) },
                    position_ms = player.ProgressMs,
                }
            );
            if (IsCurrent())
                ShowQueue(items, kept.First(track => track.Id == current.Id));
        }
        finally
        {
            _isExtending = false;
        }
    }

    internal static (DjLevel Level, string Name)[] Levels =>
        [
            (DjLevel.Familiar, Translate("My music")),
            (DjLevel.Balanced, Translate("Balanced")),
            (DjLevel.Discover, Translate("Discover")),
        ];

    internal List<Song> DailyMix { get; set; } = [];

    internal DjMixer DailyMixer { get; set; }

    internal async Task PrepareDailyMixAsync(Func<bool> isCurrent)
    {
        // The DJ may already be building its own mix.
        if (IsBuilding)
            return;
        var mixer = await BuildMixerAsync(false, isCurrent);
        if (mixer == null || !isCurrent())
            return;
        DailyMixer = mixer;
        PlanDailyMix();
    }

    /// <summary>Uses the prepared mix once. The next press gets a different one.</summary>
    private List<Song> TakeDailyMix()
    {
        var mix = DailyMix.Where(track => track.Id != player.CurrentTrack?.Id).ToList();
        DailyMix = [];
        return mix;
    }

    internal void PlanDailyMix()
    {
        if (DailyMixer == null)
            return;
        DailyMix = DailyMixer.Build(
            Taste.Level,
            Taste,
            DjMixer.SessionLength,
            DateTimeOffset.UtcNow,
            excluded: new[] { player.CurrentTrack }.OfType<Song>()
        );
        Invalidate();
    }
}
