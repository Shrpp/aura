namespace Aura;

/// <summary>
/// Several songs of a list at once. Ctrl adds one, Shift adds all up to there, and with a
/// selection a plain click also adds or removes, so that no music starts by accident.
/// </summary>
internal sealed partial class MainWindow
{
    internal async Task AddToQueueAsync(List<Song> tracks)
    {
        var added = tracks.Take(TrackListScreen.MaxQueuedAtOnce).ToList();
        if (added.Count == 0)
            return;
        if (!TryAddToPendingQueue(added))
        {
            // Only the last one reads the queue again.
            foreach (var track in added.SkipLast(1))
                await TransmitCommandAsync(GetQueueCommand(track), "POST", null);
            await SendPlayerCommandAsync(GetQueueCommand(added[^1]), "POST");
        }
        if (added.Count > 1)
            Notices.Show(string.Format(Translate("{0} songs added to the queue."), added.Count), 4);
    }
}
