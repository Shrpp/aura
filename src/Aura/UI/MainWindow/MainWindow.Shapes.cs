namespace Aura;

/// <summary>Surfaces of the pages, and the corners of the window itself.</summary>
internal sealed partial class MainWindow
{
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

    /// <summary>Light behind a row. It is as round as the buttons.</summary>
    private void DrawRowHighlight(float x, float y, float width, float height, float opacity) =>
        _canvas.FillGlass(
            x - RowOverhang,
            y + 1,
            width + 2 * RowOverhang,
            height - 2,
            opacity,
            ControlRadius
        );

    private void DrawCoverHighlight(float x, float y, float size, bool isHovered) =>
        _canvas.FillGlass(
            x,
            y,
            size,
            size,
            .1f * _widgets.GetHoverAmount(isHovered),
            GetCoverRadius(size)
        );

    /// <summary>One option of Settings, on a surface of its own.</summary>
    private void DrawSettingCard(float x, float width, float height, float hover = 0) =>
        _canvas.FillGlass(
            x - SettingCardPadding,
            _settingY + 3,
            width + 2 * SettingCardPadding,
            height - 6,
            .055f + .05f * hover,
            ControlRadius + 2
        );

    private const float SettingCardPadding = 18;
}
