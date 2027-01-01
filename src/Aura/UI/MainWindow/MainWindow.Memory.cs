namespace Aura;

/// <summary>Gives memory and speed back when nobody is looking at the window.</summary>
internal sealed partial class MainWindow
{
    private bool _isFullSpeed;

    /// <summary>In view it moves well even without the focus. Out of view it saves battery.</summary>
    private void UpdateSpeed()
    {
        bool isInView = Visible && WindowState != FormWindowState.Minimized;
        if (isInView == _isFullSpeed)
            return;
        _isFullSpeed = isInView;
        ProcessSpeed.SetFull(isInView);
    }

    /// <summary>
    /// While minimized, Aura only needs to play. What was on screen stays, so that returning does
    /// not flicker, and the rest is read again from disk when it is needed.
    /// </summary>
    private void ReleaseDrawings()
    {
        foreach (
            string url in CoverStore
                .Pictures.Keys.Where(url =>
                    url != Player.CurrentTrack?.Cover && !CoverStore.VisibleCovers.Contains(url)
                )
                .ToArray()
        )
            CoverStore.Remove(url);
        LikedCover.Release();
        PlayerBar.Release();
        Backdrop.ReleaseClouds();
        Canvas.Release();
        BufferedGraphicsManager.Current.Invalidate();
        GiveMemoryBack();
    }

    private const int CleanEveryMs = 30_000;
    private const long SpareBytes = 10_000_000;
    private long _cleanedAt = NowMs;
    private long _keptBytes;

    /// <summary>
    /// Long lists leave a lot behind when they are read, and .NET keeps that memory for later. It
    /// takes about 10 ms, so it waits until nothing moves.
    /// </summary>
    private void CleanMemory(long now)
    {
        if (now - _cleanedAt < CleanEveryMs || Motion.IsRunning)
            return;
        _cleanedAt = now;
        if (GC.GetGCMemoryInfo().TotalCommittedBytes > _keptBytes + SpareBytes)
            GiveMemoryBack();
    }

    private void GiveMemoryBack()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
        _keptBytes = GC.GetGCMemoryInfo().TotalCommittedBytes;
    }
}
