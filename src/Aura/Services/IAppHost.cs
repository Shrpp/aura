namespace Aura;

/// <summary>
/// What the services ask of the application. The window answers in the app, and the tests can
/// answer without a window.
/// </summary>
internal interface IAppHost
{
    AppSettings Settings { get; }
    SpotifyClient Spotify { get; }
    SoloistReceiver Receiver { get; }
    Library Library { get; }
    LikedSongs LikedSongs { get; }
    AudioOutput Output { get; }
    bool IsTestMode { get; }

    /// <summary>Aura is closing, so nothing that arrives late matters.</summary>
    bool IsClosed { get; }

    /// <summary>Nobody is looking, so there is less hurry to know what plays.</summary>
    bool IsMinimized { get; }

    /// <summary>Tells the screens that something changed.</summary>
    void Invalidate();

    /// <summary>Runs something that takes time, and shows its error if it fails.</summary>
    void RunAndReport(Func<Task> action);

    void ShowToast(string message, int seconds);
    void HideToast();
    void ShowError(Exception error);

    /// <summary>The user asked for something that needs an account.</summary>
    void AskToSignIn();

    /// <summary>The user has to fix the audio on this PC, or choose another device.</summary>
    void AskForOutput();

    /// <summary>The user pressed play and there is nothing to play.</summary>
    void AskForMusic();

    /// <summary>These covers will be needed soon.</summary>
    void PrepareCovers(IEnumerable<Song> tracks);
}
