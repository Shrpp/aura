// The setup opens from the downloads folder, where a website may have left a file with the name of
// a Windows library. This line covers the calls of this code, and Main covers all the others.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Aura;

/// <summary>
/// Installs Aura, or removes it. Both programs are the same code: the one that carries the
/// files of Aura installs them, and the one that does not is the uninstaller.
/// </summary>
internal static class Program
{
    private const string QuietArgument = "--quiet";

    private const uint OnlySystemFolder = 0x800;

    [DllImport("kernel32.dll")]
    private static extern bool SetDefaultDllDirectories(uint folders);

    [STAThread]
    private static int Main(string[] args)
    {
        // Before anything else, because the first window already loads libraries.
        if (!SetDefaultDllDirectories(OnlySystemFolder))
            return 1;
        return Run(args);
    }

    private static int Run(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        SetLanguage("");
        bool isQuiet = args.Contains(QuietArgument);
        bool installs = Installer.HasFiles;
        if (!installs && RunFromTemporaryFolder(isQuiet))
            return 0;
        if (!isQuiet)
        {
            Application.Run(new SetupWindow(installs));
            return 0;
        }
        try
        {
            if (installs)
                Installer.Install(_ => { });
            else
                Installer.Uninstall(deletesData: false);
            return 0;
        }
        catch (Exception ex) when (Installer.IsExpected(ex))
        {
            return 1;
        }
    }

    /// <summary>A program cannot delete its own file, so the uninstaller works from a copy.</summary>
    /// <returns>False when this is already the copy.</returns>
    private static bool RunFromTemporaryFolder(bool isQuiet)
    {
        string program = Application.ExecutablePath;
        if (!Installer.IsInside(program))
            return false;
        string folder = Path.Combine(Path.GetTempPath(), "Aura-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string copy = Path.Combine(folder, Path.GetFileName(program));
        File.Copy(program, copy);
        Process.Start(
            new ProcessStartInfo(copy, isQuiet ? QuietArgument : "")
            {
                // The folder of Aura could not be deleted while a program works in it.
                WorkingDirectory = folder,
                UseShellExecute = false,
            }
        );
        return true;
    }
}
