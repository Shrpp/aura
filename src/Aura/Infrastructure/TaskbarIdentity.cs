using System.Runtime.InteropServices;

namespace Aura;

/// <summary>
/// Tells Windows what to open and which icon to show when Aura is pinned to the taskbar.
/// Without this, Windows uses the first icon of the file, and Explorer keeps an old copy of
/// it in memory after an update.
/// </summary>
internal static class TaskbarIdentity
{
    private const string AppId = "Aura.Player";

    // The icon inside the program, for a folder where Aura cannot write. The compiler gives it
    // this number, and the minus sign means that it is an identifier and not a position.
    private const string IconReference = ",-32512";

    private const ushort UnicodeStringType = 31;
    private static readonly Guid _appUserModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    public static void Apply(IntPtr window)
    {
        Guid storeType = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref storeType, out var store) != 0)
            return;
        string program = Environment.ProcessPath;
        SetText(store, 5, AppId);
        SetText(store, 2, $"\"{program}\"");
        SetText(store, 4, "Aura");
        SetText(
            store,
            3,
            PinnedIcon.Prepare() ? PinnedIcon.IconFile + ",0" : program + IconReference
        );
        Marshal.ReleaseComObject(store);
    }

    /// <param name="property">
    /// Number inside the AppUserModel group: 2 command, 3 icon, 4 name and 5 identifier.
    /// </param>
    private static void SetText(IPropertyStore store, uint property, string text)
    {
        var key = new PropertyKey { Group = _appUserModel, Id = property };
        var value = new PropertyValue
        {
            Type = UnicodeStringType,
            Text = Marshal.StringToCoTaskMemUni(text),
        };
        store.SetValue(ref key, ref value);
        Marshal.FreeCoTaskMem(value.Text);
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(
        IntPtr window,
        ref Guid type,
        out IPropertyStore store
    );

    [StructLayout(LayoutKind.Sequential)]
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
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetAt(uint index, out PropertyKey key);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropertyValue value);

        [PreserveSig]
        int SetValue(ref PropertyKey key, ref PropertyValue value);

        [PreserveSig]
        int Commit();
    }
}
