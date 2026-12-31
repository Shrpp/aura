using System.Runtime.InteropServices.ComTypes;

namespace Aura;

/// <summary>
/// Creates and corrects Windows shortcuts with the identifier of Aura. With the same one in the shortcut
/// and in the window, the taskbar joins them in a single icon.
/// </summary>
internal static class Shortcut
{
    // The same as in TaskbarIdentity.
    private const string AppId = "Aura.Player";
    private const ushort UnicodeStringType = 31;
    private const int MaxPath = 1024;

    internal static void Create(string file, string program)
    {
        var link = (IShellLink)new ShellLink();
        try
        {
            link.SetPath(program);
            link.SetWorkingDirectory(Path.GetDirectoryName(program));
            var key = new PropertyKey
            {
                Group = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
                Id = 5,
            };
            var value = new PropertyValue
            {
                Type = UnicodeStringType,
                Text = Marshal.StringToCoTaskMemUni(AppId),
            };
            var store = (IPropertyStore)link;
            store.SetValue(ref key, ref value);
            store.Commit();
            Marshal.FreeCoTaskMem(value.Text);
            ((IPersistFile)link).Save(file, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    /// <summary>Changes only the icon, and only if the shortcut opens that program.</summary>
    /// <returns>Whether it had another icon.</returns>
    internal static bool ChangeIcon(string file, string program, string icon)
    {
        const int readAndWrite = 2;
        var link = (IShellLink)new ShellLink();
        IntPtr text = Marshal.AllocCoTaskMem(MaxPath * 2);
        try
        {
            ((IPersistFile)link).Load(file, readAndWrite);
            link.GetPath(text, MaxPath, IntPtr.Zero, 0);
            if (!IsSame(Marshal.PtrToStringUni(text), program))
                return false;
            link.GetIconLocation(text, MaxPath, out _);
            if (IsSame(Marshal.PtrToStringUni(text), icon))
                return false;
            link.SetIconLocation(icon, 0);
            ((IPersistFile)link).Save(file, true);
            return true;
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static bool IsSame(string first, string second) =>
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid Group;
        public uint Id;
    }

    /// <summary>A PROPVARIANT that holds a text. Windows expects its 24 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropertyValue
    {
        [FieldOffset(0)]
        public ushort Type;

        [FieldOffset(8)]
        public IntPtr Text;
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    /// <summary>Windows finds each function by its position, so all of them have to be here.</summary>
    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void GetPath(IntPtr file, int size, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription(IntPtr text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory(IntPtr folder, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments(IntPtr arguments, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation(IntPtr file, int size, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string file, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropertyValue value);
        void SetValue(ref PropertyKey key, ref PropertyValue value);
        void Commit();
    }
}
