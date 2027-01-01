namespace Aura;

/// <summary>What the window does for the services, and what it does when they change.</summary>
internal sealed partial class MainWindow : IAppHost
{
    AppSettings IAppHost.Settings => Settings;
    SpotifyClient IAppHost.Spotify => Spotify;
    SoloistReceiver IAppHost.Receiver => Receiver;
    Library IAppHost.Library => Library;
    LikedSongs IAppHost.LikedSongs => LikedSongs;
    AudioOutput IAppHost.Output => Output;
    bool IAppHost.IsTestMode => IsTestMode;
    bool IAppHost.IsClosed => IsDisposed;
    bool IAppHost.IsMinimized => WindowState == FormWindowState.Minimized;

    void IAppHost.RunAndReport(Func<Task> action) => RunAndReport(action);

    void IAppHost.ShowToast(string message, int seconds) => Notices.Show(message, seconds);

    void IAppHost.HideToast() => Notices.Hide();

    void IAppHost.ShowError(Exception error) => Notices.ShowError(error);

    void IAppHost.AskToSignIn() => GuideScreen.OpenWelcome();

    void IAppHost.AskForOutput() => SoloistScreen.Open();

    void IAppHost.AskForMusic() => Navigate(Page.Playlists);

    void IAppHost.PrepareCovers(IEnumerable<Song> tracks)
    {
        foreach (var track in tracks)
            CoverStore.Request(track.Cover);
    }

    private void FollowServices()
    {
        Output.ScanStarted += () => Motion.Animate(480);
        Player.TrackChanged += NowPlayingScreen.RefreshLyrics;
        Player.StateChanged += ShowPlaybackInTitle;
        Player.Sought += NowPlayingScreen.ResumeLyricsFollow;
        Player.TrackConfirmed += () =>
        {
            if (NowPlayingScreen.ShowsLyrics)
                NowPlayingScreen.UpdateLyricsPage();
        };
        Player.QueueReplaced += QueuePanel.ShowFromTop;
        Player.QueueRead += OnQueueRead;
        Player.Shuffled += QueuePanel.Open;
        LikedReader.Advanced += TrackListScreen.ShowLikedProgress;
        LikedReader.Completed += () =>
        {
            KnownMusic.Forget();
            RunAndReport(Dj.UseWholeLikedAsync);
        };
        Dj.Follow();
        SmartPause.Follow();
        Dj.MixChosen += () =>
        {
            if (OpenOverlay != Overlay.None)
                CloseOverlay();
        };
        Dj.MixStarted += DjPanel.ShowStarted;
    }

    private void OnQueueRead()
    {
        if (Page is Page.Queue or Page.Home || OpenOverlay == Overlay.Queue)
            Invalidate();
        if (!IsTestMode && Page == Page.Queue)
            RunAndReport(() => LikedSongs.LoadAsync(Player.Upcoming.ToList()));
    }

    /// <summary>
    /// The taskbar and Alt Tab show the title of the window. The song goes first because Windows
    /// cuts the end of a long one.
    /// </summary>
    private void ShowPlaybackInTitle()
    {
        var track = Player.IsPlaying ? Player.CurrentTrack : null;
        Text =
            track == null ? "Aura"
            : string.IsNullOrEmpty(track.Artist) ? track.Title
            : $"{track.Title} · {track.Artist}";
    }
}
