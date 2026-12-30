namespace Aura;

internal sealed partial class MainWindow
{
    private const float PageMargin = 34;

    private readonly Canvas _canvas = new();
    private readonly Dictionary<string, Bitmap> _covers = new();
    private readonly SemaphoreSlim _coverSlots = new(6);
    private float _windowWidth;
    private float _windowHeight;
    private readonly float _contentLeft = PageMargin;
    private float _contentRight;
    private float _contentWidth;
    private float _playerTop;

    private void DisposeGraphics()
    {
        ReleaseOldFrame();
        _light?.Dispose();
        _previousLight?.Dispose();
        foreach (var bitmap in _covers.Values)
            bitmap?.Dispose();
        _canvas.Dispose();
    }

    /// <summary>Registers a clickable area for this frame. Returns whether the pointer is over it.</summary>
    private bool AddHitArea(float x, float y, float width, float height, Action action)
    {
        var rect = new RectangleF(x, y, width, height);
        if (_viewport is RectangleF viewport)
        {
            rect.Intersect(viewport);
            if (rect.Width < 1 || rect.Height < 1)
                rect = HiddenArea;
        }
        _hitAreas.Add((rect, action));
        return rect.Contains(_pointer);
    }

    /// <summary>Whether the last area is the one chosen with the keyboard.</summary>
    private bool IsLastAreaFocused => _focusedHitArea == _hitAreas.Count - 1;
}
