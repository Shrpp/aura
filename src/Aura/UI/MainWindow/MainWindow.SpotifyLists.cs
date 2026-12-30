namespace Aura;

internal sealed partial class MainWindow
{
    private const float FeaturedLabelHeight = 50;
    private const float FeaturedGap = 18;

    // Covers of the editorial playlists change with each edition, so they are read every time.
    private readonly Dictionary<string, string> _featuredCovers = [];

    private float FeaturedCoverSize =>
        (_contentWidth - FeaturedGap * (SpotifyLists.Featured.Length - 1))
        / SpotifyLists.Featured.Length;

    private float FeaturedHeight =>
        SectionTitleHeight + FeaturedCoverSize + FeaturedLabelHeight + SectionGap;

    private static float GetCountriesHeight(int columns) =>
        SectionTitleHeight
        + (SpotifyLists.Countries.Length + columns - 1) / columns * ShortcutHeight
        + SectionGap;

    private async Task LoadFeaturedCoversAsync()
    {
        foreach (var item in SpotifyLists.Featured.Where(item => item.Cover == ""))
            try
            {
                _featuredCovers[item.Id] = await SpotifyClient.GetPlaylistCoverAsync(item.Id);
                Invalidate();
            }
            catch (Exception ex)
                when (ex is HttpRequestException or OperationCanceledException or JsonException)
            {
                // The playlist still works without its cover.
            }
    }

    /// <summary>Texts follow the language, and the cover is the latest one known.</summary>
    private MediaItem Localize(MediaItem item) =>
        item with
        {
            Name = Translate(item.Name),
            Info = Translate(item.Info),
            Cover = _featuredCovers.GetValueOrDefault(item.Id, item.Cover),
        };

    private void DrawFeatured(float y)
    {
        DrawSectionTitle(Translate("Trending"), y);
        y += SectionTitleHeight;
        float size = FeaturedCoverSize;
        for (int i = 0; i < SpotifyLists.Featured.Length; i++)
        {
            var item = Localize(SpotifyLists.Featured[i]);
            float x = _contentLeft + i * (size + FeaturedGap);
            bool isHovered = _widgets.AddHitArea(x, y, size, size + FeaturedLabelHeight - 4, () =>
                Navigate(Page.Playlist, item)
            );
            OfferMenu(item, Page.Playlist);
            DrawCover(item.Cover, x, y, size);
            DrawCoverHighlight(x, y, size, isHovered);
            if (isHovered)
            {
                const float button = 44;
                float buttonX = x + size - button - 8;
                float buttonY = y + size - button - 8;
                _widgets.AddHitArea(buttonX, buttonY, button, button, () =>
                    RunAndReport(() => PlayWholeListAsync(item, Page.Playlist))
                );
                _canvas.DrawRoundPlayButton(buttonX, buttonY, button);
            }
            _canvas.DrawLabel(item.Name, x, y + size + 7, size, 21, 15, InkColor, 1);
            _canvas.DrawLabel(item.Info, x, y + size + 28, size, 19, 13, MutedColor);
        }
    }

    private void DrawCountries(float y, int columns)
    {
        DrawSectionTitle(Translate("Top 50 by country"), y);
        DrawShortcuts(
            SpotifyLists.Countries.Select(Localize).ToList(),
            columns,
            y + SectionTitleHeight
        );
    }

    private bool IsSpotifyList =>
        _page == Page.Playlist && SpotifyLists.IsOwnedBySpotify(_currentItem.Id);

    /// <summary>
    /// Plays the whole playlist without knowing its tracks. Spotify reveals them in the queue
    /// once it sounds, and then Aura can list them.
    /// </summary>
    private async Task PlayWholeListAsync(MediaItem item, Page page)
    {
        string uri = $"spotify:{GetLinkKind(page)}:{item.Id}";
        int sessionEpoch = _spotify.SessionEpoch;
        bool usesLocalConnection = false;
        ClearShuffle();
        await SendPlayerCommandAsync("/play", startsList: true, transmit: async () =>
        {
            usesLocalConnection =
                _prefersLocalOutput && IsReceiverRunning && await _receiver.TryPlayAsync(uri);
            if (!usesLocalConnection)
                await TransmitCommandAsync("/play", "PUT", new { context_uri = uri });
        });
        if (IsDisposed || sessionEpoch != _spotify.SessionEpoch || !_spotify.Connected)
            return;
        var source = new PlaybackSource(item.Name, uri, []);
        _playbackSource = source;
        if (_isTestMode || page != Page.Playlist)
            return;
        if (SpotifyLists.IsOwnedBySpotify(item.Id))
            RunAndReport(() => RevealTracksAsync(source, item, usesLocalConnection));
        else
            RunAndReport(() => LoadSourceTracksAsync(source, item.Id));
    }

    private async Task RevealTracksAsync(
        PlaybackSource source,
        MediaItem item,
        bool usesLocalConnection
    )
    {
        // The first answers can hold only a few tracks, so every one is read and the longest stays.
        int[] delaysMs = [900, 1500, 3000, 5000];
        for (int attempt = 0; attempt < delaysMs.Length; attempt++)
        {
            await Task.Delay(delaysMs[attempt]);
            if (IsDisposed || _playbackSource != source)
                return;
            if (_currentTrack == null)
                continue;
            List<Song> next = usesLocalConnection ? await ReadContextTracksAsync() : [];
            if (IsDisposed || _playbackSource != source || _currentTrack == null)
                return;
            if (next.Count == 0)
            {
                // Without Soloist only the Web API knows. One more read is enough and saves quota.
                if (attempt == 1)
                    await ReadQueueAsync(false);
                if (IsDisposed || _playbackSource != source || _currentTrack == null)
                    return;
                if (_queueOwnerId == _currentTrack.Id)
                    next = _upcoming.ToList();
            }
            if (next.Count > 0)
                AddRevealedTracks(source, item, next, attempt == delaysMs.Length - 1);
        }
    }

    /// <summary>
    /// Keeps the longest answer, because an early one can be incomplete. A list already known
    /// stays on screen until the new one is whole.
    /// </summary>
    private void AddRevealedTracks(
        PlaybackSource source,
        MediaItem item,
        List<Song> next,
        bool isLastAnswer = false
    )
    {
        // The user may have skipped tracks since the previous answer.
        int index = Math.Max(0, source.Items.FindIndex(track => track.Id == _currentTrack.Id));
        List<Song> tracks = [.. source.Items.Take(index), _currentTrack, .. next];
        if (tracks.Count < source.Items.Count)
            tracks = source.Items.ToList();
        bool isNew = !HaveSameTracks(tracks, source.Items);
        if (isNew)
        {
            source.Items.Clear();
            source.Items.AddRange(tracks);
            CompleteShownQueue();
        }
        List<Song> known = FindTrackList(Page.Playlist, item)?.Tracks ?? [];
        // A chart can lose some songs, but one that lost most of them is a partial answer.
        bool isWhole =
            tracks.Count >= known.Count || isLastAnswer && tracks.Count > known.Count / 2;
        if (isWhole && (isNew || !HaveSameTracks(tracks, known)))
            ShowRevealedTracks(item, tracks);
    }

    private static bool HaveSameTracks(List<Song> first, List<Song> second) =>
        first.Select(track => track.Id).SequenceEqual(second.Select(track => track.Id));

    private async Task<List<Song>> ReadContextTracksAsync()
    {
        try
        {
            return await _receiver.GetContextTracksAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            // The queue of the Web API is shorter but still useful.
            return [];
        }
    }

    private void ShowRevealedTracks(MediaItem item, List<Song> tracks)
    {
        SaveChart(item.Id, tracks);
        _trackLists[GetListKey(Page.Playlist, item)] = new(
            tracks,
            tracks.Count,
            tracks.Count,
            false,
            NowMs,
            DateTime.Now
        );
        if (_page == Page.Playlist && _currentItem.Id == item.Id)
        {
            RestoreTrackList();
            RunAndReport(() => _likedSongs.LoadAsync(tracks.Take(50).ToList()));
        }
        Invalidate();
    }
}
