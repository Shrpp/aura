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

    /// <summary>Errors, and buttons that delete. White text can be read on it in both looks.</summary>
    internal const int DangerColor = 0xd93a2b;

    /// <summary>Text and symbols over a darkened cover, which is the same in both looks.</summary>
    internal const int OnCoverColor = 0xffffff;

    /// <summary>A grey written for the dark look, or its opposite in the light one.</summary>
    internal static int Shade(int grey) => IsLight ? 0xffffff - grey : grey;

    /// <summary>The ink with some transparency, so that what is behind shows through.</summary>
    internal static Color GetClearInk(float opacity) =>
        Color.FromArgb((int)(255 * Math.Clamp(opacity, 0, 1)), ToColor(InkColor));

    /// <summary>Windows keeps one choice of look for the programs and another for its taskbar.</summary>
    internal static bool IsWindowsLight(bool isTaskbar = false)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
        );
        return key?.GetValue(isTaskbar ? "SystemUsesLightTheme" : "AppsUseLightTheme") is 1;
    }

    /// <param name="amount">0 gives the first colour and 1 the second one.</param>
    internal static int BlendRgb(int from, int to, float amount)
    {
        int BlendChannel(int shift)
        {
            int start = from >> shift & 255;
            int end = to >> shift & 255;
            return (int)Math.Round(start + (end - start) * Math.Clamp(amount, 0, 1)) << shift;
        }
        return BlendChannel(0) | BlendChannel(8) | BlendChannel(16);
    }
}
