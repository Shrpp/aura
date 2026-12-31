namespace Aura;

/// <summary>
/// Programs that must not outlive Aura. Windows closes them when Aura ends, even from the Task
/// Manager, where Aura has no chance to do it.
/// </summary>
internal static class ProcessLeash
{
    private const int ExtendedLimits = 9;
    private const uint KillOnClose = 0x2000;

    // It is never closed on purpose: Windows does it when Aura ends, and that closes the programs.
    private static readonly IntPtr _job = CreateJob();

    /// <returns>False if Windows did not accept it. The program works all the same.</returns>
    internal static bool Attach(Process process)
    {
        try
        {
            return _job != IntPtr.Zero && AssignProcessToJobObject(_job, process.Handle);
        }
        catch (InvalidOperationException)
        {
            // It has already closed.
            return false;
        }
    }

    private static IntPtr CreateJob()
    {
        IntPtr job = CreateJobObjectW(IntPtr.Zero, null);
        var limits = new JobLimits { Flags = KillOnClose };
        if (
            job != IntPtr.Zero
            && !SetInformationJobObject(
                job,
                ExtendedLimits,
                ref limits,
                Marshal.SizeOf<JobLimits>()
            )
        )
            return IntPtr.Zero;
        return job;
    }

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION of Windows, for 64 bits.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        internal long ProcessTime;
        internal long JobTime;
        internal uint Flags;
        internal nuint MinWorkingSet;
        internal nuint MaxWorkingSet;
        internal uint MaxProcesses;
        internal nuint Affinity;
        internal uint Priority;
        internal uint Scheduling;
        internal ulong ReadCount;
        internal ulong WriteCount;
        internal ulong OtherCount;
        internal ulong ReadBytes;
        internal ulong WrittenBytes;
        internal ulong OtherBytes;
        internal nuint ProcessMemory;
        internal nuint JobMemory;
        internal nuint PeakProcessMemory;
        internal nuint PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObjectW(IntPtr security, string name);

    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(
        IntPtr job,
        int kind,
        ref JobLimits limits,
        int size
    );

    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
}
