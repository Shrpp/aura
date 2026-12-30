namespace Aura;

internal static class AppEnvironment
{
    /// <summary>Private profile folder. Existing installations depend on this name.</summary>
    internal static string DataFolder { get; set; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AuraMusic"
        );

    internal static string FormatClock(int milliseconds) =>
        $"{milliseconds / 60000}:{milliseconds / 1000 % 60:00}";

    internal static string HashText(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    internal static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
