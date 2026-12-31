namespace Aura;

/// <summary>
/// Keeps the icon of Aura right where Windows saved it: on the taskbar, in Start and on the
/// desktop. Explorer remembers the picture of each file name, also after an update, so a new
/// picture needs a file with another name.
/// </summary>
internal static class PinnedIcon
{
    /// <summary>Change the number each time that the icon changes.</summary>
    private const string FileName = "Aura-2.ico";
    private const int IconsChanged = 0x08000000;

    internal static string IconFile => Path.Combine(AppContext.BaseDirectory, FileName);

    /// <returns>False if the folder does not let Aura write.</returns>
    internal static bool Prepare()
    {
        try
        {
            if (!File.Exists(IconFile))
            {
                // Half a file would stay there for ever.
                WriteIcon(IconFile + ".tmp");
                File.Move(IconFile + ".tmp", IconFile, true);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Corrects the shortcuts of this copy of Aura without making the window wait.</summary>
    internal static void Renew()
    {
        var thread = new Thread(() =>
        {
            if (Prepare() && Renew(FindShortcuts(), Environment.ProcessPath, IconFile))
                SHChangeNotify(IconsChanged, 0, IntPtr.Zero, IntPtr.Zero);
        })
        {
            IsBackground = true,
        };
        // The shortcuts of Windows ask for this kind of thread.
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    internal static bool Renew(IEnumerable<string> shortcuts, string program, string icon)
    {
        bool hasChanged = false;
        foreach (string file in shortcuts)
            try
            {
                hasChanged |= Shortcut.ChangeIcon(file, program, icon);
            }
            catch (Exception ex)
                when (ex is IOException or UnauthorizedAccessException or COMException)
            {
                // Another program has it, or it is damaged. The next start tries again.
            }
        return hasChanged;
    }

    private static List<string> FindShortcuts()
    {
        static string GetFolder(Environment.SpecialFolder folder) =>
            Environment.GetFolderPath(folder);
        string pinned = Path.Combine(
            GetFolder(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned"
        );
        return
        [
            .. Find(pinned, true),
            .. Find(GetFolder(Environment.SpecialFolder.Programs), false),
            .. Find(GetFolder(Environment.SpecialFolder.DesktopDirectory), false),
        ];
    }

    private static string[] Find(string folder, bool searchesInside)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = searchesInside,
            IgnoreInaccessible = true,
        };
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "Aura*.lnk", options) : [];
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int change, uint flags, IntPtr first, IntPtr second);
}
