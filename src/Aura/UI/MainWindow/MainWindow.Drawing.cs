namespace Aura;

internal sealed partial class MainWindow
{
    internal const float PageMargin = 34;

    internal Canvas Canvas { get; } = new();
    internal Widgets Widgets { get; }
    internal float WindowWidth { get; set; }
    internal float WindowHeight { get; set; }
    internal float ContentLeft { get; } = PageMargin;
    internal float ContentRight { get; set; }
    internal float ContentWidth { get; set; }
    internal float PlayerTop { get; set; }

    private void DisposeGraphics()
    {
        ReleaseOldFrame();
        Backdrop.Light?.Dispose();
        Backdrop.PreviousLight?.Dispose();
        foreach (var bitmap in CoverStore.Pictures.Values)
            bitmap?.Dispose();
        LikedCover.Release();
        PlayerBar.Release();
        Backdrop.ReleaseClouds();
        Canvas.Dispose();
    }
}
