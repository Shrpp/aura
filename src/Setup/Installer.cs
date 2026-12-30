using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace Aura;

/// <summary>
/// Copies Aura and its own .NET into the folder of the user, without administrator rights.
/// </summary>
internal static class Installer
{
    private const string FilesName = "files.zip";
    private const string AppFolder = "app";
    private const string RuntimeFolder = "dotnet";
    private const string UninstallerName = "Uninstall.exe";
    private const string ShortcutName = "Aura.lnk";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ProgramsKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Aura";
    private const int MaxExitWaitMs = 20000;

    // An update waits in "app-update", and the version it replaces stays in "app-previous".
    private static readonly string[] Folders =
    [
        AppFolder,
        AppFolder + "-update",
        AppFolder + "-previous",
        RuntimeFolder,
        "licenses",
    ];

    private static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs",
        "Aura"
    );

    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AuraMusic"
    );

    private static string AppFile => Path.Combine(Root, AppFolder, "Aura.exe");

    private static IEnumerable<string> Shortcuts =>
        new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory }
            .Select(Environment.GetFolderPath)
            .Where(folder => folder != "")
            .Select(folder => Path.Combine(folder, ShortcutName));

    internal static bool HasFiles =>
        Assembly.GetExecutingAssembly().GetManifestResourceInfo(FilesName) != null;

    internal static bool IsInside(string file) =>
        Path.GetFullPath(file).StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Failures that the user can solve, such as a full disk or a file in use.</summary>
    internal static bool IsExpected(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or COMException or InvalidDataException;

    internal static void OpenAura() =>
        Process.Start(new ProcessStartInfo(AppFile) { UseShellExecute = false })?.Dispose();

    /// <param name="report">Receives the part that is done, from 0 to 1.</param>
    internal static void Install(Action<float> report)
    {
        CloseAura();
        // Pieces of two versions of .NET must not mix.
        DeleteFolder(Path.Combine(Root, RuntimeFolder));
        long size = CopyFiles(report);
        foreach (string shortcut in Shortcuts)
            Shortcut.Create(shortcut, AppFile);
        using var program = Registry.CurrentUser.CreateSubKey(ProgramsKey);
        program.SetValue("DisplayName", "Aura");
        program.SetValue("Publisher", "Shrpp");
        program.SetValue("DisplayIcon", AppFile);
        program.SetValue("InstallLocation", Root);
        program.SetValue("UninstallString", $"\"{Path.Combine(Root, UninstallerName)}\"");
        program.SetValue(
            "QuietUninstallString",
            $"\"{Path.Combine(Root, UninstallerName)}\" --quiet"
        );
        program.SetValue("EstimatedSize", (int)(size / 1024));
        program.SetValue("NoModify", 1);
        program.SetValue("NoRepair", 1);
    }

    private static long CopyFiles(Action<float> report)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(FilesName);
        using var archive = new ZipArchive(stream);
        long total = archive.Entries.Sum(entry => entry.Length);
        long copied = 0;
        foreach (var entry in archive.Entries)
        {
            string file = Path.Combine(Root, entry.FullName.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            Retry(() => entry.ExtractToFile(file, overwrite: true));
            copied += entry.Length;
            report((float)copied / total);
        }
        return total;
    }

    /// <param name="deletesData">Also the session, the settings and the link with Soloist.</param>
    internal static void Uninstall(bool deletesData)
    {
        CloseAura();
        foreach (string folder in Folders)
            DeleteFolder(Path.Combine(Root, folder));
        Retry(() => File.Delete(Path.Combine(Root, UninstallerName)));
        // Anything else in the folder belongs to the user.
        if (Directory.Exists(Root) && !Directory.EnumerateFileSystemEntries(Root).Any())
            Directory.Delete(Root);
        foreach (string shortcut in Shortcuts)
            File.Delete(shortcut);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true))
            if (run?.GetValue("Aura") is string command && IsInside(command.Trim('"')))
                run.DeleteValue("Aura");
        if (deletesData)
            DeleteFolder(DataFolder);
        // Last, so that a failure can be tried again from Windows.
        Registry.CurrentUser.DeleteSubKeyTree(ProgramsKey, throwOnMissingSubKey: false);
    }

    /// <summary>Only the installed copy. Another one in a different folder can stay open.</summary>
    private static void CloseAura()
    {
        foreach (var process in Process.GetProcessesByName("Aura"))
            using (process)
            {
                if (!IsInstalledCopy(process))
                    continue;
                RunningCopy.Notify(asksToExit: true);
                if (!process.WaitForExit(MaxExitWaitMs))
                    throw new IOException();
            }
    }

    private static bool IsInstalledCopy(Process process)
    {
        try
        {
            return IsInside(process.MainModule.FileName);
        }
        catch (Exception ex)
            when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // It belongs to another user, or it has just closed.
            return false;
        }
    }

    private static void DeleteFolder(string folder) =>
        Retry(() =>
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        });

    /// <summary>Windows can hold a file for a moment after its program closes.</summary>
    private static void Retry(Action action)
    {
        const int attempts = 10;
        for (int attempt = 1; ; attempt++)
            try
            {
                action();
                return;
            }
            catch (Exception ex)
                when (attempt < attempts && ex is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(300);
            }
    }
}
