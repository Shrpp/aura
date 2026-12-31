namespace Aura;

/// <summary>
/// Checking real signatures of Windows takes a quarter of a minute, so those tests run in another
/// process, next to the rest, with others that need nothing from the main window. It has its own profile, and both write to the same report.
/// </summary>
internal static class SlowTests
{
    internal const string Option = "--slow";
    private const int MaxMs = 85000;

    internal static string GetReportFile(string folder) => Path.Combine(folder, "report-slow.txt");

    internal static Process Start(string folder) =>
        Process.Start(
            new ProcessStartInfo(Environment.ProcessPath)
            {
                ArgumentList = { folder, Option },
                UseShellExecute = false,
            }
        );

    /// <summary>A process that ends without its report counts as a failure.</summary>
    internal static string[] Finish(Process process, string folder)
    {
        using (process)
            if (!process.WaitForExit(MaxMs))
                process.Kill();
        string file = GetReportFile(folder);
        if (!File.Exists(file))
            return ["FAIL the slow tests did not finish"];
        string[] lines = File.ReadAllLines(file);
        File.Delete(file);
        return lines;
    }
}
