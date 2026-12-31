namespace Aura;

/// <summary>The controls of the settings, used with the pointer and the keyboard.</summary>
internal sealed partial class MainWindow
{
    private static void TestSettingsControls(Action<bool, string> check, string dir)
    {
        using var window = new MainWindow(true);
        window.ClientSize = new(1170, 1300);
        window.Navigate(Page.Settings);
        using var image = new Bitmap(1170, 1300);
        using var graphics = Graphics.FromImage(image);
        void Open(SettingsScreen.SettingsSection section)
        {
            window.SettingsScreen.Open(section);
            window.DrawWindow(graphics);
        }
        // The bars of a page go from top to bottom. Those of the player come after them.
        void Send(Action<MouseEventArgs> send, Widgets.Slider bar, float value) =>
            send(
                new(
                    MouseButtons.Left,
                    1,
                    (int)(bar.Left + value * bar.Width),
                    (int)(bar.Bounds.Y + bar.Bounds.Height / 2),
                    0
                )
            );

        Open(SettingsScreen.SettingsSection.Playback);
        var fade = window.Widgets.Sliders[0];
        Send(window.OnMouseDown, fade, 0);
        Send(window.OnMouseMove, fade, .74f);
        window.DrawWindow(graphics);
        bool isLive = window.Settings.FadeSeconds == 6;
        Send(window.OnMouseMove, fade, .5f);
        Send(window.OnMouseUp, fade, .5f);
        check(
            isLive && window.Settings.FadeSeconds == 4 && window.Player.SleepMinutes == 0,
            "the bar of the fade changes it while it moves, and stops at whole seconds"
        );

        window.DrawWindow(graphics);
        var sleep = window.Widgets.Sliders[1];
        Send(window.OnMouseDown, sleep, 0);
        Send(window.OnMouseMove, sleep, 5 / 9f);
        window.DrawWindow(graphics);
        bool isWaiting = window.Player.SleepMinutes == 0;
        SaveReportSnapshot(window, dir, "settings-sleep-moving", new(1170, 1300));
        Send(window.OnMouseUp, sleep, 5 / 9f);
        check(
            isWaiting && window.Player.SleepMinutes == 30 && window.Settings.FadeSeconds == 4,
            "the sleep timer starts to count when its bar is released"
        );
        window.Player.SetSleepTimer(0);

        Open(SettingsScreen.SettingsSection.Appearance);
        var size = window.Widgets.Sliders[1];
        Send(window.OnMouseDown, size, 1 / 3f);
        Send(window.OnMouseMove, size, 1);
        window.DrawWindow(graphics);
        bool isStill = window.Settings.InterfacePercent == 100;
        Send(window.OnMouseUp, size, 1);
        check(
            isStill && window.Settings.InterfacePercent == 125,
            "the interface does not change its size under the pointer"
        );
        window.ChangeSetting(() => window.Settings.InterfacePercent = 100);

        window.ClientSize = new(1170, 1300);
        Open(SettingsScreen.SettingsSection.Playback);
        window.Widgets.FocusedArea = window.Widgets.HitAreas.FindIndex(area =>
            area.Bounds == window.Widgets.Sliders[0].Bounds
        );
        var message = new Message();
        window.ProcessCmdKey(ref message, Keys.Enter);
        check(
            window.Settings.FadeSeconds == 5,
            "with the keyboard, each press moves a bar one stop"
        );
        window.Widgets.FocusedArea = -1;

        window.ReportScreen.Open(ReportScreen.ReportTopic.Idea);
        window.ReportScreen.Box.Text = "A sleep timer with stars";
        check(
            window.ReportScreen.GetReport() == "A sleep timer with stars",
            "an idea is sent without the details of a problem"
        );
        SaveReportSnapshot(window, dir, "contact-idea", new(880, 610));

        check(
            Updates.GetFeedWaitMs(0) == Updates.FeedCheckMs
                && Updates.GetFeedWaitMs(1) < Updates.GetFeedWaitMs(2)
                && Updates.GetFeedWaitMs(1) <= 2 * 60 * 1000
                && Updates.GetFeedWaitMs(50) == Updates.FeedCheckMs,
            "a failed look for a new version is soon repeated, but not without end"
        );
        window.Updates.NextFeedCheckAt = NowMs + 15 * 60 * 1000;
        window.Updates.CheckOnReturn(NowMs + 10 * 60 * 1000);
        check(
            window.Updates.NextFeedCheckAt <= NowMs + 11 * 60 * 1000,
            "coming back to the window looks for a new version"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
