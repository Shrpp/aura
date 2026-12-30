namespace Aura;

/// <summary>Gives memory back when nobody is looking at the window.</summary>
internal sealed partial class MainWindow
{
    /// <summary>
    /// While minimized, Aura only needs to play. What was on screen stays, so that returning does
    /// not flicker, and the rest is read again from disk when it is needed.
    /// </summary>
    private void ReleaseDrawings()
    {
        foreach (
            string url in _covers
                .Keys.Where(url => url != _currentTrack?.Cover && !_visibleCovers.Contains(url))
                .ToArray()
        )
            RemoveCover(url);
        _textRasters.Clear();
        _coverRasters.Clear();
        ClearTextOutlines();
        BufferedGraphicsManager.Current.Invalidate();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
    }
}
