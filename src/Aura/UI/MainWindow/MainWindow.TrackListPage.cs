namespace Aura;

internal sealed partial class MainWindow
{
    private void DrawQueuePage()
    {
        const float headerHeight = 88;
        float y = BeginScroll(headerHeight + Upcoming.Count * ScrollStep + 44);
        Canvas.DrawLabel(Translate("Queue"), ContentLeft, y + 12, 500, 52, 38, InkColor, 2);
        TrackListScreen.DrawTrackTable(
            Upcoming,
            ContentLeft,
            y + headerHeight,
            ContentWidth,
            index => RunAndReport(() => PlayFromListAsync(Upcoming[index], Upcoming, index)),
            true
        );
        EndScroll();
        if (Upcoming.Count == 0)
            DrawEmptyState(
                Translate("Your queue is empty"),
                Translate("Choose a song and the music continues."),
                Translate("View my collection"),
                () => Navigate(Spotify.Connected ? Page.Playlists : Page.Settings)
            );
    }
}
