namespace Aura;

/// <summary>
/// A small piece of the window with moving clouds and something still over them. It draws only
/// itself, because drawing the whole window many times a second would take much more.
/// </summary>
/// <param name="clouds">How they look.</param>
/// <param name="drawOver">What goes over the clouds, on a square of this many pixels.</param>
/// <param name="stopsInPause">Whether the clouds wait while no music sounds.</param>
internal sealed class CloudPatch(
    MainWindow window,
    Clouds clouds,
    Action<Graphics, int> drawOver,
    bool stopsInPause
) : AppScreen(window)
{
    private System.Windows.Forms.Timer _timer;
    private Rectangle _area;
    private float _radius;

    /// <summary>The drawing of the window that had it for the last time.</summary>
    private long _paint;

    /// <summary>Part of it is under the top bar or the player.</summary>
    private bool _isCut;

    internal void Draw(float x, float y, float size, float radius)
    {
        int pixels = Canvas.ToPixels(size);
        if (pixels < 2)
            return;
        var graphics = Canvas.Graphics;
        var transform = graphics.TransformElements;
        _area = new(
            (int)MathF.Round(x * transform.M11 + transform.M31),
            (int)MathF.Round(y * transform.M22 + transform.M32),
            pixels,
            pixels
        );
        _radius = Math.Min(radius * Canvas.Scale, pixels / 2f);
        _isCut =
            y < MainWindow.TopBarHeight && y + size > 0 || y < PlayerTop && y + size > PlayerTop;
        _paint = Window.PaintCount;
        Render();
        graphics.ResetTransform();
        using (var brush = new TextureBrush(clouds.Picture, WrapMode.TileFlipXY))
        using (var shape = CreateShape(0))
        {
            brush.TranslateTransform(_area.X, _area.Y);
            graphics.FillPath(brush, shape);
        }
        graphics.TransformElements = transform;
        if (!IsMoving)
            return;
        if (_timer == null)
        {
            _timer = new() { Interval = Clouds.FrameMs };
            _timer.Tick += (s, e) => OnTick();
            Window.Disposed += (s, e) => _timer.Dispose();
        }
        _timer.Start();
    }

    private bool IsMoving => Motion.IsEnabled && (!stopsInPause || Player.IsPlaying);

    private void Render()
    {
        var colors =
            Player.CurrentTrack == null
                ? Clouds.RestColors
                : Clouds.Prepare(Window.Backdrop.CoverColors);
        float seconds = stopsInPause ? Window.Backdrop.MusicSeconds : Window.Backdrop.Seconds;
        clouds.Render(_area.Width, _area.Height, seconds, colors);
        using var graphics = Graphics.FromImage(clouds.Picture);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        drawOver(graphics, _area.Width);
    }

    /// <param name="inset">Pixels that are left out around it.</param>
    private GraphicsPath CreateShape(float inset) =>
        CreateRoundedRect(
            _area.X + inset,
            _area.Y + inset,
            _area.Width - 2 * inset,
            _area.Height - 2 * inset,
            _radius
        );

    private void OnTick()
    {
        // The last drawing of the window did not have it, so it is no longer on screen.
        if (
            IsDisposed
            || _paint != Window.PaintCount
            || !IsMoving
            || !Window.Visible
            || Window.WindowState == FormWindowState.Minimized
        )
        {
            _timer.Stop();
            return;
        }
        // The other animations already draw everything.
        if (Motion.IsRunning)
            return;
        bool canBeUnder =
            _isCut
            // A cover lights up under the pointer.
            || _area.Contains(Window.PointToClient(Cursor.Position))
            || Window.OpenOverlay != MainWindow.Overlay.None
            || Window.Notices.Until > NowMs
            || Widgets.TooltipText != "";
        if (canBeUnder || clouds.Picture == null)
        {
            // The window puts each thing in its place.
            Window.Invalidate(Rectangle.Inflate(_area, 1, 1));
            return;
        }
        Render();
        using var graphics = Window.CreateGraphics();
        // The smooth edge is already there, and drawing it over itself would spoil it.
        using var shape = CreateShape(_radius * 2 >= _area.Width ? 1 : 0);
        PixelCopy.Show(graphics, clouds.Picture, _area.X, _area.Y, shape);
    }

    internal void Release()
    {
        _timer?.Stop();
        clouds.Dispose();
    }
}
