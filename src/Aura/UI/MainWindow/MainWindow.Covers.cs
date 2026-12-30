namespace Aura;

internal sealed partial class MainWindow
{
    private const int MaxCoversInMemory = 40;

    private readonly HashSet<string> _visibleCovers = [];
    private readonly HashSet<string> _loadingCovers = [];
    private readonly Dictionary<string, long> _coverUsage = [];
    private readonly Dictionary<string, long> _coverRetryAt = [];
    private long _coverUsageCounter;
    private const int CoverFadeMs = 240;
    private readonly Dictionary<string, long> _coverArrivedAt = [];

    private void TrimCovers()
    {
        foreach (string url in _covers.Keys.Where(IsUnusedLargeCover).ToArray())
            RemoveCover(url);
        if (_covers.Count <= MaxCoversInMemory)
            return;
        var victims = _covers
            .Keys.Where(url => url != _currentTrack?.Cover && !_visibleCovers.Contains(url))
            .OrderBy(url => _coverUsage.GetValueOrDefault(url))
            .Take(_covers.Count - MaxCoversInMemory)
            .ToArray();
        foreach (var url in victims)
            RemoveCover(url);
    }

    private bool IsUnusedLargeCover(string url) =>
        CoverCache.IsLarge(url) && !_visibleCovers.Contains(url);

    private void RemoveCover(string url)
    {
        _covers[url].Dispose();
        _covers.Remove(url);
        _coverArrivedAt.Remove(url);
        _coverUsage.Remove(url);
    }

    private void RequestCover(string url)
    {
        if (
            _isTestMode
            || string.IsNullOrEmpty(url)
            || _covers.ContainsKey(url)
            || _loadingCovers.Count >= 42
            || _coverRetryAt.GetValueOrDefault(url) > NowMs
            || !_loadingCovers.Add(url)
        )
            return;
        LoadCover(url);
    }

    private async void LoadCover(string url)
    {
        int sessionEpoch = _spotify.SessionEpoch;
        await _coverSlots.WaitAsync();
        try
        {
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                return;
            var bitmap = await Task.Run(() => SpotifyClient.GetCoverAsync(url));
            if (IsDisposed || _spotify.SessionEpoch != sessionEpoch)
            {
                bitmap?.Dispose();
                return;
            }
            if (bitmap == null)
                throw new ArgumentException();
            _covers[url] = bitmap;
            _coverUsage[url] = ++_coverUsageCounter;
            _coverRetryAt.Remove(url);
            // A large cover replaces a small one of the same picture, which needs no fade.
            if (_motion.IsEnabled && !CoverCache.IsLarge(url))
            {
                _coverArrivedAt[url] = NowMs;
                _motion.Animate(CoverFadeMs);
            }
            TrimCovers();
        }
        catch (Exception)
        {
            if (_coverRetryAt.Count > 150)
                _coverRetryAt.Clear();
            _coverRetryAt[url] = NowMs + 30000;
        }
        finally
        {
            _loadingCovers.Remove(url);
            _coverSlots.Release();
            if (!IsDisposed)
            {
                Invalidate();
                _menu?.Invalidate();
            }
        }
    }

    /// <summary>Spotify serves album covers and artist photos in several sizes under related names.</summary>
    internal static string GetLargeCover(string url) =>
        url.Replace("/ab67616d00001e02", "/ab67616d0000b273")
            .Replace("/ab67616d00004851", "/ab67616d0000b273")
            .Replace("/ab67616100005174", "/ab6761610000e5eb")
            .Replace("/ab6761610000f178", "/ab6761610000e5eb");

    private Bitmap FindCover(string url)
    {
        _visibleCovers.Add(url);
        if (!_covers.TryGetValue(url, out var bitmap))
        {
            RequestCover(url);
            return null;
        }
        _coverUsage[url] = ++_coverUsageCounter;
        return bitmap;
    }

    private static Color GetCoverVeil(float opacity) =>
        Color.FromArgb((int)(255 * opacity), ToColor(Shade(0x1b1b1b)));

    private void DrawCover(string url, float x, float y, float size, string icon = Icons.MusicNote)
    {
        if (!string.IsNullOrEmpty(url))
        {
            string largeUrl = GetLargeCover(url);
            bool wantsLarge = largeUrl != url && size * _canvas.Scale > CoverCache.DefaultSide;
            var bitmap = (wantsLarge ? FindCover(largeUrl) : null) ?? FindCover(url);
            if (bitmap != null)
            {
                _canvas.DrawPicture(bitmap, x, y, size, size, GetCoverRadius(size));
                float hidden =
                    1 - _motion.GetProgress(_coverArrivedAt.GetValueOrDefault(url), CoverFadeMs);
                if (hidden > 0)
                    _canvas.FillShape(x, y, size, size, GetCoverVeil(hidden), GetCoverRadius(size));
                return;
            }
        }
        bool isHeart = icon == Icons.HeartFilled;
        _canvas.FillRoundedRect(
            x,
            y,
            size,
            size,
            isHeart ? AccentColor : Shade(0x1b1b1b),
            GetCoverRadius(size)
        );
        _canvas.DrawIcon(
            icon,
            x + size / 2,
            y + size / 2,
            Math.Max(11, size * .3f),
            isHeart ? BackgroundColor : Shade(0x707070)
        );
    }
}
