namespace Aura;

/// <summary>Keeps the pictures of the covers and draws them.</summary>
internal sealed partial class CoverStore(MainWindow window) : AppScreen(window)
{
    /// <summary>Marks a picture of the user that has no address in Spotify yet.</summary>
    internal const string LocalPrefix = "local:";
    private const string MosaicAddress = "https://mosaic.scdn.co/";
    internal const int MaxCoversInMemory = 40;
    internal HashSet<string> VisibleCovers { get; } = [];
    private readonly HashSet<string> _loadingCovers = [];
    internal Dictionary<string, long> CoverUsage { get; } = [];
    internal Dictionary<string, long> CoverRetryAt { get; } = [];
    private long _coverUsageCounter;
    private const int CoverFadeMs = 240;
    private readonly Dictionary<string, long> _coverArrivedAt = [];
    internal Dictionary<string, Bitmap> Pictures { get; } = new();
    private readonly SemaphoreSlim _coverSlots = new(6);

    internal void Trim()
    {
        foreach (string url in Pictures.Keys.Where(IsUnusedLargeCover).ToArray())
            Remove(url);
        if (Pictures.Count <= MaxCoversInMemory)
            return;
        var victims = Pictures
            .Keys.Where(url =>
                url != Player.CurrentTrack?.Cover
                && !VisibleCovers.Contains(url)
                && !url.StartsWith(LocalPrefix)
            )
            .OrderBy(url => CoverUsage.GetValueOrDefault(url))
            .Take(Pictures.Count - MaxCoversInMemory)
            .ToArray();
        foreach (var url in victims)
            Remove(url);
    }

    private bool IsUnusedLargeCover(string url) =>
        CoverCache.IsLarge(url) && !VisibleCovers.Contains(url);

    internal void Remove(string url)
    {
        Pictures[url].Dispose();
        Pictures.Remove(url);
        _coverArrivedAt.Remove(url);
        CoverUsage.Remove(url);
    }

    /// <summary>The same picture has another address now.</summary>
    internal void Rename(string url, string newUrl)
    {
        if (!Pictures.Remove(url, out var picture))
            return;
        CoverUsage.Remove(url);
        if (Pictures.ContainsKey(newUrl))
            Remove(newUrl);
        Pictures[newUrl] = picture;
        CoverUsage[newUrl] = ++_coverUsageCounter;
    }

    internal void Request(string url)
    {
        if (
            IsTestMode
            || string.IsNullOrEmpty(url)
            || Pictures.ContainsKey(url)
            || _loadingCovers.Count >= 42
            || CoverRetryAt.GetValueOrDefault(url) > NowMs
            || !_loadingCovers.Add(url)
        )
            return;
        LoadCover(url);
    }

    private async void LoadCover(string url)
    {
        int sessionEpoch = Spotify.SessionEpoch;
        await _coverSlots.WaitAsync();
        try
        {
            if (IsDisposed || sessionEpoch != Spotify.SessionEpoch)
                return;
            var bitmap = await Task.Run(() => SpotifyClient.GetCoverAsync(url));
            if (IsDisposed || Spotify.SessionEpoch != sessionEpoch)
            {
                bitmap?.Dispose();
                return;
            }
            if (bitmap == null)
                throw new ArgumentException();
            Pictures[url] = bitmap;
            CoverUsage[url] = ++_coverUsageCounter;
            CoverRetryAt.Remove(url);
            // A large cover replaces a small one of the same picture, which needs no fade.
            if (Motion.IsEnabled && !CoverCache.IsLarge(url))
            {
                _coverArrivedAt[url] = NowMs;
                Motion.Animate(CoverFadeMs);
            }
            Trim();
        }
        catch (Exception)
        {
            if (CoverRetryAt.Count > 150)
                CoverRetryAt.Clear();
            CoverRetryAt[url] = NowMs + 30000;
        }
        finally
        {
            _loadingCovers.Remove(url);
            _coverSlots.Release();
            if (!IsDisposed)
            {
                Invalidate();
                Window.OpenMenu?.Invalidate();
                Window.GlobalPalette?.Invalidate();
            }
        }
    }

    /// <summary>
    /// Spotify serves album covers and artist photos in several sizes under related names.
    /// </summary>
    internal static string GetLargeCover(string url) =>
        // The mosaic of four albums names them all, and only its size changes.
        url.StartsWith(MosaicAddress + "300/")
            ? url.Replace(MosaicAddress + "300/", MosaicAddress + "640/")
                .Replace("ab67616d00001e02", "ab67616d0000b273")
        : url.StartsWith(MosaicAddress) ? url
        : url.Replace("/ab67616d00001e02", "/ab67616d0000b273")
            .Replace("/ab67616d00004851", "/ab67616d0000b273")
            .Replace("/ab67616100005174", "/ab6761610000e5eb")
            .Replace("/ab6761610000f178", "/ab6761610000e5eb");

    internal Bitmap Find(string url)
    {
        VisibleCovers.Add(url);
        if (!Pictures.TryGetValue(url, out var bitmap))
        {
            Request(url);
            return null;
        }
        CoverUsage[url] = ++_coverUsageCounter;
        return bitmap;
    }

    private static Color GetCoverVeil(float opacity) =>
        Color.FromArgb((int)(255 * opacity), ToColor(Shade(0x1b1b1b)));

    /// <param name="canvas">Another window that shows the cover, or null for the main one.</param>
    internal void Draw(
        string url,
        float x,
        float y,
        float size,
        string icon = Icons.MusicNote,
        Canvas canvas = null
    )
    {
        // Only the main window draws the frames of an animation.
        bool canFade = canvas == null || canvas == Canvas;
        canvas ??= Canvas;
        if (!string.IsNullOrEmpty(url))
        {
            string largeUrl = GetLargeCover(url);
            bool wantsLarge = largeUrl != url && size * canvas.Scale > CoverCache.DefaultSide;
            var bitmap = (wantsLarge ? Find(largeUrl) : null) ?? Find(url);
            if (bitmap != null)
            {
                canvas.DrawPicture(bitmap, x, y, size, size, GetCoverRadius(size));
                float hidden =
                    1 - Motion.GetProgress(_coverArrivedAt.GetValueOrDefault(url), CoverFadeMs);
                if (hidden > 0 && canFade)
                    canvas.FillShape(x, y, size, size, GetCoverVeil(hidden), GetCoverRadius(size));
                return;
            }
        }
        bool isHeart = icon == Icons.HeartFilled;
        canvas.FillRoundedRect(
            x,
            y,
            size,
            size,
            isHeart ? Window.Backdrop.AccentColor : Shade(0x1b1b1b),
            GetCoverRadius(size)
        );
        canvas.DrawIcon(
            icon,
            x + size / 2,
            y + size / 2,
            Math.Max(11, size * .3f),
            isHeart ? BackgroundColor : Shade(0x707070)
        );
    }
}
