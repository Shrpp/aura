namespace Aura;

/// <summary>Splits the time of one frame of the lyrics page, with the buffer of a real window.</summary>
internal sealed partial class MainWindow
{
    internal static void MeasurePaintParts()
    {
        const int frames = 150;
        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        DemoCovers.AddTo(window.CoverStore.Pictures);
        window.FillWithDemoMusic();
        window.NowPlayingScreen.SongLyrics.Current = LyricsFile.Parse(TimedLyricsFile);
        window.Page = Page.NowPlaying;
        window.Canvas.Scale = 1.5f;
        window.ClientSize = new(1755, 1137);
        window.Show();
        using var target = window.CreateGraphics();
        using var buffer = BufferedGraphicsManager.Current.Allocate(target, window.ClientRectangle);
        var canvas = window.Canvas;

        void Measure(string name, Action action)
        {
            for (int i = 0; i < 5; i++)
                action();
            var times = new double[frames];
            for (int i = 0; i < frames; i++)
            {
                long start = Stopwatch.GetTimestamp();
                action();
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(times);
            Console.WriteLine($"{name, -28} {times[frames / 2]:0.00} ms");
        }

        void Whole()
        {
            var state = buffer.Graphics.Save();
            window.DrawWindow(buffer.Graphics);
            buffer.Graphics.Restore(state);
        }

        Measure("whole window", Whole);
        Measure("copy to the screen", () => buffer.Render(target));
        void Part(string name, Action draw) =>
            Measure(name, () => canvas.DrawOn(buffer.Graphics, draw));
        Part("clear", () => canvas.Graphics.Clear(Color.Black));
        window.Backdrop.ReleaseClouds();
        Part("backdrop", window.Backdrop.Draw);
        using var clouds = new Clouds(30, 2.6f);
        Measure("  clouds alone", () =>
        {
            clouds.Compute(1755, 1137, 3, Clouds.RestColors);
            clouds.Draw(buffer.Graphics);
        });
        Part("page", window.DrawPage);
        Part("top bar", window.TopBar.Draw);
        Part("player bar", window.PlayerBar.Draw);
        foreach (int side in new[] { 54, 507 })
        {
            using var patch = new Clouds(44, 2.3f);
            Measure($"patch {side}: clouds", () => patch.Render(side, side, 3, Clouds.RestColors));
            void Fill(Graphics graphics)
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var brush = new TextureBrush(patch.Picture, WrapMode.TileFlipXY);
                using var path = CreateRoundedRect(0, 0, side, side, 20);
                graphics.FillPath(brush, path);
            }
            Measure($"patch {side}: fill on screen", () =>
            {
                using var screen = window.CreateGraphics();
                Fill(screen);
            });
            Measure($"patch {side}: copy on screen", () =>
            {
                using var screen = window.CreateGraphics();
                screen.CompositingMode = CompositingMode.SourceCopy;
                screen.InterpolationMode = InterpolationMode.NearestNeighbor;
                screen.DrawImageUnscaled(patch.Picture, 0, 0);
            });
            Measure($"patch {side}: PixelCopy", () =>
            {
                using var screen = window.CreateGraphics();
                using var path = CreateRoundedRect(0, 0, side, side, 20);
                PixelCopy.Show(screen, patch.Picture, 0, 0, path);
            });
            Measure($"patch {side}: heart", () =>
            {
                using var graphics = Graphics.FromImage(patch.Picture);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                LikedCover.DrawHeart(graphics, side);
            });
        }
        window.Close();
    }
}
