namespace Aura;

/// <summary>
/// The corners and surfaces that every page shares. A larger piece has a larger radius, and a
/// piece inside another one has the radius of the outer one minus the space between both.
/// </summary>
internal sealed partial class MainWindow
{
    private const float ControlRadius = 10;
    private const float ToastRadius = 14;
    private const float PanelRadius = 18;

    /// <summary>Space around panels and notices, which float over the page.</summary>
    private const float FloatingMargin = 12;

    /// <summary>How far the highlight of a row goes past its content.</summary>
    private const float RowOverhang = 10;

    private const int RoundCornersAttribute = 33;
    private const int RoundCorners = 2;
    private const int SquareCorners = 1;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr window,
        int attribute,
        ref int value,
        int size
    );

    /// <summary>Windows 11 rounds and shades the window. Windows 10 ignores the request.</summary>
    private static void RoundWindow(IntPtr window, bool isRounded = true)
    {
        int corners = isRounded ? RoundCorners : SquareCorners;
        _ = DwmSetWindowAttribute(window, RoundCornersAttribute, ref corners, sizeof(int));
    }

    private static float GetCoverRadius(float size) => Math.Clamp(size * .08f, 6, 14);

    /// <summary>Light behind a row. It is as round as the buttons.</summary>
    private void DrawRowHighlight(float x, float y, float width, float height, float opacity) =>
        FillGlass(
            x - RowOverhang,
            y + 1,
            width + 2 * RowOverhang,
            height - 2,
            opacity,
            ControlRadius
        );

    private void DrawCoverHighlight(float x, float y, float size, bool isHovered) =>
        FillGlass(x, y, size, size, .1f * GetHoverAmount(isHovered), GetCoverRadius(size));

    /// <summary>One option of Settings, on a surface of its own.</summary>
    private void DrawSettingCard(float x, float width, float height, float hover = 0) =>
        FillGlass(
            x - SettingCardPadding,
            _settingY + 3,
            width + 2 * SettingCardPadding,
            height - 6,
            .055f + .05f * hover,
            ControlRadius + 2
        );

    private const float SettingCardPadding = 18;

    private void DrawOutline(
        float x,
        float y,
        float width,
        float height,
        float opacity,
        float radius
    )
    {
        using var path = CreateRoundedRect(x + .5f, y + .5f, width - 1, height - 1, radius);
        using var pen = new Pen(GetClearInk(opacity));
        _graphics.DrawPath(pen, path);
    }

    /// <summary>Circle of ink that plays a whole list from its cover.</summary>
    private void DrawRoundPlayButton(float x, float y, float size)
    {
        FillRoundedRect(x, y, size, size, InkColor, size / 2);
        DrawPlayPauseIcon(x + size / 2, y + size / 2, false, BackgroundColor, .85f);
    }

    /// <summary>
    /// Scales a picture and cuts its corners. The thin line of ink keeps the edge of a cover
    /// visible when it has the colour of the background.
    /// </summary>
    private static Bitmap CreateRoundedPicture(Bitmap bitmap, int width, int height, float radius)
    {
        using var square = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(square))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            ScalePicture(graphics, bitmap, 0, 0, width, height);
        }
        var rounded = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(rounded))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            // Without this the brush starts half a pixel away and blurs the picture.
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var brush = new TextureBrush(square);
            using var path = CreateRoundedRect(0, 0, width, height, radius);
            graphics.FillPath(brush, path);
            using var edge = CreateRoundedRect(.5f, .5f, width - 1, height - 1, radius - .5f);
            using var pen = new Pen(GetClearInk(.1f));
            graphics.DrawPath(pen, edge);
        }
        return rounded;
    }
}
