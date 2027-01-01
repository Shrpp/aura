namespace Aura;

/// <summary>The light of the cover behind the pages, and the colour that comes from it.</summary>
internal sealed partial class Backdrop(MainWindow window) : AppScreen(window)
{
    internal const int ColorChangeMs = 700;
    internal int AccentFrom { get; set; } = InkColor;
    internal int AccentTo { get; set; } = InkColor;
    private long _accentChangedAt;
    internal Bitmap Light { get; set; }
    internal Bitmap PreviousLight { get; set; }
    internal long LightChangedAt { get; set; }
    private string _lightSource = "";
    private string _lightRequest = "";
    internal string AccentSource { get; set; } = "";

    /// <summary>Colour of the current cover. The ink until there is one.</summary>
    internal int AccentColor =>
        BlendRgb(AccentFrom, AccentTo, Motion.GetProgress(_accentChangedAt, ColorChangeMs));

    private (int Main, int Second) _coverFrom = (InkColor, InkColor);
    private (int Main, int Second) _coverTo = (InkColor, InkColor);
    private (int Main, int Second) _shownColors = (InkColor, InkColor);
    private long _coverColorsAt;

    /// <summary>The two main colours of the current cover, as they are. The ink without one.</summary>
    internal (int Main, int Second) CoverColors
    {
        get
        {
            var target = Player.CurrentTrack == null ? (InkColor, InkColor) : _coverTo;
            float progress = Motion.GetProgress(_coverColorsAt, ColorChangeMs);
            return _shownColors = Window.SongChange.Blend(
                (
                    BlendRgb(_coverFrom.Main, target.Item1, progress),
                    BlendRgb(_coverFrom.Second, target.Item2, progress)
                )
            );
        }
    }

    private void SetCoverColors((int Main, int Second) colors)
    {
        if (colors == _coverTo)
            return;
        // The song already changed, so only what was seen last has the part of the next cover.
        _coverFrom = _shownColors;
        _coverTo = colors;
        _coverColorsAt = NowMs;
        Motion.Animate(ColorChangeMs);
    }

    /// <summary>A very dark colour would be lost on the bar.</summary>
    private static int GetVisible(int color)
    {
        float white = 0;
        while (GetLuminance(BlendRgb(color, 0xffffff, white)) < .1)
            white += .04f;
        return BlendRgb(color, 0xffffff, white);
    }

    private void SetAccent(int color)
    {
        if (color == AccentTo)
            return;
        AccentFrom = AccentColor;
        AccentTo = color;
        _accentChangedAt = NowMs;
        Motion.Animate(ColorChangeMs);
    }

    /// <summary>Brings a colour closer to the ink until it reads well. Greys become ink.</summary>
    internal static int GetReadableAccent(int color)
    {
        int highest = Math.Max(color >> 16 & 255, Math.Max(color >> 8 & 255, color & 255));
        int lowest = Math.Min(color >> 16 & 255, Math.Min(color >> 8 & 255, color & 255));
        if (highest - lowest < 24)
            return InkColor;
        bool IsReadable(int candidate) =>
            IsLight ? GetLuminance(candidate) <= .15 : GetLuminance(candidate) >= .42;
        float ink = 0;
        while (!IsReadable(BlendRgb(color, InkColor, ink)) && ink < 1)
            ink += .04f;
        return BlendRgb(color, InkColor, ink);
    }

    /// <summary>Relative luminance from zero to one, as defined by WCAG.</summary>
    internal static double GetLuminance(int color)
    {
        static double Linear(int channel)
        {
            double value = channel / 255.0;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(color >> 16 & 255)
            + .7152 * Linear(color >> 8 & 255)
            + .0722 * Linear(color & 255);
    }

    internal void Draw()
    {
        string source =
            Window.Page == Page.Artist && Window.ArtistScreen.PortraitUrl != ""
                ? Window.ArtistScreen.PortraitUrl
            : Window.Page is Page.Playlist or Page.Album
            && !string.IsNullOrEmpty(Window.CurrentItem?.Cover)
                ? Window.CurrentItem.Cover
            : Player.CurrentTrack?.Cover ?? "";
        if (
            Player.CurrentTrack != null
            && Window.CoverStore.Pictures.TryGetValue(Player.CurrentTrack.Cover, out var playing)
        )
            SetAccentFromCover(Player.CurrentTrack.Cover, playing);
        else if (Player.CurrentTrack == null)
        {
            // The same cover can come back, and its colour with it.
            AccentSource = "";
            SetAccent(InkColor);
        }
        if (source == "" || !Settings.UsesCoverLight)
        {
            ReplaceLight(null, "");
            return;
        }
        if (
            Window.Page
            is Page.Settings
                or Page.LocalAudio
                or Page.StreamCounts
                or Page.Report
                or Page.Devices
        )
            return;
        if (HasClouds)
        {
            ReplaceLight(null, "");
            DrawClouds();
            return;
        }
        ReleaseClouds();
        var shape =
            Window.Page == Page.NowPlaying ? CoverLight.Shape.Full : CoverLight.Shape.Corner;
        int width = Window.ClientSize.Width;
        int height = Canvas.ToPixels(
            shape == CoverLight.Shape.Full
                ? Window.WindowHeight
                : Math.Min(560, Window.WindowHeight * .72f)
        );
        string request = $"{source} {shape} {width}x{height} {Settings.LightPercent}";
        if (request != _lightRequest)
        {
            Window.CoverStore.Request(source);
            Window.CoverStore.VisibleCovers.Add(source);
            if (Window.CoverStore.Pictures.TryGetValue(source, out var cover))
                RenderLight(request, source + shape, cover, width, height, shape);
        }
        float progress = Motion.GetProgress(LightChangedAt, ColorChangeMs);
        if (PreviousLight != null && progress < 1)
            DrawLightLayer(PreviousLight, PreviousLight.Size == Light?.Size ? 1 : 1 - progress);
        else if (PreviousLight != null)
        {
            PreviousLight.Dispose();
            PreviousLight = null;
        }
        if (Light != null)
            DrawLightLayer(Light, progress);
    }

    private void SetAccentFromCover(string url, Bitmap cover)
    {
        if (AccentSource == url)
            return;
        AccentSource = url;
        var (main, _) = ArtistScreen.ExtractPalette(cover);
        SetAccent(GetReadableAccent(main));
        SetCoverColors(ReadCoverColors(cover));
    }

    internal static (int Main, int Second) ReadCoverColors(Bitmap cover)
    {
        var (main, second) = ArtistScreen.ExtractPalette(cover);
        return (GetVisible(main), GetVisible(second));
    }

    private async void RenderLight(
        string request,
        string source,
        Bitmap cover,
        int width,
        int height,
        CoverLight.Shape shape
    )
    {
        _lightRequest = request;
        var grid = CoverLight.Sample(cover, Settings.LightPercent / 100f);
        var light = IsTestMode
            ? CoverLight.Render(grid, width, height, shape)
            : await Task.Run(() => CoverLight.Render(grid, width, height, shape));
        if (IsDisposed || _lightRequest != request)
        {
            light.Dispose();
            return;
        }
        ReplaceLight(light, source);
        _lightRequest = request;
        Invalidate();
    }

    internal void ReplaceLight(Bitmap light, string source)
    {
        _lightRequest = "";
        if (light == null && Light == null)
            return;
        PreviousLight?.Dispose();
        PreviousLight = Light;
        // A new window size keeps the same colours, so it needs no transition.
        if (source != _lightSource)
        {
            LightChangedAt = NowMs;
            Motion.Animate(ColorChangeMs);
        }
        else if (PreviousLight != null)
        {
            PreviousLight.Dispose();
            PreviousLight = null;
        }
        Light = light;
        _lightSource = source;
    }

    private void DrawLightLayer(Bitmap light, float opacity)
    {
        var state = Canvas.Graphics.Save();
        Canvas.Graphics.ResetTransform();
        Canvas.Graphics.InterpolationMode = InterpolationMode.Bilinear;
        var target = new Rectangle(
            0,
            0,
            Window.ClientSize.Width,
            light.Height * Window.ClientSize.Width / light.Width
        );
        if (opacity >= .999f && light.Width == target.Width)
        {
            // The light has no transparent pixels, so copying it is enough.
            Canvas.Graphics.CompositingMode = CompositingMode.SourceCopy;
            // Soft edges would leave a transparent line around it.
            Canvas.Graphics.SmoothingMode = SmoothingMode.None;
            Canvas.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            Canvas.Graphics.DrawImageUnscaled(light, 0, 0);
        }
        else
        {
            using var alpha = new ImageAttributes();
            alpha.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
            Canvas.Graphics.DrawImage(
                light,
                target,
                0,
                0,
                light.Width,
                light.Height,
                GraphicsUnit.Pixel,
                alpha
            );
        }
        Canvas.Graphics.Restore(state);
    }
}
