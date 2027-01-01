namespace Aura;

/// <summary>
/// The cover of Liked Songs: clouds with the colours of what plays, and a white heart that stays
/// still.
/// </summary>
internal sealed class LikedCover(MainWindow window) : AppScreen(window)
{
    // 25 times a second is enough for something this slow.
    private readonly CloudPatch _clouds = new(window, new(44, 2.3f), DrawHeart, false);

    internal void Draw(float x, float y, float size) =>
        _clouds.Draw(x, y, size, GetCoverRadius(size));

    private static void DrawHeart(Graphics graphics, int pixels) =>
        IconShapes.TryDraw(
            graphics,
            Icons.HeartFilled,
            pixels / 2f,
            pixels / 2f,
            pixels * .36f,
            Color.White
        );

    internal void Release() => _clouds.Release();
}
