namespace Aura;

internal sealed partial class MainWindow
{
    private void TestMediaKeys(Action<bool, string> check)
    {
        check(
            GetMediaCommand(11) == MediaCommand.Next
                && GetMediaCommand(12) == MediaCommand.Previous
                && GetMediaCommand(14) == MediaCommand.Toggle
                && GetMediaCommand(8) == null,
            "media keys are recognised and other keys are left alone"
        );
        FakePlaybackServer server = new FakePlaybackServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Player.CurrentTrack = new("spotify:track:a", "A", "Artist", 180000);
        window.Player.IsPlaying = true;
        // The same press through both routes: Windows controls and active window.
        window.RunMediaCommand(MediaCommand.Pause);
        window.RunMediaCommand(MediaCommand.Toggle);
        check(!window.Player.IsPlaying, "one press of the pause key is not applied twice");
        window._lastMediaCommandAt = 0;
        window.RunMediaCommand(MediaCommand.Toggle);
        check(window.Player.IsPlaying, "the next press resumes");
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
