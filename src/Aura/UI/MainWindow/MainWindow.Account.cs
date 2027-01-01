namespace Aura;

internal sealed partial class MainWindow
{
    internal CancellationTokenSource LoginRequest { get; set; }

    internal async Task SignInAsync()
    {
        if (LoginRequest != null)
        {
            LoginRequest.Cancel();
            return;
        }
        LoginRequest = new(TimeSpan.FromMinutes(4));
        Invalidate();
        bool isFirstTime = !Spotify.Connected;
        try
        {
            await Spotify.LoginAsync(InputBox.Text.Trim(), LoginRequest.Token);
            if (IsDisposed)
                return;
            LoginRequest.Dispose();
            LoginRequest = null;
            if (OpenOverlay != Overlay.None)
                CloseOverlay();
            HomeScreen.Reset();
            Navigate(Page.Home);
            SoloistScreen.ReadReceiverState();
            if (
                isFirstTime
                && GuideScreen.FindGuideStep()
                    is GuideScreen.GuideStep.Player
                        or GuideScreen.GuideStep.Key
            )
            {
                // The panel closed with the change of page, and the guide goes on in it.
                ChangeSetting(() => Settings.IsGuidePending = true);
                GuideScreen.OpenWelcome();
            }
            Notices.Show(
                Spotify.MissingPermissions.Length == 0
                    ? Translate("Spotify connected.")
                    : Translate("Spotify connected, but a permission is missing.")
            );
            if (!Output.IsReceiverRunning)
                SoloistScreen.RestoreReceiver();
            RunAndReport(LoadLibraryAsync);
            await Player.SyncAsync(true);
        }
        finally
        {
            LoginRequest?.Dispose();
            LoginRequest = null;
        }
    }

    private async Task LoadLibraryAsync()
    {
        await Library.Playlists.ReloadAsync();
        if (!IsTestMode)
            await PlaylistEditor.ReadOwnUserAsync();
        HomeScreen.Refresh();
    }

    private int _failuresSeen;

    /// <summary>The connection came back. What could not be read without it is asked now.</summary>
    internal void CatchUp()
    {
        Updates.CheckOnReturn(NowMs);
        Player.NextPollAt = 0;
        // A short cut that nobody noticed needs no more requests.
        if (!Spotify.Connected || Spotify.FailureCount == _failuresSeen)
            return;
        _failuresSeen = Spotify.FailureCount;
        CoverStore.CoverRetryAt.Clear();
        if (!IsTestMode)
            RunAndReport(PlaylistEditor.ReadOwnUserAsync);
        if (!Library.Playlists.IsFresh && Page != Page.Playlists)
            RunAndReport(LoadLibraryAsync);
        else if (Page != Page.Home)
            HomeScreen.Refresh();
        foreach (string kind in PageRequestKinds.Take(Page == Page.Artist ? 2 : 1))
            RetryPage(kind);
    }

    internal void SignOut()
    {
        SearchScreen.SearchText = "";
        SearchScreen.Clear();
        SearchScreen.ForgetRecent();
        Player.ForgetSession();
        _likeLogin?.Cancel();
        LikedSongs.Reset();
        Output.ActiveDeviceId = "";
        Dj.Forget();
        Player.Source = null;
        SoloistScreen.StopReceiver();
        NowPlayingScreen.ClearLyrics();
        Spotify.Forget();
        Player.ResetPlayback();
        StreamCountsScreen.Disable();
        Library.Reset();
        HomeScreen.Reset();
        PlaylistEditor.OwnUserId = "";
        _accountName = _accountPhoto = "";
        Output.Devices.Clear();
        Player.Upcoming.Clear();
        Output.Name = "";
        Player.CurrentTrack = null;
        Player.IsPlaying = false;
        foreach (var bitmap in CoverStore.Pictures.Values)
            bitmap?.Dispose();
        CoverStore.Pictures.Clear();
        CoverStore.CoverUsage.Clear();
        CoverStore.CoverRetryAt.Clear();
        Navigate(Page.Home);
        Notices.Show(Translate("Session removed from this PC."));
    }
}
