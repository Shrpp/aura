using System.Drawing.Text;

namespace Aura;

internal sealed partial class MainWindow
{
    private const float OverlayWidth = 478;

    private Overlay _overlay;
    private RectangleF _overlayBounds;
    private bool _showingSourceList;
    private int _overlayScroll;
    private int _overlayScrollLimit;
    private long _overlayOpenedAt;

    private enum Overlay
    {
        None,
        Queue,
        Dj,
        Welcome,
        NewPlaylist,
        Credits,
        Palette,
    }

    private void CloseOverlay()
    {
        StartCrossfade();
        if (_overlay == Overlay.Dj)
        {
            _djTicket++;
            _isBuildingDj = false;
        }
        bool wasTyping = _overlay is Overlay.NewPlaylist or Overlay.Palette;
        ForgetPalette();
        _overlay = Overlay.None;
        // The page shares the text box with this panel.
        if (wasTyping)
        {
            _inputBox.PlaceholderText = _pagePlaceholder;
            _inputBox.Text = _page == Page.Search ? _searchText : _listView.Text;
        }
        _focusedHitArea = -1;
        _hitAreas.Clear();
        _menuTargets.Clear();
        _sliders.Clear();
        LayoutInputs();
        Invalidate();
    }

    private void ToggleOverlay(Overlay kind, bool refresh = true)
    {
        if (_overlay == kind)
        {
            CloseOverlay();
            return;
        }
        if (_overlay != Overlay.None)
            CloseOverlay();
        if (kind is Overlay.NewPlaylist or Overlay.Palette)
            _pagePlaceholder = _inputBox.PlaceholderText;
        _overlay = kind;
        _overlayOpenedAt = NowMs;
        _overlayScroll = _overlayScrollLimit = 0;
        _showingSourceList = false;
        _focusedHitArea = -1;
        _hitAreas.Clear();
        _menuTargets.Clear();
        _sliders.Clear();
        ActiveControl = null;
        Animate(205);
        LayoutInputs();
        Invalidate();
        if (
            kind == Overlay.Queue
            && refresh
            && !_isTestMode
            && _spotify.Connected
            && !_isShuffling
            && _pendingShuffle == null
            && !_isLoadingQueue
        )
            RunAndReport(RefreshQueueOverlayAsync);
    }

    private void DrawOverlay()
    {
        if (_overlay is Overlay.None or Overlay.Welcome)
            return;
        _hitAreas.Clear();
        _menuTargets.Clear();
        _sliders.Clear();
        _tooltipText = "";
        float fade = GetAnimationProgress(_overlayOpenedAt, 195);
        using (
            var dim = new SolidBrush(
                Color.FromArgb((int)((IsLight ? 90 : 150) * fade), Color.Black)
            )
        )
            _graphics.FillRectangle(dim, 0, 0, _windowWidth, _playerTop);
        int rows = Math.Clamp((int)((_playerTop - FloatingMargin - 233) / 56), 4, 7);
        float width = OverlayWidth;
        float height = _overlay switch
        {
            Overlay.Dj => DjOverlayHeight,
            Overlay.NewPlaylist => NewPlaylistHeight,
            Overlay.Credits => GetCreditsHeight(),
            _ => 180 + 56 * rows,
        };
        float x = _windowWidth - width - FloatingMargin;
        float y = _playerTop - height - FloatingMargin;
        if (_overlay == Overlay.Palette)
        {
            var place = GetPaletteBounds();
            (x, y, width, height) = (place.X, place.Y, place.Width, place.Height);
        }
        _overlayBounds = new(x, y, width, height);
        void PanelBody()
        {
            FillRoundedRect(x, y, width, height, Shade(0x303030), PanelRadius);
            FillRoundedRect(x + 1, y + 1, width - 2, height - 2, PanelColor, PanelRadius - 1);
            if (_overlay == Overlay.Dj)
                DrawDjOverlay(x, y, width);
            else if (_overlay == Overlay.Credits)
                DrawCreditsOverlay(x, y, width, height);
            else if (_overlay == Overlay.NewPlaylist)
                DrawNewPlaylistOverlay(x, y);
            else if (_overlay == Overlay.Palette)
                DrawPalette(x, y, width);
            else
                DrawQueueOverlay(x, y, width, rows);
            DrawIconButton(Icons.Close, x + width - 30, y + 33, CloseOverlay, 10);
        }
        if (fade >= .999f)
        {
            PanelBody();
            return;
        }
        var target = _graphics;
        using var layer = new Bitmap(
            ToPixels(width) + 2,
            ToPixels(height) + 2,
            PixelFormat.Format32bppPArgb
        );
        using var graphics = Graphics.FromImage(layer);
        try
        {
            _graphics = graphics;
            _graphics.SmoothingMode = SmoothingMode.AntiAlias;
            _graphics.TextRenderingHint = TextHint;
            _graphics.ScaleTransform(_uiScale, _uiScale);
            _graphics.TranslateTransform(-(int)x, -(int)y);
            PanelBody();
        }
        finally
        {
            _graphics = target;
        }
        using var alpha = new ImageAttributes();
        alpha.SetColorMatrix(new ColorMatrix { Matrix33 = fade });
        _graphics.DrawImage(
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
