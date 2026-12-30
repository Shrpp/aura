namespace Aura;

/// <summary>Chosen look. The number is saved in the settings.</summary>
internal enum Theme
{
    Dark,
    Light,
    System,
}

/// <summary>The colours of the interface, dark or light. Aura has one look at a time.</summary>
internal static class Palette
{
    internal static bool IsLight { get; set; }

    internal static int InkColor => IsLight ? 0x111113 : 0xffffff;
    internal static int MutedColor => IsLight ? 0x55555b : 0xb0b0b0;
    internal static int FaintColor => IsLight ? 0x6c6c73 : 0x8a8a8a;
    internal static int BackgroundColor => IsLight ? 0xfafafa : 0x000000;
    internal static int PanelColor => IsLight ? 0xffffff : 0x101010;
    internal static int FieldColor => IsLight ? 0xf0f0f2 : 0x161616;
    internal static int DividerColor => IsLight ? 0xdcdce0 : 0x262626;
    internal static int MenuColor => IsLight ? 0xffffff : 0x191919;
    internal static int ReadyColor => IsLight ? 0x128a5c : 0x82e1b7;
    internal static int WaitingColor => IsLight ? 0xb36b00 : 0xffd27a;

    /// <summary>Text and symbols over a darkened cover, which is the same in both looks.</summary>
    internal const int OnCoverColor = 0xffffff;

    /// <summary>A grey written for the dark look, or its opposite in the light one.</summary>
    internal static int Shade(int grey) => IsLight ? 0xffffff - grey : grey;

    /// <summary>The ink with some transparency, so that what is behind shows through.</summary>
    internal static Color GetClearInk(float opacity) =>
        Color.FromArgb((int)(255 * Math.Clamp(opacity, 0, 1)), ToColor(InkColor));

    /// <summary>Windows keeps its own choice of look for the programs.</summary>
    internal static bool IsWindowsLight()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
        );
        return key?.GetValue("AppsUseLightTheme") is 1;
    }
}
