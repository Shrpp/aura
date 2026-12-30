namespace Aura;

internal enum SoundProblem
{
    None,

    /// <summary>Windows has no speakers or headphones turned on.</summary>
    NoOutput,

    /// <summary>The Windows mixer silences Soloist.</summary>
    Muted,

    /// <summary>There are speakers, but Windows cannot play anything through them.</summary>
    Broken,
}

/// <summary>
/// Finds out why the music advances in silence. Soloist does not tell when the sound card fails.
/// Reference: https://learn.microsoft.com/windows/win32/multimedia/waveform-functions
/// </summary>
internal static class SoundCheck
{
    private const int SampleRate = 44100;
    private const int BlockSize = 4;
    private const int SilenceMs = 100;
    private const int PatienceMs = 3000;
    private const uint DefaultOutput = uint.MaxValue;
    private const uint HeaderDone = 1;

    /// <summary>It can wait for a sound card that does not answer. Never call it from the window.</summary>
    internal static SoundProblem Look(int processId)
    {
        if (waveOutGetNumDevs() == 0)
            return SoundProblem.NoOutput;
        try
        {
            var (isMuted, isHeard) = ProcessVolume.Listen(processId);
            if (isMuted)
                return SoundProblem.Muted;
            if (isHeard)
                return SoundProblem.None;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            // The device may have just been unplugged. The test below decides.
        }
        // A quiet song or a slow connection are also silent, and they are not a fault.
        return CanPlay() ? SoundProblem.None : SoundProblem.Broken;
    }

    /// <summary>Plays a moment of silence and waits until the sound card has taken it.</summary>
    internal static bool CanPlay()
    {
        var format = new WaveFormat
        {
            Tag = 1,
            Channels = 2,
            SamplesPerSecond = SampleRate,
            BytesPerSecond = SampleRate * BlockSize,
            BlockAlign = BlockSize,
            BitsPerSample = 16,
        };
        if (waveOutOpen(out IntPtr output, DefaultOutput, ref format, 0, 0, 0) != 0)
            return false;
        int length = SampleRate * SilenceMs / 1000 * BlockSize;
        int headerSize = Marshal.SizeOf<WaveHeader>();
        IntPtr samples = Marshal.AllocHGlobal(length);
        Marshal.Copy(new byte[length], 0, samples, length);
        IntPtr header = Marshal.AllocHGlobal(headerSize);
        Marshal.StructureToPtr(
            new WaveHeader { Data = samples, BufferLength = (uint)length },
            header,
            false
        );
        bool isPlayed = false;
        if (
            waveOutPrepareHeader(output, header, headerSize) == 0
            && waveOutWrite(output, header, headerSize) == 0
        )
        {
            var waiting = Stopwatch.StartNew();
            while (!isPlayed && waiting.ElapsedMilliseconds < PatienceMs)
            {
                Thread.Sleep(20);
                isPlayed = (Marshal.PtrToStructure<WaveHeader>(header).Flags & HeaderDone) != 0;
            }
        }
        waveOutReset(output);
        waveOutUnprepareHeader(output, header, headerSize);
        // While Windows refuses to close it, the sound card may still read this memory.
        if (waveOutClose(output) == 0)
        {
            Marshal.FreeHGlobal(header);
            Marshal.FreeHGlobal(samples);
        }
        return isPlayed;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct WaveFormat
    {
        public ushort Tag;
        public ushort Channels;
        public uint SamplesPerSecond;
        public uint BytesPerSecond;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public uint BufferLength;
        public uint BytesRecorded;
        public IntPtr User;
        public uint Flags;
        public uint Loops;
        public IntPtr Next;
        public IntPtr Reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveOutGetNumDevs();

    [DllImport("winmm.dll")]
    private static extern int waveOutOpen(
        out IntPtr output,
        uint device,
        ref WaveFormat format,
        nint callback,
        nint instance,
        uint flags
    );

    [DllImport("winmm.dll")]
    private static extern int waveOutPrepareHeader(IntPtr output, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveOutWrite(IntPtr output, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveOutUnprepareHeader(IntPtr output, IntPtr header, int size);

    [DllImport("winmm.dll")]
    private static extern int waveOutReset(IntPtr output);

    [DllImport("winmm.dll")]
    private static extern int waveOutClose(IntPtr output);
}
