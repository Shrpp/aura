using System.Drawing.Text;
using System.Reflection;

namespace Aura;

/// <summary>Schibsted Grotesk, embedded in the app so that it needs no installation.</summary>
internal static class Typeface
{
    // A collection that is collected as garbage would take its fonts with it.
    private static readonly List<PrivateFontCollection> Collections = [];

    internal static FontFamily Regular { get; } = Load("Regular");
    internal static FontFamily SemiBold { get; } = Load("SemiBold");
    internal static FontFamily Bold { get; } = Load("Bold");

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(
        IntPtr font,
        int size,
        IntPtr reserved,
        out int installed
    );

    /// <summary>
    /// Each weight has its own collection. Together, GDI+ draws the regular one instead of the bold.
    /// </summary>
    private static FontFamily Load(string weight)
    {
        using var stream = Assembly
            .GetExecutingAssembly()
            .GetManifestResourceStream("SchibstedGrotesk-" + weight + ".ttf");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        // GDI+ needs this memory for as long as the fonts exist, so it is never released.
        IntPtr memory = Marshal.AllocCoTaskMem(data.Length);
        Marshal.Copy(data, 0, memory, data.Length);
        var fonts = new PrivateFontCollection();
        Collections.Add(fonts);
        fonts.AddMemoryFont(memory, data.Length);
        // Text boxes are drawn by Windows, which keeps its own list of fonts.
        AddFontMemResourceEx(memory, data.Length, IntPtr.Zero, out _);
        return fonts.Families[0];
    }
}
