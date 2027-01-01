namespace Aura;

/// <summary>
/// The cover of Liked Songs: clouds with the colours of what plays, and a white heart that stays
/// still.
/// </summary>
internal sealed class LikedCover(MainWindow window) : AppScreen(window)
{
    private const float SmallSize = 100;

    /// <summary>A page can show it more than once, and each place needs its own clouds.</summary>
    private readonly Dictionary<(int Index, bool IsSmall), CloudPatch> _patches = [];
    private long _paint;
    private int _shown;

    internal void Draw(float x, float y, float size)
    {
        if (_paint != Window.PaintCount)
        {
            _paint = Window.PaintCount;
            _shown = 0;
        }
        var place = (_shown++, size < SmallSize);
        if (!_patches.TryGetValue(place, out var patch))
            _patches[place] = patch = new(
                Window,
                // A small one has room for fewer clouds, and they take less to make.
                size < SmallSize
                    ? new(16, 1.5f)
                    : new(44, 2.3f),
                DrawHeart,
                false
            );
        patch.Draw(x, y, size, GetCoverRadius(size));
    }

    internal static void DrawHeart(Graphics graphics, int pixels) =>
        IconShapes.TryDraw(
            graphics,
            Icons.HeartFilled,
            pixels / 2f,
            pixels / 2f,
            pixels * .36f,
            Color.White
        );

    internal void Release()
    {
        foreach (var patch in _patches.Values)
            patch.Release();
    }
}
