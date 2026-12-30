namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>The kept drawings must look like the ones drawn from scratch.</summary>
    private static void TestRasters(Action<bool, string> check)
    {
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.ClientSize = new(1170, 758);
        window.FillWithDemoMusic();
        foreach (float scale in new[] { 1f, 1.25f })
        {
            window.Canvas.Scale = scale;
            window.Canvas.Release();
            using var fresh = DrawToBitmap(window);
            DrawToBitmap(window).Dispose();
            using var kept = DrawToBitmap(window);
            check(
                window.Canvas.KeptBytes.Texts > 0
                    && window.Canvas.KeptBytes.Pictures > 0
                    && GetMeanDifference(fresh, kept) < .35,
                $"kept texts and covers look the same at {scale * 100:0} %"
            );
        }

        using var white = new Bitmap(640, 640);
        using (var graphics = Graphics.FromImage(white))
            graphics.Clear(Color.White);
        using var photo = ArtistPhoto.Render(white, 570, 334);
        check(
            photo.GetPixel(0, 130).A == 0
                && photo.GetPixel(500, 333).A < 4
                && photo.GetPixel(500, 30).A < 90
                && photo.GetPixel(500, 140).A > 240,
            "a white artist photo fades out under the name, the songs and the top bar"
        );

        var cache = new RasterCache<int>(4 * 100 * 10);
        bool isFirstTime = !cache.IsRepeated(1) && cache.IsRepeated(1);
        for (int i = 0; i < 200; i++)
        {
            cache.Add(i, new(new Bitmap(10, 10)));
            cache.Find(0);
        }
        check(
            isFirstTime
                && cache.Find(0) != null
                && cache.Find(100) == null
                && cache.Bytes <= 2 * 4 * 100 * 10,
            "the drawings in use stay and memory has a limit"
        );
        cache.Clear();

        window.CoverStore.Pictures["unused"] = new Bitmap(224, 224);
        window.CoverStore.VisibleCovers.Add(window.Player.CurrentTrack.Cover);
        window.ReleaseDrawings();
        check(
            !window.CoverStore.Pictures.ContainsKey("unused")
                && window.CoverStore.Pictures.ContainsKey(window.Player.CurrentTrack.Cover)
                && window.Canvas.KeptBytes.Texts == 0,
            "minimizing releases what is not on screen"
        );
        DrawToBitmap(window).Dispose();
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }

    private static Bitmap DrawToBitmap(MainWindow window)
    {
        var image = new Bitmap(1170, 758, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(image);
        window.DrawWindow(graphics);
        return image;
    }

    private static double GetMeanDifference(Bitmap first, Bitmap second)
    {
        double sum = 0;
        int count = 0;
        for (int y = 0; y < first.Height; y += 2)
        for (int x = 0; x < first.Width; x++)
        {
            var a = first.GetPixel(x, y);
            var b = second.GetPixel(x, y);
            sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
            count += 3;
        }
        return sum / count;
    }
}
