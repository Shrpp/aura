using System.Diagnostics;
using System.Reflection;

namespace Aura;

/// <summary>What remains of Soloist when somebody closes it, or Aura, from the Task Manager.</summary>
internal sealed partial class MainWindow
{
    /// <summary>A small program of Windows plays the part of Soloist.</summary>
    private static void TestLeftoverSoloist(Action<bool, string> check, string dir)
    {
        string root = Path.GetFullPath(Path.Combine(dir, "leftover"));
        string data = Path.Combine(root, "data", "data");
        Directory.CreateDirectory(data);
        Process StartIn(string folder)
        {
            string program = Path.Combine(root, folder, "soloist.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(program));
            File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), program, true);
            return Process.Start(
                new ProcessStartInfo(program, "-n 60 127.0.0.1")
                {
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                }
            );
        }
        using var leftover = StartIn("programs");
        using var stranger = StartIn("other");
        try
        {
            using var receiver = new SoloistReceiver(
                Path.Combine(root, "data"),
                Path.Combine(root, "programs", "soloist.exe")
            );
            receiver.StopLeftover();
            string idFile = Path.Combine(data, "soloist.pid");
            File.WriteAllText(idFile, stranger.Id.ToString());
            receiver.StopLeftover();
            check(
                !stranger.HasExited && !leftover.HasExited,
                "a program that is not the Soloist of Aura is never closed"
            );
            File.WriteAllText(idFile, leftover.Id.ToString());
            receiver.StopLeftover();
            check(
                leftover.WaitForExit(2000) && !stranger.HasExited,
                "a Soloist that outlived Aura is closed before the next one"
            );
            receiver.StopLeftover();
        }
        finally
        {
            foreach (var process in new[] { leftover, stranger })
                if (!process.HasExited)
                {
                    process.Kill();
                    process.WaitForExit();
                }
        }
    }

    private static void TestIconShapes(Action<bool, string> check)
    {
        using var image = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(image);
        var missing = typeof(Icons)
            .GetFields(BindingFlags.Static | BindingFlags.NonPublic)
            // The gear turns, so it is drawn apart.
            .Where(field => field.Name != nameof(Icons.Settings))
            .Where(field =>
                !IconShapes.TryDraw(
                    graphics,
                    (string)field.GetRawConstantValue(),
                    16,
                    16,
                    16,
                    Color.White
                )
            )
            .Select(field => field.Name);
        check(
            !missing.Any(),
            "Aura draws every icon without fonts of Windows " + string.Join(", ", missing)
        );
    }

    /// <summary>Plays the part of an Aura that somebody closes from outside.</summary>
    internal static void OwnSoloist(string root)
    {
        var receiver = new SoloistReceiver(
            Path.Combine(root, "profile"),
            Path.Combine(root, "programs", "soloist.exe")
        );
        receiver.Start();
        Thread.Sleep(30000);
        receiver.Stop();
    }

    /// <summary>
    /// Closes the processes of the real Soloist one by one, with a false key and a folder of its
    /// own. It never touches the one that plays.
    /// </summary>
    internal static void CheckSoloistRecovery()
    {
        string root = Path.Combine(AppEnvironment.DataFolder, "recovery");
        string programs = Path.Combine(root, "programs");
        Directory.CreateDirectory(programs);
        string installed = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "AuraSoloist"
        );
        foreach (string file in Directory.GetFiles(installed))
            File.Copy(file, Path.Combine(programs, Path.GetFileName(file)));
        SoloistReceiver Create() =>
            new(Path.Combine(root, "profile"), Path.Combine(programs, "soloist.exe"));
        List<Process> FindMine() =>
            Process
                .GetProcessesByName("soloist")
                .Where(process => process.MainModule.FileName.StartsWith(programs))
                .ToList();
        using var receiver = Create();
        receiver.ConfigureAsync("AURA-OFFLINE-TEST").GetAwaiter().GetResult();
        bool hasTold = false;
        receiver.Exited += () => hasTold = true;
        receiver.Start();
        for (int i = 0; i < 4; i++)
        {
            Thread.Sleep(1000);
            receiver.WatchWorker();
        }
        Console.WriteLine($"processes: {FindMine().Count}");
        FindMine().Single(process => process.Id != receiver.ProcessId).Kill();
        Thread.Sleep(4000);
        Console.WriteLine($"worker closed: told {hasTold}, left {FindMine().Count}");
        receiver.Start();
        Thread.Sleep(3000);
        Console.WriteLine($"started again: {receiver.Running}, {FindMine().Count} processes");
        // Another Aura opens while the Soloist of the first one is still there.
        using var next = Create();
        next.Start();
        Thread.Sleep(4000);
        Console.WriteLine(
            $"after Aura was closed: new one runs {next.Running}, old one {receiver.Running}, "
                + $"{FindMine().Count} processes"
        );
        next.Stop();
        Thread.Sleep(1000);
        // The same as "End task": this process has no chance to close anything.
        using (
            var owner = Process.Start(
                new ProcessStartInfo(Environment.ProcessPath)
                {
                    ArgumentList = { "--soloist-owner", root },
                    CreateNoWindow = true,
                }
            )
        )
        {
            Thread.Sleep(5000);
            Console.WriteLine($"with its owner: {FindMine().Count} processes");
            owner.Kill();
            Thread.Sleep(1500);
        }
        Console.WriteLine($"left after ending the task of the owner: {FindMine().Count}");
        Directory.Delete(root, true);
    }
}
