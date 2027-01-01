namespace Aura;

internal static class TestProgram
{
    /// <summary>Runs every offline check. The report and screenshots go to the given folder.</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(
                "Usage: Aura.Tests <output-folder>, --live-lyrics, --soloist-recovery, "
                    + "--banner=<file>, --pictures=<folder> [language] [--light], --paint-times, --frame-times, --paint-parts, --usage, --memory, --stops, --focus, --startup, --long-use=<seconds>, --palette, --guide [language], --liked [language], --lyrics [language], --song-change [language] or --window=<profile-folder> [--demo]"
            );
            return 2;
        }

        // No check may read or change the user's session, nor reach the Soloist that is running.
        AppEnvironment.DataFolder = Path.Combine(
            Path.GetTempPath(),
            // A new folder each time, so that a failed run does not change the next one.
            $"aura-tests-profile-{Environment.ProcessId}-{Environment.TickCount64}"
        );

        if (args[0] == "--live-lyrics")
        {
            MainWindow.CheckLiveLyrics();
            return 0;
        }

        if (args[0] == "--soloist-owner")
        {
            MainWindow.OwnSoloist(args[1]);
            return 0;
        }

        if (args[0] == "--soloist-recovery")
        {
            MainWindow.CheckSoloistRecovery();
            return 0;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (args[0].StartsWith("--window="))
        {
            // The real window with an empty profile, so that it never touches the user's session.
            AppEnvironment.DataFolder = Path.GetFullPath(args[0]["--window=".Length..]);
            var window = new MainWindow();
            if (args.Contains("--demo"))
                window.Shown += (s, e) => window.ShowDemo();
            Application.Run(window);
            return 0;
        }

        if (args[0] == "--guide")
        {
            MainWindow.ShowGuideTour(args.Length > 1 ? args[1] : "en");
            return 0;
        }

        if (args[0] is "--liked" or "--lyrics" or "--song-change")
        {
            MainWindow.ShowLikedTour(
                args.Length > 1 ? args[1] : "en",
                args[0] == "--lyrics",
                args[0] == "--song-change"
            );
            return 0;
        }

        if (args[0].StartsWith("--banner="))
        {
            Banner.Save(Path.GetFullPath(args[0]["--banner=".Length..]));
            return 0;
        }

        if (args[0].StartsWith("--pictures="))
        {
            string language = args.Length > 1 ? args[1] : "en";
            MainWindow.SaveQuickPictures(
                Path.GetFullPath(args[0]["--pictures=".Length..]),
                language,
                args.Contains("--light")
            );
            return 0;
        }

        if (args[0] == "--frame-times")
        {
            MainWindow.MeasureFrames();
            return 0;
        }

        if (args[0] == "--focus")
        {
            MainWindow.MeasureFocus();
            return 0;
        }

        if (args[0] == "--focus-taker")
        {
            MainWindow.ShowFocusTaker();
            return 0;
        }

        if (args[0] == "--paint-parts")
        {
            MainWindow.MeasurePaintParts();
            return 0;
        }

        if (args[0] == "--usage")
        {
            MainWindow.MeasureUsage();
            return 0;
        }

        if (args[0] == "--memory")
        {
            MainWindow.MeasureMemory();
            return 0;
        }

        if (args[0] == "--stops")
        {
            MainWindow.MeasureStops();
            return 0;
        }

        if (args[0] == "--startup")
        {
            MainWindow.MeasureStartup();
            return 0;
        }

        if (args[0].StartsWith("--long-use="))
        {
            MainWindow.MeasureLongUse(int.Parse(args[0]["--long-use=".Length..]));
            return 0;
        }

        if (args[0] == "--palette")
        {
            MainWindow.ProbePalette();
            return 0;
        }

        if (args[0] == "--paint-times")
        {
            MainWindow.MeasurePaintTimes();
            return 0;
        }

        string outputFolder = args[0];
        Directory.CreateDirectory(outputFolder);
        try
        {
            using var window = new MainWindow(true);
            window.RunAll(outputFolder, isSlowPart: args.Contains(SlowTests.Option));
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(outputFolder, "error.txt"), ex.ToString());
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            if (Directory.Exists(AppEnvironment.DataFolder))
                Directory.Delete(AppEnvironment.DataFolder, true);
        }
    }
}
