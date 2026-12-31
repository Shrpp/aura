namespace Aura;

/// <summary>
/// The guide of the first day in a real window, to walk through it without an account. It has an
/// empty profile and its own place for Soloist, so it never reaches the installed Aura.
/// </summary>
internal sealed partial class MainWindow
{
    internal static void ShowGuideTour(string language)
    {
        string folder = Path.Combine(DataFolder, "Soloist");
        using var window = new MainWindow(
            true,
            false,
            new SpotifyClient(),
            new SoloistReceiver(folder, Path.Combine(folder, "program", "soloist.exe"))
        );
        window.ChangeSetting(() => window.Settings.Language = language);
        window.Settings.IsGuidePending = true;
        window.Shown += (s, e) =>
        {
            window.GuideScreen.OpenWelcome();
            // The tests keep everything still.
            window.Motion.IsEnabled = true;
            window.Invalidate();
        };
        var keys = new GuideTourKeys(window);
        Application.AddMessageFilter(keys);
        Application.Run(window);
        Application.RemoveMessageFilter(keys);
    }

    /// <summary>Right and left go to the next step and the previous one.</summary>
    private sealed class GuideTourKeys(MainWindow window) : IMessageFilter
    {
        private const int KeyDown = 0x100;

        public bool PreFilterMessage(ref Message m)
        {
            int change =
                m.Msg != KeyDown ? 0
                : (Keys)(int)m.WParam == Keys.Right ? 1
                : (Keys)(int)m.WParam == Keys.Left ? -1
                : 0;
            if (change == 0)
                return false;
            if (window.OpenOverlay != Overlay.Welcome)
                window.GuideScreen.OpenWelcome();
            int last = Enum.GetValues<GuideScreen.GuideStep>().Length - 1;
            int step = Math.Clamp((int)window.GuideScreen.Step + change, 0, last);
            window.StartCrossfade();
            window.GuideScreen.Step = (GuideScreen.GuideStep)step;
            window.LayoutInputs();
            window.Invalidate();
            return true;
        }
    }
}
