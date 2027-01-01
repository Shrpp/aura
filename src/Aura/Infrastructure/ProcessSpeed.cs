namespace Aura;

/// <summary>
/// Windows slows down a program when another one has the focus, and moves it to the efficient
/// cores of the processor. Aura is often in view on a second screen, where that shows.
/// </summary>
internal static class ProcessSpeed
{
    private const int PowerThrottling = 4;
    private const uint ExecutionSpeed = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct ThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    /// <param name="isFull">False lets Windows decide again.</param>
    internal static bool SetFull(bool isFull)
    {
        // A mask without its state asks for no slowing down. Without the mask, Windows decides.
        var state = new ThrottlingState { Version = 1, ControlMask = isFull ? ExecutionSpeed : 0 };
        return SetProcessInformation(
            GetCurrentProcess(),
            PowerThrottling,
            ref state,
            Marshal.SizeOf<ThrottlingState>()
        );
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(
        IntPtr process,
        int kind,
        ref ThrottlingState state,
        int size
    );
}
