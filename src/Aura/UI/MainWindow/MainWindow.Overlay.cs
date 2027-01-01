using System.Drawing.Text;

namespace Aura;

internal sealed partial class MainWindow
{
    internal const float OverlayWidth = 478;

    internal Overlay OpenOverlay { get; set; }
    internal RectangleF OverlayBounds { get; set; }
    private long _overlayOpenedAt;

    internal enum Overlay
    {
        None,
        Queue,
        Dj,
        Welcome,
        NewPlaylist,
        Credits,
        Palette,
        PlaylistDetails,
        Filter,
        DeletePlaylist,
    }

    /// <summary>These panels borrow the text box of the page.</summary>
    private static bool IsTypingOverlay(Overlay kind) =>
        kind is Overlay.NewPlaylist or Overlay.Palette or Overlay.PlaylistDetails or Overlay.Filter;

    internal void CloseOverlay()
    {
        StartCrossfade();
        if (OpenOverlay == Overlay.Dj)
            Dj.Cancel();
        bool wasTyping = IsTypingOverlay(OpenOverlay);
        QuickPalette.Forget();
        PlaylistDetails.Forget();
        OpenOverlay = Overlay.None;
        // The page shares the text box with this panel.
        if (wasTyping)
        {
            InputBox.PlaceholderText = QuickPalette.PagePlaceholder;
            InputBox.Text =
                Page == Page.Search ? SearchScreen.SearchText : TrackListScreen.ListView.Text;
        }
        Widgets.FocusedArea = -1;
        Widgets.Clear();
        MenuTargets.Clear();
        LayoutInputs();
        Invalidate();
    }

    internal void ToggleOverlay(Overlay kind, bool refresh = true)
    {
        if (OpenOverlay == kind)
        {
            CloseOverlay();
            return;
        }
        if (OpenOverlay != Overlay.None)
            CloseOverlay();
        if (IsTypingOverlay(kind))
            QuickPalette.PagePlaceholder = InputBox.PlaceholderText;
        OpenOverlay = kind;
        _overlayOpenedAt = NowMs;
        QueuePanel.Scroll = QueuePanel.ScrollLimit = 0;
        QueuePanel.ShowingSourceList = false;
        Widgets.FocusedArea = -1;
        Widgets.Clear();
        MenuTargets.Clear();
        ActiveControl = null;
        Motion.Animate(205);
        LayoutInputs();
        Invalidate();
        if (kind == Overlay.Queue && !IsTestMode && Spotify.Connected)
            RunAndReport(() => LikedSongs.LoadQueueAsync(Player.Upcoming.ToList()));
        if (
            kind == Overlay.Queue
            && refresh
            && !IsTestMode
            && Spotify.Connected
            && !Player.IsShuffling
            && Player.PendingShuffle == null
            && !Player.IsLoadingQueue
        )
            RunAndReport(Player.RefreshQueueOverlayAsync);
    }

    private void DrawOverlay()
    {
        if (OpenOverlay is Overlay.None or Overlay.Welcome)
            return;
        Widgets.Clear();
        MenuTargets.Clear();
        Widgets.TooltipText = "";
        float fade = Motion.GetProgress(_overlayOpenedAt, 195);
        // The list changes behind the filters, so it stays in sight.
        int darkness =
            OpenOverlay == Overlay.Filter ? 0
            : IsLight ? 90
            : 150;
        using (var dim = new SolidBrush(Color.FromArgb((int)(darkness * fade), Color.Black)))
            Canvas.Graphics.FillRectangle(dim, 0, 0, WindowWidth, PlayerTop);
        int rows = Math.Clamp((int)((PlayerTop - FloatingMargin - 233) / 56), 4, 7);
        float width = OverlayWidth;
        float height = OpenOverlay switch
        {
            Overlay.Dj => DjPanel.Height,
            Overlay.NewPlaylist => PlaylistEditor.NewPlaylistHeight,
            Overlay.Credits => CreditsPanel.GetHeight(),
            _ => 180 + 56 * rows,
        };
        float x = WindowWidth - width - FloatingMargin;
        float y = PlayerTop - height - FloatingMargin;
        RectangleF? ownPlace = OpenOverlay switch
        {
            Overlay.Palette => QuickPalette.GetBounds(),
            Overlay.PlaylistDetails => PlaylistDetails.GetBounds(),
            Overlay.Filter => FilterPanel.GetBounds(),
            Overlay.DeletePlaylist => DeletePlaylistPanel.GetBounds(),
            _ => null,
        };
        if (ownPlace is RectangleF place)
            (x, y, width, height) = (place.X, place.Y, place.Width, place.Height);
        OverlayBounds = new(x, y, width, height);
        void PanelBody()
        {
            Canvas.FillRoundedRect(x, y, width, height, Shade(0x303030), PanelRadius);
            Canvas.FillRoundedRect(
                x + 1,
                y + 1,
                width - 2,
                height - 2,
                PanelColor,
                PanelRadius - 1
            );
            if (OpenOverlay == Overlay.Filter)
            {
                // It closes by pressing outside, as a list of Windows does.
                FilterPanel.Draw(x, y, height);
                return;
            }
            if (OpenOverlay == Overlay.Dj)
                DjPanel.Draw(x, y, width);
            else if (OpenOverlay == Overlay.Credits)
                CreditsPanel.Draw(x, y, width, height);
            else if (OpenOverlay == Overlay.NewPlaylist)
                PlaylistEditor.DrawNewPlaylistOverlay(x, y);
            else if (OpenOverlay == Overlay.PlaylistDetails)
                PlaylistDetails.Draw(x, y);
            else if (OpenOverlay == Overlay.DeletePlaylist)
                DeletePlaylistPanel.Draw(x, y);
            else if (OpenOverlay == Overlay.Palette)
                QuickPalette.Draw(x, y, width);
            else
                QueuePanel.Draw(x, y, width, rows);
            Widgets.DrawIconButton(Icons.Close, x + width - 30, y + 33, CloseOverlay, 10);
        }
        if (fade >= .999f)
        {
            PanelBody();
            return;
        }
        using var layer = new Bitmap(
            Canvas.ToPixels(width) + 2,
            Canvas.ToPixels(height) + 2,
            PixelFormat.Format32bppPArgb
        );
        using var graphics = Graphics.FromImage(layer);
        Canvas.DrawOn(graphics, () =>
        {
            graphics.TranslateTransform(-(int)x, -(int)y);
            PanelBody();
        });
        using var alpha = new ImageAttributes();
        alpha.SetColorMatrix(new ColorMatrix { Matrix33 = fade });
        Canvas.Graphics.DrawImage(
            layer,
            new Rectangle((int)x, (int)(y + 12 * (1 - fade)), (int)width, (int)height),
            0,
            0,
            layer.Width,
            layer.Height,
            GraphicsUnit.Pixel,
            alpha
        );
    }
}
