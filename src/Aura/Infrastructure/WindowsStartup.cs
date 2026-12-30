using Microsoft.Win32;

namespace Aura;

/// <summary>Opens Aura when the user signs in to Windows.</summary>
internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Aura";

    internal static bool IsEnabled
    {
        get
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKey);
            return runKey?.GetValue(ValueName) is string command
                && command.Contains(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static void Set(bool enabled)
    {
        using var runKey = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            runKey.SetValue(ValueName, '"' + Environment.ProcessPath + '"');
        else
            runKey.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
