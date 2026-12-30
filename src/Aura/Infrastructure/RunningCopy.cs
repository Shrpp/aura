namespace Aura;

/// <summary>
/// Lets a second start of Aura talk to the copy that is already open. Its window may be hidden
/// next to the clock, where other programs cannot find it.
/// </summary>
internal static class RunningCopy
{
    internal const string ExitArgument = "--exit";

    private const string ShowSignal = @"Local\AuraPlayerShow";
    private const string ExitSignal = @"Local\AuraPlayerExit";
    private const uint AnyProcess = uint.MaxValue;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);

    internal static void Notify(bool asksToExit)
    {
        // Windows only lets the program in use bring another one to the front.
        AllowSetForegroundWindow(AnyProcess);
        using var signal = CreateSignal(asksToExit ? ExitSignal : ShowSignal);
        signal.Set();
    }

    /// <summary>Runs an action in the window each time another start asks for it.</summary>
    internal static void Listen(Form window, Action show, Action exit)
    {
        Register(window, ShowSignal, show);
        Register(window, ExitSignal, exit);
    }

    private static void Register(Form window, string name, Action action)
    {
        var signal = CreateSignal(name);
        var registration = ThreadPool.RegisterWaitForSingleObject(
            signal,
            (_, _) =>
            {
                try
                {
                    window.BeginInvoke(action);
                }
                catch (InvalidOperationException)
                {
                    // The window closed at the same time.
                }
            },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false
        );
        window.FormClosed += (s, e) =>
        {
            registration.Unregister(null);
            signal.Dispose();
        };
    }

    private static EventWaitHandle CreateSignal(string name) =>
        new(false, EventResetMode.AutoReset, name);
}
