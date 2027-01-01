namespace Aura;

/// <summary>The new songs of the artists of the user, right below the mix.</summary>
internal sealed partial class HomeScreen
{
    private static int NewsShown => SpotifyLists.Featured.Length;

    /// <summary>The first day there is nothing saved, so its place waits for the answer.</summary>
    private bool HasNews => ShownReleases.Count > 0 || Window.Releases.IsLoading;

    private void DrawNews(float y)
    {
        DrawSectionTitle(Translate("New from your artists"), y);
        DrawSeeAll(y, Page.Releases);
        y += SectionTitleHeight;
        float size = FeaturedCoverSize;
        var releases = ShownReleases;
        if (releases.Count == 0)
            for (int i = 0; i < NewsShown; i++)
                Canvas.FillGlass(
                    ContentLeft + i * (size + FeaturedGap),
                    y,
                    size,
                    size,
                    .06f,
                    GetCoverRadius(size)
                );
        var songs = releases.Select(release => release.Song).OfType<Song>().ToList();
        for (int i = 0; i < releases.Count; i++)
        {
            var (album, date, song) = releases[i];
            float x = ContentLeft + i * (size + FeaturedGap);
            // Until its song is known, the release plays and opens as an album.
            Task PlayAsync() =>
                song == null
                    ? Window.TrackListScreen.PlayWholeListAsync(album, Page.Album)
                    : Player.PlaySourceAsync(
                        new(Translate("New from your artists"), null, songs),
                        songs.IndexOf(song)
                    );
            bool isHovered = Widgets.AddHitArea(x, y, size, size + FeaturedLabelHeight - 4, () =>
            {
                if (song == null)
                    Navigate(Page.Album, album);
                else
                    RunAndReport(PlayAsync);
            });
            if (song == null)
                Window.OfferMenu(album, Page.Album);
            else
                Window.OfferMenu(song);
            DrawFeaturedCover(
                album.Cover,
                song?.Title ?? album.Name,
                (song?.PrimaryArtist ?? album.Info)
                    + "   ·   "
                    + DescribeReleaseDate(date, DateTime.Today),
                x,
                y,
                isHovered,
                PlayAsync
            );
        }
    }

    internal static string DescribeReleaseDate(DateTime date, DateTime today)
    {
        int days = (today - date).Days;
        return days <= 0 ? Translate("Today")
            : days == 1 ? Translate("Yesterday")
            : days < 14 ? string.Format(Translate("{0} days ago"), days)
            : date.ToString("d MMM", CurrentCulture);
    }
}
