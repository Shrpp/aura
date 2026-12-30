using System.Drawing.Text;

namespace Aura;

internal sealed partial class MainWindow
{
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
                _motion.IsEnabled = false;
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
                _widgets.Clear();
                _menuTargets.Clear();
                e.Graphics.Clear(ToColor(BackgroundColor));
                TextRenderer.DrawText(
                    e.Graphics,
                    "Aura   ·   " + Translate("Press Esc to go Home"),
                    SystemFonts.MessageBoxFont,
                    new Point(_canvas.ToPixels(24), _canvas.ToPixels(24)),
                    ToColor(InkColor)
                );
                _widgets.HitAreas.Add(
                    (
                        new RectangleF(
                            0,
                            0,
                            ClientSize.Width / _canvas.Scale,
                            ClientSize.Height / _canvas.Scale
                        ),
                        NavigateBack
                    )
                );
            }
        }
        finally
        {
            e.Graphics.Restore(state);
            _canvas.Graphics = null;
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
        _widgets.TooltipText = "";
        _widgets.Clear();
        _menuTargets.Clear();
        _windowWidth = ClientSize.Width / _canvas.Scale;
        _widgets.Width = _windowWidth;
        _windowHeight = ClientSize.Height / _canvas.Scale;
        _contentRight = _windowWidth - PageMargin;
        _contentWidth = _contentRight - _contentLeft;
        _playerTop = _windowHeight - PlayerHeight;
        _canvas.Begin(graphics);
        _canvas.Graphics.Clear(ToColor(BackgroundColor));
        _scrollLimit = 0;
        if (_isMiniPlayer)
            DrawMiniPlayer();
        else
        {
            var actualPointer = _widgets.Pointer;
            if (_overlay != Overlay.None)
                _widgets.Pointer = new(-1, -1);
            UpdateScrollPosition();
            DrawLight();
            DrawPage();
            FillViewport();
            if (ShouldShowLoader)
                DrawLoadingIndicator(_playerTop - 14);
            if (!_isFullScreen)
                DrawTopBar();
            _widgets.Pointer = actualPointer;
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
        _widgets.DrawFocus();
        if (!_isMiniPlayer)
            _widgets.DrawTooltip();
        EndTitleFrame();
        _canvas.Graphics.ResetTransform();
    }
}
