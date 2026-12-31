namespace Aura;

/// <summary>
/// Soloist runs as two processes. The one that Aura opens blocks the data folder, and its worker
/// plays the music. Closing only one from the Task Manager leaves the other one in the way.
/// </summary>
internal sealed partial class SoloistReceiver
{
    /// <summary>One that closes sooner has a problem that another start would not solve.</summary>
    private const int StableMs = 30000;

    /// <summary>Time for Soloist to close by itself, which tells why.</summary>
    private const int WorkerGraceMs = 2000;

    private string ProcessIdFile => Path.Combine(SessionFolder, "soloist.pid");
    private Process _worker;
    private long _startedAt;

    /// <summary>It worked and somebody or something closed it, so it can start again.</summary>
    internal bool ClosedAfterWorking =>
        _process is { HasExited: true } && !HasExpired && NowMs - _startedAt >= StableMs;

    /// <summary>
    /// Earlier versions of Aura left Soloist open when they were closed from the Task Manager, and
    /// Windows can refuse the leash. The next one could not use the folder.
    /// </summary>
    internal void StopLeftover()
    {
        try
        {
            if (!int.TryParse(File.ReadAllText(ProcessIdFile), out int id))
                return;
            using var leftover = Process.GetProcessById(id);
            // Windows may have given the number to another program.
            if (!IsFromSoloistFolder(leftover))
                return;
            leftover.Kill(entireProcessTree: true);
            leftover.WaitForExit(1800);
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or ArgumentException
                        or InvalidOperationException
                        or System.ComponentModel.Win32Exception
            )
        {
            // There is none, or it closed meanwhile.
        }
    }

    /// <summary>The program can have another name if a newer build took its place.</summary>
    private bool IsFromSoloistFolder(Process process) =>
        string.Equals(
            Path.GetDirectoryName(process.MainModule?.FileName),
            Path.GetDirectoryName(_executablePath),
            StringComparison.OrdinalIgnoreCase
        );

    /// <summary>
    /// Without its worker, Soloist stays open and does nothing. Closing it lets Aura know. It looks
    /// for the worker only until it finds it, and then Windows tells when it closes.
    /// </summary>
    internal void WatchWorker()
    {
        if (_worker != null || !Running)
            return;
        var main = _process;
        foreach (
            var candidate in Process.GetProcessesByName(
                Path.GetFileNameWithoutExtension(_executablePath)
            )
        )
        {
            if (_worker == null && IsWorkerOf(candidate, main))
                _worker = candidate;
            else
                candidate.Dispose();
        }
        if (_worker == null)
            return;
        _worker.Exited += async (_, _) =>
        {
            await Task.Delay(WorkerGraceMs).ConfigureAwait(false);
            try
            {
                if (main == _process && !main.HasExited)
                    main.Kill();
            }
            catch (Exception ex)
                when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Aura stopped it first.
            }
        };
        _worker.EnableRaisingEvents = true;
    }

    private bool IsWorkerOf(Process candidate, Process main)
    {
        try
        {
            return candidate.Id != main.Id
                && candidate.StartTime >= main.StartTime
                && IsFromSoloistFolder(candidate);
        }
        catch (Exception ex)
            when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private void ForgetWorker()
    {
        _worker?.Dispose();
        _worker = null;
    }
}
