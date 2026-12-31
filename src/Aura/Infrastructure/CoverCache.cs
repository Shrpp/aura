namespace Aura;

internal static class CoverCache
{
    internal const int DefaultSide = 224;
    private const int LargeSide = 480;
    private const int ArtistPhotoSide = 640;

    private static readonly object WriteLock = new();

    // The on-disk name predates the English rename. Keeping it preserves the existing cache.
    internal static string Folder => Path.Combine(DataFolder, "Portadas");

    internal static Bitmap Decode(byte[] data, int maxSide = DefaultSide)
    {
        using var stream = new MemoryStream(data);
        using var image = Image.FromStream(stream);
        if (image.Width > 4096 || image.Height > 4096)
            throw new ArgumentException();
        // A picture that is not square keeps its proportions.
        float scale = Math.Min(1, (float)maxSide / Math.Min(image.Width, image.Height));
        // GDI+ draws this pixel format fastest.
        var cover = new Bitmap(
            Math.Max(1, (int)(image.Width * scale)),
            Math.Max(1, (int)(image.Height * scale)),
            PixelFormat.Format32bppPArgb
        );
        using var graphics = Graphics.FromImage(cover);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using var edges = new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        graphics.DrawImage(
            image,
            new Rectangle(0, 0, cover.Width, cover.Height),
            0,
            0,
            image.Width,
            image.Height,
            GraphicsUnit.Pixel,
            edges
        );
        return cover;
    }

    /// <summary>Only the largest covers keep more detail, because they use more memory.</summary>
    internal static int GetMaxSide(string url) =>
        IsLargeArtistPhoto(url) ? ArtistPhotoSide
        : IsLarge(url) ? LargeSide
        : DefaultSide;

    internal static bool IsLarge(string url) =>
        url.Contains("/ab67616d0000b273")
        || url.Contains("mosaic.scdn.co/640/")
        || IsLargeArtistPhoto(url);

    private static bool IsLargeArtistPhoto(string url) => url.Contains("/ab6761610000e5eb");

    internal static void Write(string dir, string key, byte[] data, long budget = 24000000)
    {
        lock (WriteLock)
        {
            try
            {
                var folder = Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, HashText(key) + ".cover"), data);
                long size = 0;
                foreach (
                    var f in folder
                        .EnumerateFiles("*.cover")
                        .OrderByDescending(f => f.LastWriteTimeUtc)
                )
                {
                    if (
                        f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7)
                        || (size += f.Length) > budget
                    )
                        f.Delete();
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static void Clear()
    {
        lock (WriteLock)
            if (Directory.Exists(Folder))
                foreach (string file in Directory.GetFiles(Folder, "*.cover"))
                    File.Delete(file);
    }

    internal static Bitmap Read(string dir, string key)
    {
        try
        {
            var file = new FileInfo(Path.Combine(dir, HashText(key) + ".cover"));
            if (
                file.Exists
                && file.Length <= 3000000
                && file.LastWriteTimeUtc >= DateTime.UtcNow.AddDays(-7)
            )
                return Decode(File.ReadAllBytes(file.FullName), GetMaxSide(key));
        }
        catch (Exception) { }
        return null;
    }
}
