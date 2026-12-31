using static Aura.CoreAudio;

namespace Aura;

/// <summary>Where Windows sends the sound.</summary>
/// <param name="IsPortable">Headphones, or something connected by USB or Bluetooth.</param>
internal sealed record Speaker(string Id, bool IsPortable);

/// <summary>
/// Windows tells it when the speakers or headphones change, so nothing has to be asked again and
/// again.
/// </summary>
/// <param name="changed">Comes from a thread of Windows and must return at once.</param>
internal sealed class SpeakerWatcher : IMMNotificationClient, IDisposable
{
    private const int MusicRole = 1;
    private const int NotPresent = 4;
    private const int Unplugged = 8;
    private const int NotFound = unchecked((int)0x80070490);
    private const int HeadphonesForm = 3;
    private const int HeadsetForm = 5;
    private const ushort NumberKind = 19;
    private const ushort TextKind = 31;

    private static readonly PropertyKey FormKey = new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);
    private static readonly PropertyKey BusKey = new("a45c254e-df1c-4efd-8020-67d146a850e0", 24);

    private readonly IMMDeviceEnumerator _devices = CreateEnumerator();
    private readonly Action _changed;

    internal SpeakerWatcher(Action changed)
    {
        _changed = changed;
        _devices.RegisterEndpointNotificationCallback(this);
    }

    public void Dispose() => _devices.UnregisterEndpointNotificationCallback(this);

    /// <summary>Null when there is nothing to play with.</summary>
    internal Speaker ReadCurrent()
    {
        try
        {
            _devices.GetDefaultAudioEndpoint(RenderDevices, MusicRole, out var device);
            device.GetId(out string id);
            device.OpenPropertyStore(0, out var properties);
            return new(id, IsPortable(ReadNumber(properties), ReadBus(properties)));
        }
        catch (COMException)
        {
            // It may have gone away while it was being read.
            return null;
        }
    }

    /// <summary>
    /// Whether it is no longer connected. Turning it off in the settings of Windows does not count,
    /// because the user chose that.
    /// </summary>
    internal bool IsUnplugged(string id)
    {
        try
        {
            _devices.GetDevice(id, out var device);
            device.GetState(out int state);
            return state is NotPresent or Unplugged;
        }
        catch (COMException ex)
        {
            return ex.HResult == NotFound;
        }
    }

    /// <summary>A screen with sound turns off by itself, and that is not leaving.</summary>
    internal static bool IsPortable(int form, string bus) =>
        form is HeadphonesForm or HeadsetForm
        || bus == "USB"
        || bus.StartsWith("BTH", StringComparison.Ordinal);

    private static int ReadNumber(IPropertyStore properties)
    {
        var key = FormKey;
        properties.GetValue(ref key, out var value);
        return value.Kind == NumberKind ? (int)(value.Value & 0xffff) : -1;
    }

    private static string ReadBus(IPropertyStore properties)
    {
        var key = BusKey;
        properties.GetValue(ref key, out var value);
        try
        {
            return value.Kind == TextKind ? Marshal.PtrToStringUni(value.Value) : "";
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    void IMMNotificationClient.OnDeviceStateChanged(string id, int state) => _changed();

    void IMMNotificationClient.OnDeviceAdded(string id) { }

    void IMMNotificationClient.OnDeviceRemoved(string id) => _changed();

    void IMMNotificationClient.OnDefaultDeviceChanged(int direction, int role, string id)
    {
        if (direction == RenderDevices && role == MusicRole)
            _changed();
    }

    void IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey key) { }
}
