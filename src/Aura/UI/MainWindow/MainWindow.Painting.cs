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
            catch (ArgumentException ex) when (Page == Page.LocalAudio)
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
                Motion.IsEnabled = false;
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
                Widgets.Clear();
                MenuTargets.Clear();
                e.Graphics.Clear(ToColor(BackgroundColor));
                TextRenderer.DrawText(
                    e.Graphics,
                    "Aura   ·   " + Translate("Press Esc to go Home"),
                    SystemFonts.MessageBoxFont,
                    new Point(Canvas.ToPixels(24), Canvas.ToPixels(24)),
                    ToColor(InkColor)
                );
                Widgets.HitAreas.Add(
                    (
                        new RectangleF(
                            0,
                            0,
                            ClientSize.Width / Canvas.Scale,
                            ClientSize.Height / Canvas.Scale
                        ),
                        NavigateBack
                    )
                );
            }
        }
        finally
        {
            e.Graphics.Restore(state);
            Canvas.Graphics = null;
            _isPainting = false;
        }
    }

    private void DrawPage()
    {
        switch (Page)
        {
            case Page.Home:
                HomeScreen.Draw();
                break;
            case Page.Search:
                SearchScreen.Draw();
                break;
            case Page.Playlists:
            case Page.SavedAlbums:
            case Page.FollowedArtists:
                CollectionScreen.Draw();
                break;
            case Page.Releases:
                ReleasesScreen.Draw();
                break;
            case Page.SpotifyLists:
                SpotifyListsScreen.Draw();
                break;
            case Page.Duplicates:
                DuplicatesScreen.Draw();
                break;
            case Page.Playlist:
            case Page.Liked:
            case Page.Album:
                TrackListScreen.Draw();
                break;
            case Page.Queue:
                QueuePanel.DrawPage();
                break;
            case Page.Devices:
                DevicesScreen.Draw();
                break;
            case Page.Artist:
                ArtistScreen.Draw();
                break;
            case Page.NowPlaying:
                NowPlayingScreen.Draw();
                break;
            case Page.Settings:
                SettingsScreen.Draw();
                break;
            case Page.LocalAudio:
                SoloistScreen.Draw();
                break;
            case Page.StreamCounts:
                StreamCountsScreen.Draw();
                break;
            case Page.Report:
                ReportScreen.Draw();
                break;
        }
    }

    /// <summary>How many times the window was drawn.</summary>
    internal long PaintCount { get; private set; }

    private void DrawWindow(Graphics graphics)
    {
        PaintCount++;
        BeginTitleFrame();
        CoverStore.VisibleCovers.Clear();
        Widgets.TooltipText = "";
        Widgets.Clear();
        MenuTargets.Clear();
        WindowWidth = ClientSize.Width / Canvas.Scale;
        Widgets.Width = WindowWidth;
        WindowHeight = ClientSize.Height / Canvas.Scale;
        ContentRight = WindowWidth - PageMargin;
        ContentWidth = ContentRight - ContentLeft;
        PlayerTop = WindowHeight - PlayerHeight;
        Canvas.Begin(graphics);
        if (IsMiniPlayer || OpenOverlay == Overlay.Welcome || !Backdrop.HasClouds)
            Canvas.Graphics.Clear(ToColor(BackgroundColor));
        ScrollLimit = 0;
        SongChange.Update();
        if (IsMiniPlayer)
            MiniPlayer.Draw();
        else if (OpenOverlay == Overlay.Welcome)
        {
            // It covers everything, so there is no need to draw what is behind.
            GuideScreen.DrawWelcome();
            DrawCrossfade(ClientSize.Height);
            Notices.Draw();
        }
        else
        {
            var actualPointer = Widgets.Pointer;
            if (OpenOverlay != Overlay.None)
                Widgets.Pointer = new(-1, -1);
            UpdateScrollPosition();
            Backdrop.Draw();
            DrawPage();
            FillViewport();
            if (ShouldShowLoader)
                DrawLoadingIndicator(ContentLeft + (ContentWidth - 128) / 2, PlayerTop - 14, 128);
            if (!IsFullScreen)
                TopBar.Draw();
            Widgets.Pointer = actualPointer;
            DrawOverlay();
            DrawCrossfade(Canvas.ToPixels(PlayerTop));
            if (IsFullScreen)
                DrawFullScreenControls();
            else
                PlayerBar.Draw();
            Notices.Draw();
        }
        Widgets.DrawFocus();
        if (!IsMiniPlayer)
            Widgets.DrawTooltip();
        EndTitleFrame();
        Canvas.Graphics.ResetTransform();
    }
}
