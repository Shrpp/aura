using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>How Aura looks, and its language.</summary>
internal sealed partial class SettingsScreen
{
    private CloudPatch _djClouds;
    private const int MinLightPercent = 40;
    private const int MaxLightPercent = 140;
    private const int LightPercentStep = 5;
    private const int LightPreviewHeight = 92;
    private static readonly int[] InterfaceSizes = [90, 100, 110, 125];

    /// <summary>
    /// The size only changes when the bar is released. Otherwise it would move under the pointer.
    /// </summary>
    private int? _sizePreview;
    private Bitmap _lightPreview;
    private string _lightPreviewRequest = "";

    private void ForgetPreviews()
    {
        _sizePreview = null;
        _sleepPreview = null;
        _lightPreview?.Dispose();
        _lightPreview = null;
        _lightPreviewRequest = "";
    }

    private void DrawAppearanceSettings()
    {
        DrawCards(
            Translate("Theme"),
            3,
            92,
            [Translate("Dark"), Translate("Light"), Translate("Same as Windows")],
            (int)Settings.Theme,
            index => Window.ChangeSetting(() => Settings.Theme = (Theme)index),
            (area, index) => DrawThemePicture(area, (Theme)index)
        );
        DrawGroup(
            Translate("Background"),
            CreateSwitchRow(
                Translate("Cover light"),
                Translate("The background takes the colours of what is playing"),
                Settings.UsesCoverLight,
                value => Settings.UsesCoverLight = value
            ),
            Reveal("light", Settings.UsesCoverLight, CreateLightRow())
        );
        DrawCards(
            Translate("DJ button"),
            2,
            76,
            [Translate("Colours of the cover"), Translate("Photo of the cover")],
            Settings.ShowsCoverOnDj ? 1 : 0,
            index => Window.ChangeSetting(() => Settings.ShowsCoverOnDj = index == 1),
            (area, index) =>
            {
                const float size = 52;
                Window.PlayerBar.DrawDjFace(
                    new(
                        area.X + (area.Width - size) / 2,
                        area.Y + (area.Height - size) / 2 + 4,
                        size,
                        size
                    ),
                    index == 1,
                    _djClouds ??= Window.PlayerBar.CreateDjClouds()
                );
            }
        );
        DrawGroup(
            Translate("Interface"),
            CreateSizeRow(),
            CreateSwitchRow(
                Translate("Animations"),
                Translate("Windows can also turn them off for every app"),
                Settings.UsesAnimations,
                value => Settings.UsesAnimations = value
            )
        );
    }

    /// <summary>A small Aura in its own colours, whatever the current look is.</summary>
    private void DrawThemePicture(RectangleF area, Theme theme)
    {
        const float radius = 10;
        if (theme != Theme.System)
        {
            DrawSmallWindow(area, theme == Theme.Light, radius);
            return;
        }
        DrawSmallWindow(area, false, radius);
        var state = Canvas.Graphics.Save();
        using var half = new GraphicsPath();
        half.AddPolygon([
            new PointF(area.X + area.Width * .62f, area.Y),
            new PointF(area.Right, area.Y),
            new PointF(area.Right, area.Bottom),
            new PointF(area.X + area.Width * .38f, area.Bottom),
        ]);
        Canvas.Graphics.SetClip(half, CombineMode.Intersect);
        DrawSmallWindow(area, true, radius);
        Canvas.Graphics.Restore(state);
    }

    private void DrawSmallWindow(RectangleF area, bool isLight, float radius)
    {
        int back = isLight ? 0xfafafa : 0x000000;
        int ink = isLight ? 0x111113 : 0xffffff;
        int soft = BlendRgb(back, ink, .16f);
        Canvas.FillRoundedRect(area.X, area.Y, area.Width, area.Height, back, radius);
        float left = area.X + 12;
        float width = area.Width - 24;
        Canvas.FillRoundedRect(left, area.Y + 12, width * .42f, 8, ink, 4);
        const float gap = 6;
        float cover = Math.Min((width - 3 * gap) / 4, 34);
        for (int i = 0; i < 4; i++)
            Canvas.FillRoundedRect(left + i * (cover + gap), area.Y + 30, cover, cover, soft, 5);
        Canvas.FillRoundedRect(left, area.Bottom - 14, width, 4, soft, 2);
        Canvas.FillRoundedRect(left, area.Bottom - 14, width * .35f, 4, ink, 2);
        using var edge = CreateRoundedRect(
            area.X + .5f,
            area.Y + .5f,
            area.Width - 1,
            area.Height - 1,
            radius
        );
        using var pen = new Pen(GetClearInk(.14f));
        Canvas.Graphics.DrawPath(pen, edge);
    }

    private Row CreateLightRow()
    {
        int ToPercent(int stop) => MinLightPercent + stop * LightPercentStep;
        int percent = Math.Clamp(Settings.LightPercent, MinLightPercent, MaxLightPercent);
        return CreateSliderRow(
            Translate("Light intensity"),
            "",
            new(
                percent + " %",
                (MaxLightPercent - MinLightPercent) / LightPercentStep,
                (percent - MinLightPercent) / LightPercentStep,
                stop => Settings.LightPercent = ToPercent(stop),
                stop => Window.ChangeSetting(() => Settings.LightPercent = ToPercent(stop))
            ),
            LightPreviewHeight,
            DrawLightPreview
        );
    }

    /// <summary>
    /// The light as it falls on the pages, because the settings do not have it behind.
    /// </summary>
    private void DrawLightPreview(RectangleF area)
    {
        const float radius = 10;
        int width = Canvas.ToPixels(area.Width);
        int height = Canvas.ToPixels(area.Height);
        string url = Player.CurrentTrack?.Cover ?? "";
        var cover = url == "" ? null : Window.CoverStore.Find(url);
        string request =
            $"{(cover == null ? "" : url)} {width}x{height} {Settings.LightPercent} {IsLight}";
        if (request != _lightPreviewRequest)
        {
            _lightPreviewRequest = request;
            _lightPreview?.Dispose();
            using var sample = cover == null ? CreateSampleCover() : null;
            var grid = CoverLight.Sample(cover ?? sample, Settings.LightPercent / 100f);
            _lightPreview = CoverLight.Render(grid, width, height, CoverLight.Shape.Corner);
        }
        Canvas.FillRoundedRect(area.X, area.Y, area.Width, area.Height, BackgroundColor, radius);
        using (var brush = new TextureBrush(_lightPreview, WrapMode.Clamp))
        using (var path = CreateRoundedRect(area.X, area.Y, area.Width, area.Height, radius))
        {
            brush.TranslateTransform(area.X, area.Y);
            brush.ScaleTransform(area.Width / width, area.Height / height);
            Canvas.Graphics.FillPath(brush, path);
        }
        Canvas.DrawOutline(area.X, area.Y, area.Width, area.Height, .14f, radius);
        Canvas.FillRoundedRect(area.X + 16, area.Y + 18, area.Width * .24f, 10, InkColor, 5);
        for (int i = 0; i < 2; i++)
            Canvas.FillGlass(
                area.X + 16,
                area.Y + 44 + i * 16,
                area.Width * (.42f - i * .1f),
                6,
                .2f,
                3
            );
    }

    /// <summary>The colours of Aura, for when nothing plays.</summary>
    private static Bitmap CreateSampleCover()
    {
        var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        using var brush = CreateHaloBrush(new(0, 0, 32, 32));
        graphics.FillRectangle(brush, 0, 0, 32, 32);
        return bitmap;
    }

    private Row CreateSizeRow()
    {
        const float letterRoom = 26;
        int percent = _sizePreview ?? Settings.InterfacePercent;
        return CreateSliderRow(
            Translate("Interface size"),
            Translate("Applied when you release it"),
            new(
                percent + " %",
                InterfaceSizes.Length - 1,
                Math.Max(0, Array.IndexOf(InterfaceSizes, percent)),
                stop => _sizePreview = InterfaceSizes[stop],
                stop =>
                {
                    _sizePreview = null;
                    Window.ChangeSetting(() => Settings.InterfacePercent = InterfaceSizes[stop]);
                }
            ),
            ends: letterRoom,
            drawEnds: middle =>
            {
                Canvas.DrawLabel("A", _left, middle - 15, letterRoom, 30, 14, MutedColor, 1);
                Canvas.DrawLabel(
                    "A",
                    _left + _width - letterRoom,
                    middle - 17,
                    letterRoom,
                    34,
                    23,
                    MutedColor,
                    1,
                    2
                );
            }
        );
    }

    private void DrawLanguageSettings()
    {
        DrawGroup(
            "",
            [
                CreateLanguageRow(
                    Translate("Same as Windows"),
                    AppSettings.SystemLanguage,
                    WindowsLanguageName
                ),
                .. Languages.Select(language =>
                    CreateLanguageRow(language.Name, language.Code, "")
                ),
            ]
        );
    }

    /// <param name="note">What the choice means today, on the right.</param>
    private Row CreateLanguageRow(string name, string code, string note)
    {
        const float height = 56;
        const float flagWidth = 36;
        const float flagHeight = 24;
        const float flagRadius = 5;
        const float markRoom = 34;
        bool isSelected = Settings.Language == code;
        return new(height, y =>
        {
            float x = _left - CardPadding + 4;
            float width = _width + 2 * CardPadding - 8;
            bool isHovered = Widgets.AddHitArea(x, y + 4, width, height - 8, () =>
                Window.ChangeSetting(() => Settings.Language = code)
            );
            float hover = Widgets.GetHoverAmount(isHovered);
            float chosen = Widgets.GlideTo("language/" + code, isSelected ? 1 : 0);
            Canvas.FillGlass(
                x,
                y + 4,
                width,
                height - 8,
                .06f * Math.Max(hover, chosen),
                ControlRadius
            );
            float middle = y + height / 2;
            float top = middle - flagHeight / 2;
            if (code == AppSettings.SystemLanguage)
                Canvas.DrawIcon(Icons.Computer, _left + flagWidth / 2, middle, 20);
            else
            {
                Canvas.DrawPicture(Flags.Get(code), _left, top, flagWidth, flagHeight, flagRadius);
                // The black or the white of a flag would be lost on the background.
                Canvas.DrawOutline(_left, top, flagWidth, flagHeight, .16f, flagRadius);
            }
            float textLeft = _left + flagWidth + 16;
            float room = _left + _width - markRoom - textLeft;
            Canvas.DrawLabel(name, textLeft, y, room, height, 16, InkColor, 1);
            Canvas.DrawLabel(note, textLeft, y, room, height, 14, MutedColor, 0, 2);
            if (chosen > 0)
                Canvas.DrawIcon(
                    Icons.CheckMark,
                    _left + _width - 10,
                    middle,
                    16 * chosen,
                    InkColor
                );
        });
    }
}
