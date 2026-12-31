namespace Aura;

/// <summary>Calls into AuraEngine.dll, written in Blood. Source: src/engine/aura.blood.</summary>
internal static class NativeEngine
{
    private const string Library = "AuraEngine";

    /// <summary>Index of the last line already reached, or -1 before the first one.</summary>
    internal static int FindActiveLine(int[] startTimes, int positionMs) =>
        aura_active_line(startTimes, (nuint)startTimes.Length, positionMs);

    /// <summary>Estimated position, limited to the track duration.</summary>
    internal static int GetProgress(int startMs, int elapsedMs, int durationMs, bool isPlaying) =>
        aura_progress(startMs, elapsedMs, durationMs, isPlaying ? 1 : 0);

    /// <summary>Milliseconds for an LRC timestamp such as "02:45.56", or -1 when invalid.</summary>
    internal static int ParseTimestamp(string timestamp)
    {
        var bytes = Encoding.UTF8.GetBytes(timestamp);
        return aura_parse_timestamp(bytes, (nuint)bytes.Length);
    }

    /// <summary>
    /// Letters that are missing, extra, different or swapped between two words, or -1 when one is
    /// longer than 31 letters.
    /// </summary>
    internal static int CountTypingMistakes(ReadOnlySpan<char> typed, ReadOnlySpan<char> word) =>
        aura_typing_mistakes(
            ref MemoryMarshal.GetReference(typed),
            (nuint)typed.Length,
            ref MemoryMarshal.GetReference(word),
            (nuint)word.Length
        );

    /// <summary>Zero unless the last native call on this thread failed.</summary>
    internal static int GetLastError() => blood_last_trap_code();

    [DllImport(Library)]
    private static extern int aura_active_line(int[] startTimes, nuint count, int position);

    [DllImport(Library)]
    private static extern int aura_progress(int start, int elapsed, int duration, int playing);

    [DllImport(Library)]
    private static extern int aura_parse_timestamp(byte[] text, nuint length);

    [DllImport(Library, CharSet = CharSet.Unicode)]
    private static extern int aura_typing_mistakes(
        ref char typed,
        nuint typedLength,
        ref char word,
        nuint wordLength
    );

    [DllImport(Library)]
    private static extern int blood_last_trap_code();
}
