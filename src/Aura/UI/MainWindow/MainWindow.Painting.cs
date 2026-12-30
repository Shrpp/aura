using System.Drawing.Text;

namespace Aura;

internal sealed partial class MainWindow
{
    private const TextRenderingHint TextHint = TextRenderingHint.AntiAlias;

    private bool _isPainting;
    private bool _showingFallbackFrame;
    private int _paintRecoveries;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (
            IsDisposed
            || Disposing
            || ClientSize.Width < 2
            || ClientSize.Height < 2
            || WindowState == FormWindowState.Minimized
        )
            return;
        if (_isPainting)
        {
            Invalidate();
            return;
        }
        _isPainting = true;
        var state = e.Graphics.Save();
        try
        {
            try
            {
                DrawWindow(e.Graphics);
                _showingFallbackFrame = false;
            }
            catch (ArgumentException ex) when (_page == Page.LocalAudio)
            {
                // A transient GDI+ surface error must not block the window message loop.
                _paintRecoveries++;
                try
                {
                    Directory.CreateDirectory(DataFolder);
                    File.WriteAllText(
                        Path.Combine(DataFolder, "render-error.txt"),
                        DateTime.UtcNow.ToString("O")
                            + " pc "
                            + ClientSize.Width
                            + "x"
                            + ClientSize.Height
                            + " dpi="
                            + DeviceDpi
                            + " count="
                            + _paintRecoveries
                            + Environment.NewLine
                            + ex.StackTrace
                    );
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                _animationsEnabled = false;
                e.Graphics.Restore(state);
                state = e.Graphics.Save();
                if (!_showingFallbackFrame)
                {
                    _showingFallbackFrame = true;
                    BeginInvoke(
                        (Action)(
                            () =>
                            {
                                if (!IsDisposed)
                                    Invalidate();
                            }
                        )
                    );
                }
                _hitAreas.Clear();
                _menuTargets.Clear();
                _sliders.Clear();
                e.Graphics.Clear(ToColor(BackgroundColor));
                TextRenderer.DrawText(
                    e.Graphics,
                    "Aura   ·   " + Translate("Press Esc to go Home"),
                    SystemFonts.MessageBoxFont,
                    new Point(ToPixels(24), ToPixels(24)),
                    ToColor(InkColor)
                );
                _hitAreas.Add(
                    (
                        new RectangleF(
                            0,
                            0,
                            ClientSize.Width / _uiScale,
                            ClientSize.Height / _uiScale
                        ),
                        NavigateBack
                    )
                );
            }
        }
        finally
        {
            e.Graphics.Restore(state);
            _graphics = null;
            _isPainting = false;
        }
    }

    private void DrawPage()
    {
        switch (_page)
        {
            case Page.Home:
                DrawHomePage();
                break;
            case Page.Search:
                DrawSearchPage();
                break;
            case Page.Playlists:
            case Page.SavedAlbums:
            case Page.FollowedArtists:
                DrawCollectionPage();
                break;
            case Page.Playlist:
            case Page.Liked:
            case Page.Album:
                DrawTrackListPage();
                break;
            case Page.Queue:
                DrawQueuePage();
                break;
            case Page.Devices:
                DrawDevicesPage();
                break;
            case Page.Artist:
                DrawArtistPage();
                break;
            case Page.NowPlaying:
                DrawNowPlayingPage();
                break;
            case Page.Settings:
                DrawSettingsPage();
                break;
            case Page.LocalAudio:
                DrawLocalAudioPage();
                break;
            case Page.StreamCounts:
                DrawStreamCountsPage();
                break;
            case Page.Report:
                DrawReportPage();
                break;
        }
    }

    private void DrawWindow(Graphics graphics)
    {
        BeginTitleFrame();
        _visibleCovers.Clear();
        _graphics = graphics;
        _tooltipText = "";
        _hitAreas.Clear();
        _menuTargets.Clear();
        _sliders.Clear();
        _windowWidth = ClientSize.Width / _uiScale;
        _windowHeight = ClientSize.Height / _uiScale;
        _contentRight = _windowWidth - PageMargin;
        _contentWidth = _contentRight - _contentLeft;
        _playerTop = _windowHeight - PlayerHeight;
        _graphics.ScaleTransform(_uiScale, _uiScale);
        _graphics.SmoothingMode = SmoothingMode.AntiAlias;
        _graphics.TextRenderingHint = TextHint;
        _graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        _graphics.Clear(ToColor(BackgroundColor));
        _scrollLimit = 0;
        if (_isMiniPlayer)
            DrawMiniPlayer();
        else
        {
            var actualPointer = _pointer;
            if (_overlay != Overlay.None)
                _pointer = new(-1, -1);
            UpdateScrollPosition();
            DrawLight();
            DrawPage();
            FillViewport();
            if (ShouldShowLoader)
                DrawLoadingIndicator(_playerTop - 14);
            if (!_isFullScreen)
                DrawTopBar();
            _pointer = actualPointer;
            DrawOverlay();
            DrawCrossfade();
            if (_isFullScreen)
                DrawFullScreenControls();
            else
                DrawPlayerBar();
            if (_overlay == Overlay.Welcome)
                DrawWelcome();
            DrawToast();
        }
        DrawKeyboardFocus();
        DrawTooltip();
        EndTitleFrame();
        _graphics.ResetTransform();
    }
}
