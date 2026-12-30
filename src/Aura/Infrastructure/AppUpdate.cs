using System.Reflection;

namespace Aura;

/// <summary>
/// Installs a version that waits in a folder next to the installed one, for example
/// "Aura-update" next to "Aura". The build leaves it there, or <see cref="UpdateFeed"/> does.
/// </summary>
internal static class AppUpdate
{
    internal const string InstallArgument = "--install";
    internal const string PlayArgument = "--play";

    private const string UpdateSuffix = "-update";
    private const string PreviousSuffix = "-previous";
    private const string AppName = "Aura.exe";
    private const int MaxExitWaitMs = 20000;

    private static readonly string[] AppFiles =
    [
        AppName,
        "Aura.dll",
        "Aura.deps.json",
        "Aura.runtimeconfig.json",
        "AuraEngine.dll",
    ];

    private static string AppFolder => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    internal static string UpdateFolder => AppFolder + UpdateSuffix;

    internal static Version Current => Assembly.GetExecutingAssembly().GetName().Version;

    /// <summary>The version that waits to be installed, or null when there is none.</summary>
    internal static Version FindNew() => FindNew(AppFolder, Current);

    internal static Version FindNew(string appFolder, Version current)
    {
        string folder = appFolder + UpdateSuffix;
        if (!AppFiles.All(name => File.Exists(Path.Combine(folder, name))))
            return null;
        var file = FileVersionInfo.GetVersionInfo(Path.Combine(folder, AppName));
        return Version.TryParse(file.FileVersion, out var version) && version > current
            ? version
            : null;
    }

    /// <summary>Starts the new copy, which waits for this one to close.</summary>
    internal static void Start(bool keepsPlaying)
    {
        var start = new ProcessStartInfo(Path.Combine(AppFolder + UpdateSuffix, AppName));
        start.ArgumentList.Add(InstallArgument);
        if (keepsPlaying)
            start.ArgumentList.Add(PlayArgument);
        Process.Start(start)?.Dispose();
    }

    /// <summary>Runs in the new copy: takes the place of the installed one and opens it.</summary>
    /// <param name="instance">Held by Aura while it is open.</param>
    internal static void Finish(Mutex instance, bool keepsPlaying)
    {
        if (!AppFolder.EndsWith(UpdateSuffix, StringComparison.OrdinalIgnoreCase))
            return;
        string target = AppFolder[..^UpdateSuffix.Length];
        bool hasClosed;
        try
        {
            hasClosed = instance.WaitOne(MaxExitWaitMs);
        }
        catch (AbandonedMutexException)
        {
            hasClosed = true;
        }
        if (!hasClosed)
            return;
        try
        {
            Replace(AppFolder, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(
                Translate("Aura could not be updated. The previous version will open."),
                "Aura"
            );
        }
        finally
        {
            instance.ReleaseMutex();
            instance.Dispose();
        }
        var start = new ProcessStartInfo(Path.Combine(target, AppName));
        if (keepsPlaying)
            start.ArgumentList.Add(PlayArgument);
        Process.Start(start)?.Dispose();
    }

    /// <summary>Keeps the old version apart, and puts it back if anything fails.</summary>
    internal static void Replace(string source, string target)
    {
        string previous = target + PreviousSuffix;
        CopyApp(target, previous);
        try
        {
            CopyApp(source, target);
        }
        catch
        {
            CopyApp(previous, target);
            throw;
        }
    }

    private static void CopyApp(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string name in AppFiles)
            CopyFile(Path.Combine(from, name), Path.Combine(to, name));
    }

    /// <summary>Windows can hold a file for a moment after its program closes.</summary>
    private static void CopyFile(string from, string to)
    {
        const int attempts = 10;
        for (int attempt = 1; ; attempt++)
            try
            {
                File.Copy(from, to, overwrite: true);
                return;
            }
            catch (Exception ex)
                when (attempt < attempts && ex is (IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(300);
            }
    }
}
