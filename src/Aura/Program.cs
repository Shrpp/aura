namespace Aura;

internal static class Program
{
    // Shared with every released version, so two copies can never run at once.
    private const string SingleInstanceName = @"Local\AuraPlayerBlood";

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (args.Contains(AppUpdate.InstallArgument))
        {
            AppUpdate.Finish(
                new Mutex(false, SingleInstanceName),
                keepsPlaying: args.Contains(AppUpdate.PlayArgument)
            );
            return;
        }

        using var mutex = new Mutex(true, SingleInstanceName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            RunningCopy.Notify(asksToExit: args.Contains(RunningCopy.ExitArgument));
            return;
        }

        if (args.Contains(RunningCopy.ExitArgument))
            return;
        Application.Run(
            new MainWindow(
                showPc: args.Contains("--soloist"),
                playsOnStart: args.Contains(AppUpdate.PlayArgument)
            )
        );
    }
}
