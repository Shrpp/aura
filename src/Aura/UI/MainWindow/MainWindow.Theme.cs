namespace Aura;

internal sealed partial class MainWindow
{
    private const int ColorChangeMs = 700;

    private int _accentFrom = InkColor;
    private int _accentTo = InkColor;
    private long _accentChangedAt;
    private Bitmap _light;
    private Bitmap _previousLight;
    private long _lightChangedAt;
    private string _lightSource = "";
    private string _lightRequest = "";
    private string _accentSource = "";

    /// <summary>The covers keep their colours, and everything around them changes.</summary>
    private void ApplyTheme()
    {
        bool isLight = _settings.Theme switch
        {
            Theme.Light => true,
            Theme.System => IsWindowsLight(),
            _ => false,
        };
        if (isLight == IsLight && BackColor == ToColor(BackgroundColor))
            return;
        StartCrossfade();
        IsLight = isLight;
        BackColor = ToColor(BackgroundColor);
        foreach (var field in new[] { _inputBox, _receiverKeyBox, _streamKeyBox, _reportBox })
        {
            field.BackColor = ToColor(FieldColor);
            field.ForeColor = ToColor(InkColor);
        }
        // Each saved picture has a thin edge of the ink.
        _canvas.ReleasePictures();
        _accentFrom = _accentTo = InkColor;
        _accentSource = "";
        ReplaceLight(null, "");
        Invalidate();
    }

    /// <summary>Colour of the current cover. The ink until there is one.</summary>
    private int AccentColor =>
        BlendRgb(_accentFrom, _accentTo, _motion.GetProgress(_accentChangedAt, ColorChangeMs));

    private void SetAccent(int color)
    {
        if (color == _accentTo)
            return;
        _accentFrom = AccentColor;
        _accentTo = color;
        _accentChangedAt = NowMs;
        _motion.Animate(ColorChangeMs);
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
    private static double GetLuminance(int color)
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

    private void DrawLight()
    {
        string source =
            _page == Page.Artist && _artistPortraitUrl != "" ? _artistPortraitUrl
            : _page is Page.Playlist or Page.Album && !string.IsNullOrEmpty(_currentItem?.Cover)
                ? _currentItem.Cover
            : _currentTrack?.Cover ?? "";
        if (_currentTrack != null && _covers.TryGetValue(_currentTrack.Cover, out var playing))
            SetAccentFromCover(_currentTrack.Cover, playing);
        else if (_currentTrack == null)
            SetAccent(InkColor);
        if (source == "" || !_settings.UsesCoverLight)
        {
            ReplaceLight(null, "");
            return;
        }
        if (
            _page
            is Page.Settings
                or Page.LocalAudio
                or Page.StreamCounts
                or Page.Report
                or Page.Devices
        )
            return;
        var shape = _page == Page.NowPlaying ? CoverLight.Shape.Full : CoverLight.Shape.Corner;
        int width = ClientSize.Width;
        int height = _canvas.ToPixels(
            shape == CoverLight.Shape.Full ? _windowHeight : Math.Min(560, _windowHeight * .72f)
        );
        string request = $"{source} {shape} {width}x{height} {_settings.LightPercent}";
        if (request != _lightRequest)
        {
            RequestCover(source);
            _visibleCovers.Add(source);
            if (_covers.TryGetValue(source, out var cover))
                RenderLight(request, source + shape, cover, width, height, shape);
        }
        float progress = _motion.GetProgress(_lightChangedAt, ColorChangeMs);
        if (_previousLight != null && progress < 1)
            DrawLightLayer(_previousLight, _previousLight.Size == _light?.Size ? 1 : 1 - progress);
        else if (_previousLight != null)
        {
            _previousLight.Dispose();
            _previousLight = null;
        }
        if (_light != null)
            DrawLightLayer(_light, progress);
    }

    private void SetAccentFromCover(string url, Bitmap cover)
    {
        if (_accentSource == url)
            return;
        _accentSource = url;
        SetAccent(GetReadableAccent(ExtractPalette(cover).main));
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
        var grid = CoverLight.Sample(cover, _settings.LightPercent / 100f);
        var light = _isTestMode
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

    private void ReplaceLight(Bitmap light, string source)
    {
        _lightRequest = "";
        if (light == null && _light == null)
            return;
        _previousLight?.Dispose();
        _previousLight = _light;
        // A new window size keeps the same colours, so it needs no transition.
        if (source != _lightSource)
        {
            _lightChangedAt = NowMs;
            _motion.Animate(ColorChangeMs);
        }
        else if (_previousLight != null)
        {
            _previousLight.Dispose();
            _previousLight = null;
        }
        _light = light;
        _lightSource = source;
    }

    private void DrawLightLayer(Bitmap light, float opacity)
    {
        var state = _canvas.Graphics.Save();
        _canvas.Graphics.ResetTransform();
        _canvas.Graphics.InterpolationMode = InterpolationMode.Bilinear;
        var target = new Rectangle(
            0,
            0,
            ClientSize.Width,
            light.Height * ClientSize.Width / light.Width
        );
        if (opacity >= .999f && light.Width == target.Width)
        {
            // The light has no transparent pixels, so copying it is enough.
            _canvas.Graphics.CompositingMode = CompositingMode.SourceCopy;
            // Soft edges would leave a transparent line around it.
            _canvas.Graphics.SmoothingMode = SmoothingMode.None;
            _canvas.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            _canvas.Graphics.DrawImageUnscaled(light, 0, 0);
        }
        else
        {
            using var alpha = new ImageAttributes();
            alpha.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
            _canvas.Graphics.DrawImage(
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
        _canvas.Graphics.Restore(state);
    }
}
