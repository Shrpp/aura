namespace Aura;

/// <summary>
/// What Windows needs to list the audio devices. The methods that Aura does not use only keep the
/// order that Windows expects.
/// Reference: https://learn.microsoft.com/windows/win32/coreaudio/mmdevice-api
/// </summary>
internal static class CoreAudio
{
    internal const int RenderDevices = 0;
    internal const int ActiveDevices = 1;

    internal static IMMDeviceEnumerator CreateEnumerator() =>
        (IMMDeviceEnumerator)new MMDeviceEnumerator();

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [
        ComImport,
        Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    internal interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int direction, int states, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int direction, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        void RegisterEndpointNotificationCallback(IMMNotificationClient client);
        void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [
        ComImport,
        Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    internal interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [
        ComImport,
        Guid("D666063F-1587-4E43-81F1-B948E807363F"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    internal interface IMMDevice
    {
        void Activate(
            ref Guid id,
            int context,
            IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object result
        );
        void OpenPropertyStore(int access, out IPropertyStore properties);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [
        ComImport,
        Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    internal interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropertyValue value);
    }

    /// <summary>Windows calls it from its own threads, and it must return at once.</summary>
    [
        ComImport,
        Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    internal interface IMMNotificationClient
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        void OnDefaultDeviceChanged(
            int direction,
            int role,
            [MarshalAs(UnmanagedType.LPWStr)] string id
        );
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey(string group, int number)
    {
        public Guid Group = new(group);
        public int Number = number;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyValue
    {
        public ushort Kind;
        private readonly ushort _reserved1;
        private readonly ushort _reserved2;
        private readonly ushort _reserved3;
        public IntPtr Value;
        private readonly IntPtr _rest;
    }

    [DllImport("ole32.dll")]
    internal static extern int PropVariantClear(ref PropertyValue value);
}
