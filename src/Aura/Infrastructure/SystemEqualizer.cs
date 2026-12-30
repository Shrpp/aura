using Microsoft.Win32;

namespace Aura;

/// <summary>
/// Controls Equalizer APO, a free equalizer for Windows. Soloist plays the music and has no
/// equalizer, so the sound is shaped in Windows. To leave other programs alone, Soloist plays
/// into a virtual cable, the equalizer only acts there, and Windows sends the result to the
/// usual speakers with its option to listen to a recording device.
/// Reference: https://sourceforge.net/p/equalizerapo/wiki/Configuration%20reference/
/// </summary>
internal static class SystemEqualizer
{
    internal const string DownloadUrl = "https://sourceforge.net/projects/equalizerapo/";
    internal const string CableUrl = "https://vb-audio.com/Cable/";
    private const string CableMaker = "VB-Audio Virtual Cable";
    private const string CableInputName = "CABLE Input";
    private const string DevicesPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio";
    private const string DeviceNameValue = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string DeviceMakerValue = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
    private const string ListenValue = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},1";
    internal const int MaxGain = 12;
    internal const string FileName = "aura.txt";
    private const string MainFileName = "config.txt";
    private const string Heading = "# Aura rewrites this file. Change the equalizer in Aura.";

    internal static readonly int[] Frequencies =
    [
        31,
        62,
        125,
        250,
        500,
        1000,
        2000,
        4000,
        8000,
        16000,
    ];

    /// <summary>Null when Equalizer APO is not installed.</summary>
    internal static string FindFolder()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EqualizerAPO");
        string folder =
            key?.GetValue("ConfigPath") as string
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "EqualizerAPO",
                "config"
            );
        return File.Exists(Path.Combine(folder, MainFileName)) ? folder : null;
    }

    /// <param name="Id">The device that Soloist plays into.</param>
    /// <param name="IsHeard">Whether Windows sends the cable to the speakers.</param>
    internal sealed record Cable(string Id, bool IsHeard)
    {
        internal string AudioDevice => "{0.0.0.00000000}." + Id;
    }

    /// <summary>Null when the virtual cable is not installed.</summary>
    internal static Cable FindCable()
    {
        using var devices = Registry.LocalMachine.OpenSubKey(DevicesPath);
        return devices == null ? null : FindCable(devices);
    }

    internal static Cable FindCable(RegistryKey devices)
    {
        string input = null;
        bool isHeard = false;
        foreach (var (id, properties) in ReadCableEnds(devices, "Render"))
            using (properties)
                // Some versions add a second input with 16 channels.
                if (properties.GetValue(DeviceNameValue) as string == CableInputName)
                    input = id;
        foreach (var (_, properties) in ReadCableEnds(devices, "Capture"))
            using (properties)
                // A serialized boolean: eight bytes of header and then its value.
                isHeard |=
                    properties.GetValue(ListenValue) is byte[] { Length: > 8 } value
                    && value[8] != 0;
        return input == null ? null : new(input, isHeard);
    }

    private static IEnumerable<(string Id, RegistryKey Properties)> ReadCableEnds(
        RegistryKey devices,
        string direction
    )
    {
        const int active = 1;
        using var ends = devices.OpenSubKey(direction);
        foreach (string id in ends?.GetSubKeyNames() ?? [])
        {
            using var device = ends.OpenSubKey(id);
            if (device?.GetValue("DeviceState") is not active)
                continue;
            var properties = device.OpenSubKey("Properties");
            if (properties?.GetValue(DeviceMakerValue) as string == CableMaker)
                yield return (id, properties);
            else
                properties?.Dispose();
        }
    }

    /// <param name="cableId">The only device whose sound changes.</param>
    /// <param name="gains">One per frequency, in decibels.</param>
    internal static string Describe(string cableId, int[] gains)
    {
        // Lowering everything first leaves room for the raised bands, which would distort.
        int highest = Math.Max(0, gains.Max());
        var bands = Frequencies.Zip(gains, (frequency, gain) => $"{frequency} {gain}");
        return string.Join(
            "\r\n",
            Heading,
            "Device: " + cableId,
            $"Preamp: {-highest} dB",
            "GraphicEQ: " + string.Join("; ", bands),
            // Whatever the user wrote after this file applies to every device again.
            "Device: all",
            ""
        );
    }

    /// <summary>Equalizer APO reads its files again as soon as they change.</summary>
    /// <param name="gains">Null leaves the sound as it was.</param>
    internal static void Apply(string folder, string cableId, int[] gains)
    {
        string file = Path.Combine(folder, FileName);
        string text = gains == null ? Heading + "\r\n" : Describe(cableId, gains);
        string current = File.Exists(file) ? File.ReadAllText(file) : null;
        // Without Aura's file there is nothing to turn off.
        if (current == text || current == null && gains == null)
            return;
        File.WriteAllText(file, text);

        string mainFile = Path.Combine(folder, MainFileName);
        string include = "Include: " + FileName;
        bool isIncluded = File.ReadLines(mainFile)
            .Any(line => line.Trim().Equals(include, StringComparison.OrdinalIgnoreCase));
        // The rest of the file belongs to the user.
        if (!isIncluded)
            File.AppendAllText(mainFile, "\r\n" + include + "\r\n");
    }
}
