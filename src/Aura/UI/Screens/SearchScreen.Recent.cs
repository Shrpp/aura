namespace Aura;

/// <summary>
/// Offers again what the user opened from Search. A song plays at once, and an artist or a playlist
/// opens its page, without searching again.
/// </summary>
internal sealed partial class SearchScreen
{
    internal const int MaxRecentSearches = 20;
    private const float RecentSearchHeight = 60;
    private const float RecentCoverSize = 46;
    internal List<RecentSearch> Recent { get; set; }
    private static string RecentSearchesFile => ServiceSecret.GetFile("searches");

    internal List<RecentSearch> RecentSearches => Recent ??= ReadRecentSearches();

    private static List<RecentSearch> ReadRecentSearches()
    {
        string text = ServiceSecret.Read(RecentSearchesFile);
        return text == "" ? [] : RecentSearch.ParseList(text);
    }

    /// <summary>Keeps the text, when Enter was pressed.</summary>
    internal void Remember() => RememberFound(new(SubmittedQuery));

    /// <summary>Keeps what was opened from the results, which says more than the text.</summary>
    internal void RememberFound(RecentSearch found)
    {
        if (Window.Page != Page.Search || SubmittedQuery == "")
            return;
        RecentSearches.RemoveAll(new RecentSearch(SubmittedQuery).IsSameAs);
        MoveToTop(found);
    }

    private void MoveToTop(RecentSearch search)
    {
        RecentSearches.RemoveAll(search.IsSameAs);
        RecentSearches.Insert(0, search);
        if (RecentSearches.Count > MaxRecentSearches)
            RecentSearches.RemoveAt(MaxRecentSearches);
        SaveRecentSearches();
    }

    private void ForgetSearch(RecentSearch search)
    {
        RecentSearches.Remove(search);
        SaveRecentSearches();
    }

    internal void ForgetRecent()
    {
        RecentSearches.Clear();
        ServiceSecret.Delete(RecentSearchesFile);
    }

    private void SaveRecentSearches()
    {
        try
        {
            ServiceSecret.Save(RecentSearchesFile, JsonSerializer.Serialize(RecentSearches));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // They still work until Aura closes.
        }
    }

    internal void OpenRecent(RecentSearch search)
    {
        MoveToTop(search);
        if (search.Song != null)
            RunAndReport(() =>
                Window.TrackListScreen.PlayFromListAsync(search.Song, [search.Song], 0)
            );
        else if (search.Artist != null)
            Window.OpenArtist(search.Artist);
        else if (search.Album != null)
            Navigate(Page.Album, search.Album);
        else if (search.Playlist != null)
            Navigate(Page.Playlist, FindLatest(search.Playlist));
        else
        {
            Window.InputBox.Text = search.Text;
            Window.InputBox.SelectionStart = search.Text.Length;
            Window.InputBox.Focus();
        }
    }

    /// <summary>Its name and cover may have changed since then.</summary>
    private MediaItem FindLatest(MediaItem playlist) =>
        Library.Playlists.Items.Find(known => known.Id == playlist.Id) ?? playlist;

    private void DrawRecentSearches(float y)
    {
        Window.HomeScreen.DrawSectionTitle(Translate("Recent searches"), y);
        string clear = Translate("Clear all");
        Window.GuideScreen.DrawTextLink(
            clear,
            ContentRight - Canvas.MeasureText(clear, 13, 1),
            y + 3,
            ForgetRecent
        );
        y += HomeScreen.SectionTitleHeight;
        foreach (var search in RecentSearches)
        {
            if (Window.IsInViewport(y, RecentSearchHeight))
                DrawRecentSearch(search, y);
            y += RecentSearchHeight;
        }
    }

    private void DrawRecentSearch(RecentSearch search, float y)
    {
        bool isHovered = Widgets.AddHitArea(ContentLeft, y, ContentWidth, RecentSearchHeight, () =>
            OpenRecent(search)
        );
        float hover = Widgets.GetHoverAmount(isHovered);
        Window.DrawRowHighlight(ContentLeft, y, ContentWidth, RecentSearchHeight, .08f * hover);

        float middle = y + RecentSearchHeight / 2;
        float coverTop = middle - RecentCoverSize / 2;
        RectangleF row = new(ContentLeft, y, ContentWidth, RecentSearchHeight);
        string name = search.Text;
        string detail = Translate("Search");
        bool isPlaying = false;
        if (search.Song != null)
        {
            name = search.Song.Title;
            detail = Translate("Song") + "   ·   " + search.Song.Artist;
            isPlaying = Player.CurrentTrack?.Id == search.Song.Id;
            DrawCover(search.Song.Cover, ContentLeft, coverTop, RecentCoverSize);
            if (isHovered)
                Window.DrawPlayOverlay(ContentLeft, coverTop, RecentCoverSize);
            else if (isPlaying)
                Window.DrawCurrentOverlay(ContentLeft, coverTop, RecentCoverSize);
            Window.MenuTargets.Add((row, new(search.Song)));
        }
        else if (search.Artist != null)
        {
            name = search.Artist.Name;
            detail = Translate("Artist");
            DrawRoundCover(search.Artist.Cover, ContentLeft, coverTop, RecentCoverSize);
            Window.MenuTargets.Add((row, new(null, search.Artist, Page.Artist)));
        }
        else if (search.Album != null)
        {
            name = search.Album.Name;
            detail = Translate("Album") + "   ·   " + search.Album.Info;
            DrawCover(search.Album.Cover, ContentLeft, coverTop, RecentCoverSize, Icons.Album);
            Window.MenuTargets.Add((row, new(null, search.Album, Page.Album)));
        }
        else if (search.Playlist != null)
        {
            var playlist = FindLatest(search.Playlist);
            name = playlist.Name;
            detail = playlist.Info is "" or "Playlist"
                ? "Playlist"
                : "Playlist   ·   " + playlist.Info;
            DrawCover(playlist.Cover, ContentLeft, coverTop, RecentCoverSize, Icons.Library);
            Window.MenuTargets.Add((row, new(null, playlist, Page.Playlist)));
        }
        else
        {
            Canvas.FillGlass(
                ContentLeft,
                coverTop,
                RecentCoverSize,
                RecentCoverSize,
                .06f,
                GetCoverRadius(RecentCoverSize)
            );
            Canvas.DrawIcon(
                Icons.Search,
                ContentLeft + RecentCoverSize / 2,
                middle,
                17,
                MutedColor
            );
        }

        float textX = ContentLeft + RecentCoverSize + 16;
        float textWidth = ContentRight - 48 - textX;
        Canvas.DrawLabel(
            name,
            textX,
            middle - 21,
            textWidth,
            22,
            15,
            isPlaying ? Window.Backdrop.AccentColor : InkColor,
            1
        );
        Canvas.DrawLabel(detail, textX, middle + 1, textWidth, 19, 13, MutedColor);
        Widgets.DrawIconButton(
            Icons.Close,
            ContentRight - 22,
            middle,
            () => ForgetSearch(search),
            10
        );
    }
}
