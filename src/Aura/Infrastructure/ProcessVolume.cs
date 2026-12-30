namespace Aura;

/// <summary>
/// Changes how loud another program sounds, without touching the volume that the user sees in
/// Spotify or in the Windows mixer. Windows forgets it when that program closes.
/// Reference: https://learn.microsoft.com/windows/win32/coreaudio/channel-volume-controls
/// </summary>
internal sealed class ProcessVolume
{
    private const int RenderDevices = 0;
    private const int ActiveDevices = 1;
    private const int AnyContext = 23;

    private int _processId;
    private List<IChannelAudioVolume> _sessions = [];

    /// <returns>False when the program has no sound open or Windows refuses the change.</returns>
    internal bool TrySet(int processId, float gain)
    {
        // The list is made again once if the sound moved to other speakers.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (_processId != processId || _sessions.Count == 0)
                {
                    _sessions = FindSessions(processId);
                    _processId = processId;
                }
                foreach (var session in _sessions)
                    SetGain(session, gain);
                return _sessions.Count > 0;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException)
            {
                _sessions = [];
            }
        }
        return false;
    }

    /// <summary>Looks for the sound again, which another device may have received.</summary>
    internal void Forget() => _sessions = [];

    /// <summary>Null when the program has no sound open.</summary>
    internal static float? Read(int processId)
    {
        var session = FindSessions(processId).FirstOrDefault();
        if (session == null)
            return null;
        session.GetChannelVolume(0, out float gain);
        return gain;
    }

    /// <summary>Whether the mixer silences the program and whether sound comes out of it.</summary>
    internal static (bool IsMuted, bool IsHeard) Listen(int processId)
    {
        var sessions = FindSessions(processId);
        bool isHeard = false;
        foreach (var session in sessions)
        {
            ((IAudioMeterInformation)session).GetPeakValue(out float peak);
            isHeard |= peak > 0;
        }
        return (sessions.Count > 0 && sessions.TrueForAll(IsMuted), isHeard);
    }

    internal static void SetMuted(int processId, bool isMuted)
    {
        var context = Guid.Empty;
        foreach (var session in FindSessions(processId))
        {
            var volume = (ISimpleAudioVolume)session;
            volume.SetMute(isMuted, ref context);
            volume.GetMasterVolume(out float level);
            if (!isMuted && level == 0)
                volume.SetMasterVolume(1, ref context);
        }
    }

    private static bool IsMuted(IChannelAudioVolume session)
    {
        var volume = (ISimpleAudioVolume)session;
        volume.GetMute(out bool isMuted);
        volume.GetMasterVolume(out float level);
        return isMuted || level == 0;
    }

    private static void SetGain(IChannelAudioVolume session, float gain)
    {
        session.GetChannelCount(out uint channels);
        var context = Guid.Empty;
        for (uint channel = 0; channel < channels; channel++)
            session.SetChannelVolume(channel, gain, ref context);
    }

    private static List<IChannelAudioVolume> FindSessions(int processId)
    {
        List<IChannelAudioVolume> found = [];
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        enumerator.EnumAudioEndpoints(RenderDevices, ActiveDevices, out var devices);
        devices.GetCount(out uint deviceCount);
        for (uint i = 0; i < deviceCount; i++)
        {
            devices.Item(i, out var device);
            var managerId = typeof(IAudioSessionManager2).GUID;
            device.Activate(ref managerId, AnyContext, IntPtr.Zero, out object manager);
            ((IAudioSessionManager2)manager).GetSessionEnumerator(out var sessions);
            sessions.GetCount(out int sessionCount);
            for (int j = 0; j < sessionCount; j++)
            {
                sessions.GetSession(j, out object session);
                ((IAudioSessionControl2)session).GetProcessId(out uint owner);
                if (owner == processId)
                    found.Add((IChannelAudioVolume)session);
            }
        }
        return found;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [
        ComImport,
        Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int direction, int states, out IMMDeviceCollection devices);
    }

    [
        ComImport,
        Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [
        ComImport,
        Guid("D666063F-1587-4E43-81F1-B948E807363F"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IMMDevice
    {
        void Activate(
            ref Guid id,
            int context,
            IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object result
        );
    }

    [
        ComImport,
        Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IAudioSessionManager2
    {
        // The methods that Aura does not use only keep the order that Windows expects.
        void GetAudioSessionControl(IntPtr session, int flags, out IntPtr control);
        void GetSimpleAudioVolume(IntPtr session, int flags, out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [
        ComImport,
        Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [
        ComImport,
        Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName(out IntPtr name);
        void SetDisplayName(IntPtr name, IntPtr context);
        void GetIconPath(out IntPtr path);
        void SetIconPath(IntPtr path, IntPtr context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(IntPtr group, IntPtr context);
        void RegisterAudioSessionNotification(IntPtr client);
        void UnregisterAudioSessionNotification(IntPtr client);
        void GetSessionIdentifier(out IntPtr id);
        void GetSessionInstanceIdentifier(out IntPtr id);
        void GetProcessId(out uint processId);
    }

    [
        ComImport,
        Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool isMuted);
    }

    [
        ComImport,
        Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IAudioMeterInformation
    {
        void GetPeakValue(out float peak);
    }

    [
        ComImport,
        Guid("1C158861-B533-4B30-B1CF-E853E51C59B8"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface IChannelAudioVolume
    {
        void GetChannelCount(out uint count);
        void SetChannelVolume(uint channel, float level, ref Guid context);
        void GetChannelVolume(uint channel, out float level);
    }
}
