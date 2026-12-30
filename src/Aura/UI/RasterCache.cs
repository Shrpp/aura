namespace Aura;

/// <summary>A picture and where it goes, in pixels from the point where it is asked for.</summary>
internal sealed record Raster(Bitmap Bitmap, int X = 0, int Y = 0);

/// <summary>
/// Keeps pictures that are already drawn at their final size. Copying one takes a small part of
/// the time that drawing it again would.
/// </summary>
/// <param name="maxBytes">Memory of each of the two generations.</param>
internal sealed class RasterCache<TKey>(long maxBytes)
{
    private const int MaxSeenKeys = 2000;

    // When the recent pictures fill their part, they become the older ones. Those still in use
    // move back, so the cache never has to draw everything again at once.
    private Dictionary<TKey, Raster> _recent = [];
    private Dictionary<TKey, Raster> _older = [];
    private readonly HashSet<TKey> _seenKeys = [];
    private long _recentBytes;

    internal long Bytes => _recentBytes + _older.Values.Sum(GetBytes);

    private static long GetBytes(Raster raster) => 4L * raster.Bitmap.Width * raster.Bitmap.Height;

    internal Raster Find(TKey key)
    {
        if (_recent.TryGetValue(key, out var raster))
            return raster;
        if (_older.Remove(key, out raster))
            Add(key, raster);
        return raster;
    }

    /// <summary>
    /// False the first time. Colours and sizes in the middle of an animation appear only once,
    /// and keeping them would waste memory.
    /// </summary>
    internal bool IsRepeated(TKey key)
    {
        if (_seenKeys.Remove(key))
            return true;
        if (_seenKeys.Count >= MaxSeenKeys)
            _seenKeys.Clear();
        _seenKeys.Add(key);
        return false;
    }

    internal void Add(TKey key, Raster raster)
    {
        if (_recentBytes + GetBytes(raster) > maxBytes)
        {
            DisposeAll(_older);
            (_recent, _older) = (_older, _recent);
            _recentBytes = 0;
        }
        _recent[key] = raster;
        _recentBytes += GetBytes(raster);
    }

    internal void Clear()
    {
        DisposeAll(_recent);
        DisposeAll(_older);
        _seenKeys.Clear();
        _recentBytes = 0;
    }

    private static void DisposeAll(Dictionary<TKey, Raster> rasters)
    {
        foreach (var raster in rasters.Values)
            raster.Bitmap.Dispose();
        rasters.Clear();
    }
}
