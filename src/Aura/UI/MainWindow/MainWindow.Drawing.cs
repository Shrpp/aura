namespace Aura;

internal sealed partial class MainWindow
{
    private const float PageMargin = 34;

    private readonly Canvas _canvas = new();
    private readonly Widgets _widgets;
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
}
