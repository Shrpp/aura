namespace Aura;

internal sealed partial class MainWindow
{
    internal LikedSongs LikedSongs { get; }
    private CancellationTokenSource _likeLogin;
    private const int HeartPopMs = 420;

    private string _poppedHeartId;
    private long _heartPoppedAt;

    private LikedSongs CreateLikedSongs()
    {
        var likedSongs = new LikedSongs(
            Spotify,
            !IsTestMode,
            () => Player.CurrentTrack,
            () => Tracks.TakeLast(100).Concat(Player.Upcoming)
        );
        likedSongs.Changed += Invalidate;
        return likedSongs;
    }

    internal string FindSavedEdition(Song track) =>
        Page == Page.Liked && Tracks.Any(known => known.Id == track.Id)
            ? track.Id
            : LikedSongs.FindSavedEdition(track);

    /// <summary>
    /// Signs in again so that Spotify can grant permissions added in newer versions.
    /// </summary>
    internal async Task RequestPermissionAsync(string prompt)
    {
        // Asking again stops the earlier wait.
        if (_likeLogin != null)
        {
            _likeLogin.Cancel();
            return;
        }
        _likeLogin = new(TimeSpan.FromMinutes(4));
        try
        {
            Notices.Show(prompt, 240);
            await Spotify.LoginAsync(Spotify.ClientId, _likeLogin.Token);
            if (IsDisposed)
                return;
            LikedSongs.Reset();
            RunAndReport(Library.Playlists.ReloadAsync);
            Player.NextPollAt = 0;
            if (Page == Page.Liked)
                Navigate(Page.Liked);
            else if (Tracks.Count > 0)
                RunAndReport(() => LikedSongs.LoadAsync(Tracks.ToArray()));
            if (Player.CurrentTrack != null)
                RunAndReport(() => LikedSongs.LoadAsync([Player.CurrentTrack]));
        }
        finally
        {
            _likeLogin.Dispose();
            _likeLogin = null;
        }
    }

    internal async Task ToggleLikeAsync(Song track)
    {
        if (!Spotify.Connected)
        {
            GuideScreen.OpenWelcome();
            return;
        }
        if (_likeLogin != null)
        {
            _likeLogin.Cancel();
            return;
        }
        if (!Spotify.CanLike)
        {
            await RequestPermissionAsync(
                Translate("Allow Liked Songs in Spotify. Press the heart again to cancel.")
            );
            if (!IsDisposed)
                Notices.Show(
                    Spotify.CanLike
                        ? Translate("Permission granted. Press the heart to confirm the change.")
                        : Translate("Spotify didn't grant permission to change Liked Songs."),
                    7
                );
            return;
        }
        if (await LikedSongs.ToggleAsync(track) is not LikeChange change)
            return;
        if (change.IsSaved)
        {
            _poppedHeartId = track.Id;
            _heartPoppedAt = NowMs;
            Motion.Animate(HeartPopMs);
        }
        Dj.Taste.RecordLike(track, change.IsSaved, DateTimeOffset.UtcNow);
        Dj.SaveTaste();
        var listed = track with { Added = DateTime.UtcNow.ToString("s") + "Z" };
        LikedReader.Apply(listed, change);
        RunAndReport(() => LikedSongs.UpdateSavedAsync(listed, change));
        // The list of this PC has the change, and the remembered one does not.
        TrackListScreen.TrackLists.Remove(TrackListScreen.GetListKey(Page.Liked, null));
        if (Page == Page.Liked)
            UpdateLikedPage(listed, change);
        Notices.Show(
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
        if (IsLoadingTracks)
            Navigate(Page.Liked);
        else if (!change.IsSaved)
        {
            int removed = Tracks.RemoveAll(known => known.Id == change.TrackId);
            TrackOffset = Math.Max(0, TrackOffset - removed);
            TrackListScreen.TrackTotal -= removed;
            if (Tracks.Count == 0 && HasMoreTracks)
                RunAndReport(LoadTrackPageAsync);
        }
        else if (!Tracks.Any(known => known.Id == track.Id))
        {
            Tracks.Insert(0, track);
            TrackOffset++;
            TrackListScreen.TrackTotal++;
        }
    }

    /// <summary>A heart that was just filled jumps once and lets a ring go.</summary>
    /// <returns>How much larger it is now.</returns>
    private float DrawHeartPop(Song track, float x, float y)
    {
        if (track.Id != _poppedHeartId || !Motion.IsEnabled)
            return 0;
        float progress = (NowMs - _heartPoppedAt) / (float)HeartPopMs;
        if (progress is < 0 or >= 1)
            return 0;
        float radius = 8 + 13 * EaseOut(progress);
        int opacity = (int)(200 * (1 - progress));
        using var ring = new Pen(Color.FromArgb(opacity, ToColor(Backdrop.AccentColor)), 2);
        Canvas.Graphics.DrawEllipse(ring, x - radius, y - radius, 2 * radius, 2 * radius);
        return 7 * MathF.Sin(progress * MathF.PI) * (1 - progress);
    }

    internal void DrawHeart(Song track, float x, float y)
    {
        bool isSaved = FindSavedEdition(track) != null;
        bool isHovered = Widgets.AddHitArea(x - 17, y - 17, 34, 34, () =>
            RunAndReport(() => ToggleLikeAsync(track))
        );
        if (isHovered)
            Widgets.SetTooltip(
                _likeLogin != null ? Translate("Cancel permission")
                    : !Spotify.CanLike ? Translate("Allow Liked Songs in Spotify")
                    : !isSaved ? Translate("Add to Liked Songs")
                    : FindSavedEdition(track) != track.Id ? Translate("Remove the saved edition")
                    : Translate("Remove from Liked Songs"),
                x,
                y
            );
        if (LikedSongs.IsSaving(track))
        {
            Canvas.DrawLabel("…", x - 16, y - 20, 32, 34, 18, Backdrop.AccentColor, 1, 1);
            return;
        }
        float size =
            17
            + 1.5f * Widgets.GetHoverAmount(isHovered)
            - 3 * Widgets.GetPressAmount()
            + DrawHeartPop(track, x, y);
        Canvas.DrawIcon(
            isSaved ? Icons.HeartFilled : Icons.Heart,
            x,
            y,
            size,
            isSaved ? Backdrop.AccentColor
                : isHovered ? InkColor
                : Shade(0xc4c4c4)
        );
    }
}
