namespace Aura;

internal sealed partial class MainWindow
{
    private readonly LikedSongs _likedSongs;
    private CancellationTokenSource _likeLogin;
    private const int HeartPopMs = 420;

    private string _poppedHeartId;
    private long _heartPoppedAt;

    private LikedSongs CreateLikedSongs()
    {
        var likedSongs = new LikedSongs(
            _spotify,
            !_isTestMode,
            () => _currentTrack,
            () => _tracks.TakeLast(100).Concat(_upcoming)
        );
        likedSongs.Changed += Invalidate;
        return likedSongs;
    }

    private string FindSavedEdition(Song track) =>
        _page == Page.Liked && _tracks.Any(known => known.Id == track.Id)
            ? track.Id
            : _likedSongs.FindSavedEdition(track);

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
            _likedSongs.Reset();
            RunAndReport(_library.Playlists.ReloadAsync);
            _nextPollAt = 0;
            if (_page == Page.Liked)
                Navigate(Page.Liked);
            else if (_tracks.Count > 0)
                RunAndReport(() => _likedSongs.LoadAsync(_tracks.ToArray()));
            if (_currentTrack != null)
                RunAndReport(() => _likedSongs.LoadAsync([_currentTrack]));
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
        if (await _likedSongs.ToggleAsync(track) is not LikeChange change)
            return;
        if (change.IsSaved)
        {
            _poppedHeartId = track.Id;
            _heartPoppedAt = NowMs;
            _motion.Animate(HeartPopMs);
        }
        Taste.RecordLike(track, change.IsSaved, DateTimeOffset.UtcNow);
        SaveTaste();
        if (_page == Page.Liked)
            UpdateLikedPage(track, change);
        ShowToast(
            new Toast(
                change.IsSaved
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

    /// <summary>Liked Songs shows the change without reading the list again.</summary>
    private void UpdateLikedPage(Song track, LikeChange change)
    {
        if (_isLoadingTracks)
            Navigate(Page.Liked);
        else if (!change.IsSaved)
        {
            int removed = _tracks.RemoveAll(known => known.Id == change.TrackId);
            _trackOffset = Math.Max(0, _trackOffset - removed);
            if (_tracks.Count == 0 && _hasMoreTracks)
                RunAndReport(LoadTrackPageAsync);
        }
        else if (!_tracks.Any(known => known.Id == track.Id))
        {
            _tracks.Insert(0, track);
            _trackOffset++;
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
        if (_likedSongs.IsSaving(track))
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
