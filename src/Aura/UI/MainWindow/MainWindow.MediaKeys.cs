namespace Aura;

internal sealed partial class MainWindow
{
    // With Aura in front, Windows may deliver one key press through both routes.
    private const int RepeatedMediaKeyMs = 250;

    private WindowsMediaControls _mediaControls;
    private MediaCommand _lastMediaCommand;
    private long _lastMediaCommandAt;

    private readonly TaskbarButtons _taskbarButtons = new();

    private void ShowTaskbarButtons() =>
        _taskbarButtons.Show(Player.IsPlaying, Spotify.Connected && Player.CurrentTrack != null);

    private void InitializeMediaControls() =>
        _mediaControls = WindowsMediaControls.TryCreate(Handle, command =>
        {
            if (!IsDisposed && IsHandleCreated)
                BeginInvoke(() => RunMediaCommand(command));
        });

    /// <summary>
    /// Translates a key that Windows sends to the active window. Null if not ours.
    /// </summary>
    private static MediaCommand? GetMediaCommand(int appCommand) =>
        appCommand switch
        {
            11 => MediaCommand.Next,
            12 => MediaCommand.Previous,
            14 => MediaCommand.Toggle,
            46 => MediaCommand.Play,
            47 => MediaCommand.Pause,
            _ => null,
        };

    private void RunMediaCommand(MediaCommand command)
    {
        if (command == MediaCommand.Toggle)
            command = Player.IsPlaying ? MediaCommand.Pause : MediaCommand.Play;
        bool isPlayOrPause = command is MediaCommand.Play or MediaCommand.Pause;
        bool wasPlayOrPause = _lastMediaCommand is MediaCommand.Play or MediaCommand.Pause;
        bool isRepeated =
            NowMs - _lastMediaCommandAt < RepeatedMediaKeyMs
            && (command == _lastMediaCommand || isPlayOrPause && wasPlayOrPause);
        if (isRepeated)
            return;
        _lastMediaCommand = command;
        _lastMediaCommandAt = NowMs;
        if (command == MediaCommand.Next)
            RunAndReport(() => Player.SkipTrackAsync(1));
        else if (command == MediaCommand.Previous)
            RunAndReport(() => Player.SkipTrackAsync(-1));
        else if (Player.IsPlaying != (command == MediaCommand.Play))
            RunAndReport(Player.TogglePlaybackAsync);
    }
}
