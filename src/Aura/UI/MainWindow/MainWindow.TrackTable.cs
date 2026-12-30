namespace Aura;

internal sealed partial class MainWindow
{
    private static string GetQueueCommand(Song track) =>
        "/queue?uri=" + Uri.EscapeDataString(track.Id);

    internal async Task AddToQueueAsync(Song track)
    {
        if (TryAddToPendingQueue([track]))
            Notices.Show(Translate("Added to the queue."), 4);
        else
            await SendPlayerCommandAsync(GetQueueCommand(track), "POST");
    }
}
