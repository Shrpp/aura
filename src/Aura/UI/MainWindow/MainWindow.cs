namespace Aura;

internal sealed partial class MainWindow : Form
{
    private readonly SpotifyClient _spotify;
    private readonly List<Song> _tracks = [];
    private readonly Library _library;
    private readonly List<Song> _upcoming = [];
    private readonly System.Windows.Forms.Timer _clockTimer = new() { Interval = 1000 };
    private readonly TextBox _inputBox = new()
    {
        BackColor = ToColor(FieldColor),
        ForeColor = ToColor(InkColor),
        BorderStyle = BorderStyle.None,
        MaxLength = 100,
    };
    private bool _isTestMode;
    private readonly float _systemScale;

    internal MainWindow(
        bool verify = false,
        bool showPc = false,
        SpotifyClient testApi = null,
        SoloistReceiver testReceiver = null,
        bool playsOnStart = false
    )
    {
        _spotify = testApi ?? new();
        _receiver = testReceiver ?? new();
        _isTestMode = verify;
        _motion = new(() => CanAnimate, () => ShouldShowLoader, DrawFrame);
        _widgets = new(_canvas, _motion, () => AccentColor, DescribeIcon);
        _likedSongs = CreateLikedSongs();
        _library = new(_spotify);
        _library.Changed += Invalidate;
        _genreReader = new(_spotify, !_isTestMode);
        // [pieces]
        if (playsOnStart)
            _playOnStartUntil = NowMs + MaxPlayOnStartMs;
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
            Math.Min(work.Width - 12, _canvas.ToPixels(1170)),
            Math.Min(work.Height - 12, _canvas.ToPixels(758))
        );
        MaximizedBounds = work;
        RestoreWindowPlace();
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        InitializeReceiver();
        InitializeMotion();
        InitializeStreamCounts();
        InitializeReport();
        Controls.Add(_inputBox);
        _inputBox.Visible = false;
        InitializeSearch();
        InitializeTitles();
        InitializeLyrics();
        _inputBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (_overlay == Overlay.Welcome)
                    RunAndReport(RequestSignInAsync);
                else if (_overlay == Overlay.NewPlaylist)
                    RunAndReport(CreatePlaylistAsync);
                else if (_overlay == Overlay.Palette)
                    RunPaletteRow(_paletteIndex);
                else if (_page == Page.Search)
                    RunAndReport(async () =>
                    {
                        await SubmitSearchAsync();
                        RememberSearch();
                    });
            }
        };
        _inputBox.TextChanged += (s, e) =>
        {
            if (_overlay is Overlay.Welcome or Overlay.NewPlaylist)
                return;
            if (_overlay == Overlay.Palette)
                FindInPalette();
            else if (_page == Page.Search)
                OnSearchTextChanged();
            else if (_isFilteringList)
            {
                _listView = _listView with { Text = _inputBox.Text.Trim() };
                _scroll = 0;
                Invalidate();
            }
        };
        _clockTimer.Tick += (s, e) => OnClockTick();
        _fadeTimer.Tick += (s, e) => OnFadeTick();
        if (!_isTestMode)
            Shown += (s, e) =>
            {
                ExecuteAndReport(() =>
                {
                    _spotify.Load();
                });
                if (_spotify.Connected)
                    RestoreSession();
                // Show the first picture now. Windows takes a while to prepare what follows.
                Update();
                InitializeMediaControls();
                RunningCopy.Listen(this, ShowFromTray, ExitCompletely);
                ApplyGlobalShortcuts();
                ApplyEqualizer();
                _streamApiKey = ServiceSecret.Read(ServiceSecret.GetFile(StreamCountsService));
                _clockTimer.Start();
                if (_spotify.Connected)
                {
                    RestoreReceiver();
                    RunAndReport(LoadLibraryAsync);
                    RunAndReport(() => SyncPlaybackAsync(true));
                    if (showPc)
                        OpenLocalAudio();
                }
                OfferWelcome();
            };
        // The window that gets the attention is known once this event ends.
        Deactivate += (s, e) => BeginInvoke(CloseForgottenMenu);
        FormClosing += (s, e) =>
        {
            SaveSession(true);
            SaveWindowPlace();
            if (!StaysOpenOnClose(e.CloseReason))
                return;
            e.Cancel = true;
            HideToTray();
        };
        FormClosed += (s, e) =>
        {
            CancelPendingSearch();
            _searchTimer.Dispose();
            _titleTimer.Dispose();
            _lyricsTimer.Dispose();
            DisableStreamCounts();
            _streamTimer.Dispose();
            _likedSongs.Dispose();
            _likeLogin?.Cancel();
            _loginRequest?.Cancel();
            _songLyrics.Dispose();
            _clockTimer.Stop();
            _fadeTimer.Dispose();
            _mediaControls?.Dispose();
            _taskbarButtons.Dispose();
            _tooltipTimer.Dispose();
            _menu?.Dispose();
            DisposeTray();
            _receiver.Dispose();
            DisposeGraphics();
        };
        Resize += (s, e) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                ReleaseDrawings();
                return;
            }
            LayoutInputs();
            Invalidate();
        };
    }

    private void LayoutInputs()
    {
        LayoutReceiverKey();
        LayoutStreamKey();
        LayoutReport();
        bool isWelcome = IsGuideAt(GuideStep.Account);
        bool isNaming = _overlay == Overlay.NewPlaylist;
        bool isInPalette = _overlay == Overlay.Palette;
        bool isTyping = _overlay == Overlay.None && (_page == Page.Search || _isFilteringList);
        bool isShown = !_isMiniPlayer && (isWelcome || isNaming || isInPalette || isTyping);
        _inputBox.Visible = isShown;
        if (!isShown)
            return;
        if (isWelcome)
            PlaceField(
                _inputBox,
                _welcomeFieldX + 14,
                _welcomeFieldY,
                Math.Max(1, _welcomeFieldWidth - 28),
                43,
                16
            );
        else if (isNaming)
        {
            var field = NewPlaylistField;
            PlaceField(_inputBox, field.X + 14, field.Y, field.Width - 28, field.Height - 1, 16);
        }
        else if (isInPalette)
        {
            var field = PaletteField;
            PlaceField(
                _inputBox,
                field.X + PaletteTextLeft,
                field.Y,
                field.Width - PaletteTextLeft - 14,
                field.Height - 1,
                16
            );
        }
        else if (_page == Page.Search)
            PlaceField(
                _inputBox,
                _searchTextArea.X,
                _searchTextArea.Y,
                _searchTextArea.Width,
                _searchTextArea.Height,
                15
            );
        else
            PlaceField(_inputBox, ClientSize.Width / _canvas.Scale - 454, 12, 226, 35, 15);
    }

    private void ApplyInterfaceSize()
    {
        float scale = _systemScale * _settings.InterfacePercent / 100f;
        if (!_isTestMode)
        {
            // The whole window must fit, even on a small screen.
            var work = Screen.PrimaryScreen.WorkingArea;
            scale = Math.Min(scale, Math.Min(work.Width / 910f, work.Height / 650f));
        }
        if (scale == _canvas.Scale && MinimumSize.Width > 0)
            return;
        _canvas.Scale = scale;
        if (_isMiniPlayer)
            ToggleMiniPlayer();
        MinimumSize = new Size(_canvas.ToPixels(880), _canvas.ToPixels(610));
        LayoutInputs();
    }

    private async void RunAndReport(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
        if (!IsDisposed)
        {
            RefreshGuide();
            LayoutInputs();
            Invalidate();
        }
    }

    private void ExecuteAndReport(Action action)
    {
        try
        {
            action();
            Invalidate();
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void OnClockTick()
    {
        long now = NowMs;
        PollReceiver(now);
        LookForSoloist();
        RefreshGuide();
        CheckSleepTimer();
        CheckPendingQueue();
        CloseForgottenMenu();
        ShowTaskbarButtons();
        CheckFade();
        CheckSound(now);
        CheckForUpdate(now);
        CheckRenewal(now);
        CheckFullScreen(now);
        PlayOnStart(now);
        CheckPageLimits();
        _mediaControls?.Show(_currentTrack, _isPlaying);
        if (_isPlaying && !_isSendingCommand)
            SaveSession();
        if (now >= _toastUntil)
            HideToast();
        if (_spotify.Connected && now >= _nextPollAt && !_isPolling && !_isSendingCommand)
            RunAndReport(() => SyncPlaybackAsync(false));
        if (
            _coverRetryAt.Count > 0
            && WindowState != FormWindowState.Minimized
            && _visibleCovers.Any(url => _coverRetryAt.TryGetValue(url, out long due) && due <= now)
        )
            Invalidate();
        if (ShouldShowLoader && !_motion.IsRunning && WindowState != FormWindowState.Minimized)
            _motion.Animate(160);
        if (_isPlaying && WindowState != FormWindowState.Minimized)
        {
            int height = _canvas.ToPixels(PlayerHeight + 8);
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
