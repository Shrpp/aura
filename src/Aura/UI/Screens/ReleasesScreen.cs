namespace Aura;

/// <summary>What the artists of the user released lately, by date.</summary>
internal sealed class ReleasesScreen(MainWindow window) : AppScreen(window)
{
    private const float GroupTitleHeight = 44;
    private const float NoteHeight = 30;
    private ReleaseReader Releases => Window.Releases;

    internal void Load()
    {
        int sessionEpoch = Spotify.SessionEpoch;
        RunAndReport(() =>
            Releases.LoadForPageAsync(() => !IsDisposed && sessionEpoch == Spotify.SessionEpoch)
        );
    }

    internal static List<(string Title, List<ReleaseReader.Release> Items)> Group(
        IEnumerable<ReleaseReader.Release> releases,
        DateTime today
    ) =>
        releases
            .GroupBy(release =>
                (today - release.Date).Days switch
                {
                    < 7 => Translate("Last 7 days"),
                    < 30 => Translate("Last 30 days"),
                    _ => Translate("Earlier"),
                }
            )
            .Select(group => (group.Key, group.ToList()))
            .ToList();

    internal void Draw()
    {
        if (!Spotify.Connected && !IsTestMode)
        {
            Window.DrawSignInPrompt();
            return;
        }
        var collection = Window.CollectionScreen;
        var groups = Group(Releases.Items, DateTime.Today);
        bool isPartial = Releases.CheckedCount < Releases.ArtistCount;
        float height = groups.Sum(group =>
            GroupTitleHeight + collection.GetGridHeight(group.Items.Count)
        );
        float y = Window.BeginScroll(
            CollectionScreen.IndexTop + (isPartial ? NoteHeight : 0) + height + 40
        );
        collection.DrawTabs(y);
        y += CollectionScreen.IndexTop;
        if (isPartial)
        {
            Canvas.DrawLabel(
                string.Format(
                    Translate("{0} of {1} artists checked. Aura looks at a few more each day."),
                    Releases.CheckedCount,
                    Releases.ArtistCount
                ),
                ContentLeft,
                y,
                ContentWidth,
                20,
                13,
                MutedColor
            );
            y += NoteHeight;
        }
        foreach (var (title, items) in groups)
        {
            Window.HomeScreen.DrawSectionTitle(title, y);
            y += GroupTitleHeight;
            collection.DrawTiles(items.Select(release => release.Album).ToList(), y, i =>
                items[i].Album.Info
                + "   ·   "
                + HomeScreen.DescribeReleaseDate(items[i].Date, DateTime.Today)
            );
            y += collection.GetGridHeight(items.Count);
        }
        bool isEmpty = groups.Count == 0;
        if (isEmpty && Releases.IsLoading)
            Window.DrawSkeletonRows(y, 6);
        bool isLimited =
            isEmpty
            && !Releases.IsLoading
            && Window.DrawLimitNotice(MainWindow.ArtistAlbumsKind, y + 24);
        Window.EndScroll();
        if (isEmpty && !isLimited && !Releases.IsLoading)
            DrawEmpty();
    }

    private void DrawEmpty()
    {
        if (!Spotify.CanReadFollowed && !IsTestMode)
            Window.DrawEmptyState(
                Translate("A permission is missing"),
                Translate("Spotify needs your permission to show the artists you follow."),
                Translate("Allow"),
                () => RunAndReport(Window.GuideScreen.RequestSignInAsync)
            );
        else
            Window.DrawEmptyState(
                Translate("Nothing new yet"),
                Translate("Follow more artists to see here what they release."),
                Translate("Search"),
                () => Navigate(Page.Search)
            );
    }
}
