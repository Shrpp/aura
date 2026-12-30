namespace Aura;

/// <summary>
/// Holds a part of the state of the application and the orders that change it. It never draws, and
/// it only knows the rest of Aura through its host.
/// </summary>
internal abstract class AppService(IAppHost host)
{
    protected IAppHost Host { get; } = host;

    protected AppSettings Settings => Host.Settings;
    protected SpotifyClient Spotify => Host.Spotify;
    protected SoloistReceiver Receiver => Host.Receiver;
    protected Library Library => Host.Library;
    protected LikedSongs LikedSongs => Host.LikedSongs;
    protected AudioOutput Output => Host.Output;
    protected bool IsTestMode => Host.IsTestMode;
    protected bool IsClosed => Host.IsClosed;

    protected void Invalidate() => Host.Invalidate();

    protected void RunAndReport(Func<Task> action) => Host.RunAndReport(action);

    protected void ShowToast(string message, int seconds = 5) => Host.ShowToast(message, seconds);
}
