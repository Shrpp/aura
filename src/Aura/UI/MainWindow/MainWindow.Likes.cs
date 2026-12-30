namespace Aura;

internal sealed partial class MainWindow
{
    private readonly Dictionary<string, bool> _likes = new();
    private readonly HashSet<string> _savingLikes = [];
    private CancellationTokenSource _likeLogin;
    private readonly Dictionary<string, string> _savedEditions = new();
    private readonly Dictionary<string, long> _likesCheckedAt = new();
    private readonly Dictionary<string, int> _likeChanges = new();
    private readonly HashSet<string> _editionChecks = [];

    // Searching for other editions takes two requests, so each track is searched only once.
    private readonly HashSet<string> _checkedEditions = [];
    private int _likeRevision;

    // A change made on the phone shows up here after this time at most.
    private const int LikeFreshMs = 10 * 60000;
    private const int LikeRetryMs = 60000;
    private const int LikesReadAhead = 20;

    private const int HeartPopMs = 420;

    private string _poppedHeartId;
    private long _heartPoppedAt;

    private void ResetLikes()
    {
        _likes.Clear();
        _savedEditions.Clear();
        _likesCheckedAt.Clear();
        _likeChanges.Clear();
        _editionChecks.Clear();
        _checkedEditions.Clear();
        _likeRevision++;
    }

    private void RememberLike(Song track, bool value)
    {
        _likes[track.Id] = value;
        _likesCheckedAt[track.Id] = NowMs;
        if (value && track.Isrc != "")
        {
            _savedEditions[track.Isrc] = track.Id;
            _likedEditions?.TryAdd(track.Isrc, track.Id);
        }
        if (!value && _savedEditions.GetValueOrDefault(track.Isrc) == track.Id)
            _savedEditions.Remove(track.Isrc);
    }

    private string FindSavedEdition(Song track)
    {
        if (
            _likes.GetValueOrDefault(track.Id)
            || _page == Page.Liked && _tracks.Any(a => a.Id == track.Id)
        )
            return track.Id;
        if (track.Original != "" && _likes.GetValueOrDefault(track.Original))
            return track.Original;
        return _savedEditions.GetValueOrDefault(track.Isrc);
    }

    private bool IsLikeFresh(Song track) =>
        _likesCheckedAt.TryGetValue(track.Id, out long checkedAt)
        && NowMs - checkedAt < LikeFreshMs;

    /// <summary>
    /// Checks the current track together with the next ones, so that most track changes need no
    /// request of their own.
    /// </summary>
    private async Task RefreshCurrentLikeAsync(Song current)
    {
        if (!IsLikeFresh(current))
        {
            var next = _upcoming.Take(LikesReadAhead).Where(track => !IsLikeFresh(track));
            await LoadLikesAsync([current, .. next]);
            return;
        }
        if (FindSavedEdition(current) != null)
            return;
        try
        {
            await CheckOtherEditionsAsync(current, _spotify.SessionEpoch, _likeRevision);
            Invalidate();
        }
        catch (Exception ex)
            when (ex
                    is InvalidOperationException
                        or HttpRequestException
                        or OperationCanceledException
            )
        {
            // The heart stays empty and the next change of track tries again.
        }
    }

    private async Task LoadLikesAsync(IEnumerable<Song> batch)
    {
        int sessionEpoch = _spotify.SessionEpoch;
        var items = batch.DistinctBy(track => track.Id).ToArray();
        foreach (var group in items.Chunk(40))
        {
            int revision = _likeRevision;
            try
            {
                var ids = group.Select(track => track.Id).ToArray();
                var flags = await _spotify.AreSavedAsync(ids);
                if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                    return;
                for (int i = 0; i < ids.Length; i++)
                    if (
                        !_savingLikes.Contains(ids[i])
                        && _likeChanges.GetValueOrDefault(ids[i]) <= revision
                    )
                        RememberLike(group[i], flags[i]);
                if (
                    _currentTrack != null
                    && group.Any(track => track.Id == _currentTrack.Id)
                    && FindSavedEdition(_currentTrack) == null
                )
                    await CheckOtherEditionsAsync(_currentTrack, sessionEpoch, revision);
                if (_likes.Count > 1700)
                {
                    var keep = _tracks
                        .TakeLast(100)
                        .Concat(_upcoming)
                        .Select(track => track.Id)
                        .ToHashSet();
                    foreach (
                        var id in _likes
                            .Keys.Where(id => id != _currentTrack?.Id && !keep.Contains(id))
                            .Take(500)
                            .ToArray()
                    )
                    {
                        _likes.Remove(id);
                        _likesCheckedAt.Remove(id);
                    }
                }
                if (!IsDisposed)
                    Invalidate();
            }
            catch (Exception)
            {
                if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                    return;
                if (_currentTrack != null && group.Any(track => track.Id == _currentTrack.Id))
                    _likesCheckedAt[_currentTrack.Id] = NowMs - LikeFreshMs + LikeRetryMs;
                return;
            }
        }
    }

    private async Task CheckOtherEditionsAsync(Song track, int sessionEpoch, int revision)
    {
        if (
            track.Isrc == "" && track.Original == ""
            || _checkedEditions.Contains(track.Id)
            || !_editionChecks.Add(track.Id)
        )
            return;
        try
        {
            var ids = new List<string>();
            var known = LikedEditions;
            if (track.Original.StartsWith("spotify:track:") && known == null)
                ids.Add(track.Original);
            if (known != null)
            {
                if (known.TryGetValue(track.Isrc, out string liked) && liked != track.Id)
                    ids.Add(liked);
            }
            else if (track.Isrc != "")
            {
                var matches = await _spotify.SendAsync(
                    "search?type=track&limit=10&q=isrc%3A" + Uri.EscapeDataString(track.Isrc)
                );
                ids.AddRange(
                    SpotifyClient
                        .ParseTracks(matches?["tracks"])
                        .Where(m => m.Isrc == track.Isrc && m.Id != track.Id)
                        .Select(m => m.Id)
                );
            }
            var options = ids.Distinct().ToArray();
            if (options.Length == 0 && sessionEpoch == _spotify.SessionEpoch)
                _checkedEditions.Add(track.Id);
            if (options.Length == 0 || sessionEpoch != _spotify.SessionEpoch || IsDisposed)
                return;
            var flags = await _spotify.AreSavedAsync(options);
            if (
                sessionEpoch != _spotify.SessionEpoch
                || IsDisposed
                || _likeChanges.GetValueOrDefault(track.Id) > revision
                || _likes.GetValueOrDefault(track.Id)
            )
                return;
            _checkedEditions.Add(track.Id);
            for (int i = 0; i < options.Length; i++)
            {
                if (_likeChanges.GetValueOrDefault(options[i]) > revision || !flags[i])
                    continue;
                _likes[options[i]] = true;
                if (track.Isrc != "")
                    _savedEditions[track.Isrc] = options[i];
                break;
            }
        }
        finally
        {
            _editionChecks.Remove(track.Id);
        }
    }

    /// <summary>Signs in again so that Spotify can grant permissions added in newer versions.</summary>
    private async Task RequestPermissionAsync(string prompt)
    {
        _likeLogin = new(TimeSpan.FromMinutes(4));
        try
        {
            ShowToast(prompt, 240);
            await _spotify.LoginAsync(_spotify.ClientId, _likeLogin.Token);
            if (IsDisposed)
                return;
            ResetLikes();
            RunAndReport(ReloadPlaylistsAsync);
            _nextPollAt = 0;
            if (_page == Page.Liked)
                Navigate(Page.Liked);
            else if (_tracks.Count > 0)
                RunAndReport(() => LoadLikesAsync(_tracks.ToArray()));
            if (_currentTrack != null)
                RunAndReport(() => LoadLikesAsync([_currentTrack]));
        }
        finally
        {
            _likeLogin.Dispose();
            _likeLogin = null;
        }
    }

    private async Task ToggleLikeAsync(Song track)
    {
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        if (_likeLogin != null)
        {
            _likeLogin.Cancel();
            return;
        }
        if (!_spotify.CanLike)
        {
            await RequestPermissionAsync(
                Translate("Allow Liked Songs in Spotify. Press the heart again to cancel.")
            );
            if (!IsDisposed)
                ShowToast(
                    _spotify.CanLike
                        ? Translate("Permission granted. Press the heart to confirm the change.")
                        : Translate("Spotify didn't grant permission to change Liked Songs."),
                    7
                );
            return;
        }
        if (!_savingLikes.Add(track.Id))
            return;
        int sessionEpoch = _spotify.SessionEpoch;
        try
        {
            Invalidate();
            var savedUri = FindSavedEdition(track);
            string target = savedUri ?? track.Id;
            bool actual = (await _spotify.AreSavedAsync([target]))[0];
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                return;
            // Only remove it if the heart was shown as filled when it was clicked.
            bool save = savedUri == null;
            if (save != actual)
                await _spotify.SetSavedAsync(target, save);
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                return;
            _likeChanges[track.Id] = _likeChanges[target] = ++_likeRevision;
            _likes[target] = save;
            if (!save)
                _savedEditions.Remove(track.Isrc);
            RememberLike(track, save);
            if (save)
            {
                _poppedHeartId = track.Id;
                _heartPoppedAt = NowMs;
                _motion.Animate(HeartPopMs);
            }
            Taste.RecordLike(track, save, DateTimeOffset.UtcNow);
            SaveTaste();
            if (_page == Page.Liked)
            {
                if (_isLoadingTracks)
                    Navigate(Page.Liked);
                else if (!save)
                {
                    int removed = _tracks.RemoveAll(t => t.Id == target);
                    _trackOffset = Math.Max(0, _trackOffset - removed);
                    if (_tracks.Count == 0 && _hasMoreTracks)
                        RunAndReport(LoadTrackPageAsync);
                }
                else if (!_tracks.Any(t => t.Id == track.Id))
                {
                    _tracks.Insert(0, track);
                    _trackOffset++;
                }
            }
            _likedTotal = Math.Max(0, _likedTotal + (save ? 1 : -1));
            ShowToast(
                new Toast(
                    save
                        ? Translate("Added to Liked Songs")
                        : Translate("Removed from Liked Songs"),
                    track.Title,
                    track.Cover,
                    Translate("Undo"),
                    () => RunAndReport(() => ToggleLikeAsync(track))
                ),
                5
            );
        }
        finally
        {
            _savingLikes.Remove(track.Id);
        }
    }

    /// <summary>A heart that was just filled jumps once and lets a ring go.</summary>
    /// <returns>How much larger it is now.</returns>
    private float DrawHeartPop(Song track, float x, float y)
    {
        if (track.Id != _poppedHeartId || !_motion.IsEnabled)
            return 0;
        float progress = (NowMs - _heartPoppedAt) / (float)HeartPopMs;
        if (progress is < 0 or >= 1)
            return 0;
        float radius = 8 + 13 * EaseOut(progress);
        int opacity = (int)(200 * (1 - progress));
        using var ring = new Pen(Color.FromArgb(opacity, ToColor(AccentColor)), 2);
        _canvas.Graphics.DrawEllipse(ring, x - radius, y - radius, 2 * radius, 2 * radius);
        return 7 * MathF.Sin(progress * MathF.PI) * (1 - progress);
    }

    private void DrawHeart(Song track, float x, float y)
    {
        bool isSaved = FindSavedEdition(track) != null;
        bool isHovered = _widgets.AddHitArea(x - 17, y - 17, 34, 34, () =>
            RunAndReport(() => ToggleLikeAsync(track))
        );
        if (isHovered)
            _widgets.SetTooltip(
                _likeLogin != null ? Translate("Cancel permission")
                    : !_spotify.CanLike ? Translate("Allow Liked Songs in Spotify")
                    : !isSaved ? Translate("Add to Liked Songs")
                    : FindSavedEdition(track) != track.Id ? Translate("Remove the saved edition")
                    : Translate("Remove from Liked Songs"),
                x,
                y
            );
        if (_savingLikes.Contains(track.Id))
        {
            _canvas.DrawLabel("…", x - 16, y - 20, 32, 34, 18, AccentColor, 1, 1);
            return;
        }
        float size =
            17
            + 1.5f * _widgets.GetHoverAmount(isHovered)
            - 3 * _widgets.GetPressAmount()
            + DrawHeartPop(track, x, y);
        _canvas.DrawIcon(
            isSaved ? Icons.HeartFilled : Icons.Heart,
            x,
            y,
            size,
            isSaved ? AccentColor
                : isHovered ? InkColor
                : Shade(0xc4c4c4)
        );
    }
}
