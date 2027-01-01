namespace Aura;

internal sealed partial class MainWindow : Form
{
    internal DjPanel DjPanel { get; }
    internal QueuePanel QueuePanel { get; }
    internal TrackFader Fader { get; }
    internal Dj Dj { get; }
    internal Player Player { get; }
    internal AudioOutput Output { get; }
    internal PlayerBar PlayerBar { get; }
    internal TopBar TopBar { get; }
    internal Backdrop Backdrop { get; }
    internal CoverStore CoverStore { get; }
    internal Updates Updates { get; }
    internal ConnectionPill ConnectionPill { get; }
    internal SongChange SongChange { get; }
    internal Notices Notices { get; }
    internal QuickPalette QuickPalette { get; }
    internal FilterPanel FilterPanel { get; }
    internal DeletePlaylistPanel DeletePlaylistPanel { get; }
    internal CreditsPanel CreditsPanel { get; }
    internal GuideScreen GuideScreen { get; }
    internal SoloistReceiver Receiver { get; }
    internal SoloistScreen SoloistScreen { get; }
    internal SettingsScreen SettingsScreen { get; }
    internal MiniPlayer MiniPlayer { get; }
    internal NowPlayingScreen NowPlayingScreen { get; }
    internal PlaylistEditor PlaylistEditor { get; }
    internal PlaylistDetails PlaylistDetails { get; }
    internal TrackListScreen TrackListScreen { get; }
    internal LikedCover LikedCover { get; }
    internal CollectionScreen CollectionScreen { get; }
    internal ReleasesScreen ReleasesScreen { get; }
    internal SpotifyListsScreen SpotifyListsScreen { get; }
    internal DuplicatesScreen DuplicatesScreen { get; }
    internal DevicesScreen DevicesScreen { get; }
    internal HomeScreen HomeScreen { get; }
    internal SearchScreen SearchScreen { get; }
    internal ArtistScreen ArtistScreen { get; }
    internal StreamCountsScreen StreamCountsScreen { get; }
    internal ReportScreen ReportScreen { get; }
    internal SpotifyClient Spotify { get; }
    internal List<Song> Tracks { get; } = [];
    internal KnownMusic KnownMusic { get; }
    internal LikedReader LikedReader { get; }
    internal ReleaseReader Releases { get; }
    internal Library Library { get; }
    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 1000 };
    internal TextBox InputBox { get; } =
        new()
        {
            BackColor = ToColor(FieldColor),
            ForeColor = ToColor(InkColor),
            BorderStyle = BorderStyle.None,
            MaxLength = 100,
        };
    internal bool IsTestMode { get; set; }
    private readonly float _systemScale;

    internal MainWindow(
        bool verify = false,
        bool showPc = false,
        SpotifyClient testApi = null,
        SoloistReceiver testReceiver = null,
        bool playsOnStart = false
    )
    {
        Spotify = testApi ?? new();
        Receiver = testReceiver ?? new();
        IsTestMode = verify;
        Motion = new(() => CanAnimate, () => ShouldShowLoader, DrawFrame);
        Widgets = new(Canvas, Motion, () => Backdrop.AccentColor, DescribeIcon);
        LikedSongs = CreateLikedSongs();
        Library = new(Spotify);
        Library.Changed += Invalidate;
        Releases = new(Spotify, IsTestMode);
        KnownMusic = new(LikedSongs, Library);
        LikedReader = new(this);
        Releases.Changed += Invalidate;
        DjPanel = new(this);
        QueuePanel = new(this);
        Player = new(this);
        Dj = new(this, Player);
        Fader = new(this, Player);
        SmartPause = new(this, Player);
        Output = new(this);
        PlayerBar = new(this);
        TopBar = new(this);
        Backdrop = new(this);
        CoverStore = new(this);
        Updates = new(this);
        ConnectionPill = new(this);
        SongChange = new(this);
        Notices = new(this);
        QuickPalette = new(this);
        FilterPanel = new(this);
        DeletePlaylistPanel = new(this);
        CreditsPanel = new(this);
        GuideScreen = new(this);
        SoloistScreen = new(this);
        SettingsScreen = new(this);
        MiniPlayer = new(this);
        NowPlayingScreen = new(this);
        PlaylistEditor = new(this);
        PlaylistDetails = new(this);
        TrackListScreen = new(this);
        LikedCover = new(this);
        CollectionScreen = new(this);
        ReleasesScreen = new(this);
        SpotifyListsScreen = new(this);
        DuplicatesScreen = new(this);
        DuplicatesScreen.Remover.Changed += Invalidate;
        DevicesScreen = new(this);
        HomeScreen = new(this);
        SearchScreen = new(this);
        ArtistScreen = new(this);
        StreamCountsScreen = new(this);
        ReportScreen = new(this);
        FollowServices();
        if (playsOnStart)
            Updates.PlayOnStartUntil = NowMs + Updates.MaxPlayOnStartMs;
        Text = "Aura";
        BackColor = ToColor(BackgroundColor);
        FormBorderStyle = FormBorderStyle.None;
        DoubleBuffered = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        var work = Screen.PrimaryScreen.WorkingArea;
        _systemScale = verify ? 1 : DeviceDpi / 96f;
        LoadSettings();
        Size = new(
            Math.Min(work.Width - 12, Canvas.ToPixels(1170)),
            Math.Min(work.Height - 12, Canvas.ToPixels(758))
        );
        MaximizedBounds = work;
        RestoreWindowPlace();
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        SoloistScreen.Initialize();
        InitializeMotion();
        StreamCountsScreen.Initialize();
        ReportScreen.Initialize();
        PlaylistDetails.Initialize();
        Controls.Add(InputBox);
        InputBox.Visible = false;
        SearchScreen.Initialize();
        InitializeTitles();
        NowPlayingScreen.InitializeLyrics();
        InputBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (OpenOverlay == Overlay.Welcome)
                    RunAndReport(GuideScreen.RequestSignInAsync);
                else if (OpenOverlay == Overlay.NewPlaylist)
                    RunAndReport(PlaylistEditor.CreatePlaylistAsync);
                else if (OpenOverlay == Overlay.PlaylistDetails)
                    RunAndReport(PlaylistDetails.SaveAsync);
                else if (OpenOverlay == Overlay.Palette)
                    QuickPalette.RunPaletteRow(QuickPalette.PaletteIndex);
                else if (FilterPanel.IsOpen)
                    FilterPanel.ToggleFirst();
                else if (Page == Page.Search)
                    RunAndReport(async () =>
                    {
                        await SearchScreen.SubmitAsync();
                        SearchScreen.Remember();
                    });
            }
        };
        InputBox.TextChanged += (s, e) =>
        {
            // Its button to save depends on the text.
            if (OpenOverlay == Overlay.PlaylistDetails)
                Invalidate();
            if (OpenOverlay is Overlay.Welcome or Overlay.NewPlaylist or Overlay.PlaylistDetails)
                return;
            if (OpenOverlay == Overlay.Palette)
                QuickPalette.FindInPalette();
            else if (FilterPanel.IsOpen)
            {
                QueuePanel.Scroll = 0;
                Invalidate();
            }
            else if (Page == Page.Search)
                SearchScreen.OnTextChanged();
            else if (TrackListScreen.IsFilteringList)
            {
                TrackListScreen.ListView = TrackListScreen.ListView with
                {
                    Text = InputBox.Text.Trim(),
                };
                ScrollTarget = 0;
                Invalidate();
            }
        };
        _clockTimer.Tick += (s, e) => OnClockTick();
        Fader.Timer.Tick += (s, e) => Fader.OnTick();
        if (!IsTestMode)
            Shown += (s, e) =>
            {
                ExecuteAndReport(() =>
                {
                    Spotify.Load();
                });
                if (Spotify.Connected)
                {
                    Library.ReadSaved();
                    PlaylistEditor.IsUserFromDisk = true;
                    HomeScreen.ReadSaved();
                }
                if (Spotify.Connected)
                    Player.RestoreSession();
                // Show the first picture now. Windows takes a while to prepare what follows.
                Update();
                InitializeMediaControls();
                RunningCopy.Listen(this, ShowFromTray, ExitCompletely);
                ApplyGlobalShortcuts();
                WatchSpeakers();
                PinnedIcon.Renew();
                // Versions before 0.38 kept the genres of the artists.
                ServiceSecret.Delete(ServiceSecret.GetFile("genres"));
                SettingsScreen.ApplyEqualizer();
                StreamCountsScreen.ApiKey = ServiceSecret.Read(
                    ServiceSecret.GetFile(StreamCountsScreen.Service)
                );
                _clockTimer.Start();
                if (Spotify.Connected)
                {
                    SoloistScreen.RestoreReceiver();
                    RunAndReport(LoadLibraryAsync);
                    RunAndReport(LikedReader.ResumeAsync);
                    RunAndReport(() => Player.SyncAsync(true));
                    if (showPc)
                        SoloistScreen.Open();
                }
                GuideScreen.OfferWelcome();
            };
        // The window that gets the attention is known once this event ends.
        Deactivate += (s, e) => BeginInvoke(CloseForgottenMenu);
        FormClosing += (s, e) =>
        {
            Player.SaveSession(true);
            SaveWindowPlace();
            if (!StaysOpenOnClose(e.CloseReason))
                return;
            e.Cancel = true;
            HideToTray();
        };
        FormClosed += (s, e) =>
        {
            SearchScreen.CancelPending();
            SearchScreen.Timer.Dispose();
            _titleTimer.Dispose();
            NowPlayingScreen.LyricsTimer.Dispose();
            StreamCountsScreen.Disable();
            StreamCountsScreen.Timer.Dispose();
            LikedSongs.Dispose();
            _likeLogin?.Cancel();
            LoginRequest?.Cancel();
            NowPlayingScreen.SongLyrics.Dispose();
            _clockTimer.Stop();
            Fader.Timer.Dispose();
            _mediaControls?.Dispose();
            _speakers?.Dispose();
            _taskbarButtons.Dispose();
            _tooltipTimer.Dispose();
            OpenMenu?.Dispose();
            DisposeTray();
            Receiver.Dispose();
            DisposeGraphics();
        };
        VisibleChanged += (s, e) => UpdateSpeed();
        Resize += (s, e) =>
        {
            UpdateSpeed();
            if (WindowState == FormWindowState.Minimized)
            {
                ReleaseDrawings();
                return;
            }
            LayoutInputs();
            Invalidate();
        };
    }

    internal void LayoutInputs()
    {
        SoloistScreen.Layout();
        StreamCountsScreen.Layout();
        ReportScreen.Layout();
        PlaylistDetails.Layout();
        bool isWelcome = GuideScreen.IsGuideAt(GuideScreen.GuideStep.Account);
        bool isNaming = OpenOverlay == Overlay.NewPlaylist;
        bool isEditing = OpenOverlay == Overlay.PlaylistDetails;
        bool isInPalette = OpenOverlay == Overlay.Palette;
        bool isTyping =
            OpenOverlay == Overlay.None && (Page == Page.Search || TrackListScreen.IsFilteringList);
        bool isShown =
            !IsMiniPlayer
            && (
                isWelcome
                || isNaming
                || isEditing
                || isInPalette
                || FilterPanel.ShowsField
                || isTyping
            );
        InputBox.Visible = isShown;
        // The details place it next to their other field.
        if (!isShown || isEditing)
            return;
        if (isWelcome)
            PlaceField(
                InputBox,
                GuideScreen.WelcomeFieldX + 14,
                GuideScreen.WelcomeFieldY,
                Math.Max(1, GuideScreen.WelcomeFieldWidth - 28),
                43,
                16
            );
        else if (isNaming)
        {
            var field = PlaylistEditor.NewPlaylistField;
            PlaceField(InputBox, field.X + 14, field.Y, field.Width - 28, field.Height - 1, 16);
        }
        else if (FilterPanel.ShowsField)
            FilterPanel.Layout();
        else if (isInPalette)
        {
            var field = QuickPalette.PaletteField;
            PlaceField(
                InputBox,
                field.X + PaletteRow.TextLeft,
                field.Y,
                field.Width - PaletteRow.TextLeft - 14,
                field.Height - 1,
                16
            );
        }
        else if (Page == Page.Search)
            PlaceField(
                InputBox,
                TopBar.SearchTextArea.X,
                TopBar.SearchTextArea.Y,
                TopBar.SearchTextArea.Width,
                TopBar.SearchTextArea.Height,
                15
            );
        else
            PlaceField(InputBox, ClientSize.Width / Canvas.Scale - 454, 12, 226, 35, 15);
    }

    private void ApplyInterfaceSize()
    {
        float scale = _systemScale * Settings.InterfacePercent / 100f;
        if (!IsTestMode)
        {
            // The whole window must fit, even on a small screen.
            var work = Screen.PrimaryScreen.WorkingArea;
            scale = Math.Min(scale, Math.Min(work.Width / 910f, work.Height / 650f));
        }
        if (scale == Canvas.Scale && MinimumSize.Width > 0)
            return;
        Canvas.Scale = scale;
        if (IsMiniPlayer)
            MiniPlayer.Toggle();
        MinimumSize = new Size(Canvas.ToPixels(880), Canvas.ToPixels(610));
        LayoutInputs();
    }

    internal async void RunAndReport(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Notices.ShowError(ex);
        }
        if (!IsDisposed)
        {
            GuideScreen.RefreshGuide();
            LayoutInputs();
            Invalidate();
        }
    }

    internal void ExecuteAndReport(Action action)
    {
        try
        {
            action();
            Invalidate();
        }
        catch (Exception ex)
        {
            Notices.ShowError(ex);
        }
    }

    private void OnClockTick()
    {
        long now = NowMs;
        SoloistScreen.PollReceiver(now);
        SoloistScreen.LookForSoloist();
        GuideScreen.RefreshGuide();
        CleanMemory(now);
        Player.CheckSleepTimer();
        Player.CheckPendingQueue();
        CloseForgottenMenu();
        ShowTaskbarButtons();
        // A pause from Aura and signing out do not go through StateChanged.
        ShowPlaybackInTitle();
        Fader.Check();
        SoloistScreen.CheckSound(now);
        Updates.Check(now);
        ConnectionPill.Check(now);
        SoloistScreen.CheckRenewal(now);
        CheckFullScreen(now);
        Updates.PlayOnStart(now);
        CheckPageLimits();
        DuplicatesScreen.Button.OnClockTick();
        SettingsScreen.ConfirmButton.OnClockTick();
        _mediaControls?.Show(Player.CurrentTrack, Player.IsPlaying);
        if (Player.IsPlaying && !Player.IsSendingCommand)
            Player.SaveSession();
        if (now >= Notices.Until)
            Notices.Hide();
        if (
            Spotify.Connected
            && now >= Player.NextPollAt
            && !Player.IsPolling
            && !Player.IsSendingCommand
        )
            RunAndReport(() => Player.SyncAsync(false));
        if (
            CoverStore.CoverRetryAt.Count > 0
            && WindowState != FormWindowState.Minimized
            && CoverStore.VisibleCovers.Any(url =>
                CoverStore.CoverRetryAt.TryGetValue(url, out long due) && due <= now
            )
        )
            Invalidate();
        if (ShouldShowLoader && !Motion.IsRunning && WindowState != FormWindowState.Minimized)
            Motion.Animate(160);
        // Without clouds nothing else moves that page while the next cover grows.
        if (SongChange.Amount > 0 && Page == Page.NowPlaying && Player.IsPlaying)
            if (!Backdrop.AreCloudsMoving)
                Motion.Animate(1100);
        if (Player.IsPlaying && WindowState != FormWindowState.Minimized)
        {
            int height = Canvas.ToPixels(PlayerHeight + 8);
            Invalidate(new Rectangle(0, ClientSize.Height - height, ClientSize.Width, height));
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RoundWindow(Handle);
        TaskbarIdentity.Apply(Handle);
    }
}
