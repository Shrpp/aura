namespace Aura;

internal sealed partial class HomeScreen
{
    private const float FeaturedLabelHeight = 50;
    private const float FeaturedGap = 18;

    // The same row as the lists of Spotify.
    private static int SuggestionsShown => SpotifyLists.Featured.Length;

    // Covers of the editorial playlists change with each edition, so they are read every time.
    internal Dictionary<string, string> FeaturedCovers { get; } = [];
    private float FeaturedCoverSize =>
        (ContentWidth - FeaturedGap * (SpotifyLists.Featured.Length - 1))
        / SpotifyLists.Featured.Length;

    private float FeaturedHeight =>
        SectionTitleHeight + FeaturedCoverSize + FeaturedLabelHeight + SectionGap;

    private static float GetCountriesHeight(int columns) =>
        SectionTitleHeight
        + (SpotifyLists.Countries.Length + columns - 1) / columns * ShortcutHeight
        + SectionGap;

    private readonly HashSet<string> _requestedCovers = [];
    private readonly SemaphoreSlim _coverTurns = new(4);

    private void LoadFeaturedCovers()
    {
        // The ones that failed or are old have another chance.
        _requestedCovers.Clear();
        foreach (var item in SpotifyLists.Featured)
            RequestCover(item);
    }

    /// <summary>Asks once for the cover of a playlist of Spotify, a few at a time.</summary>
    internal void RequestCover(MediaItem item)
    {
        if (item.Cover == "" && !IsTestMode && _requestedCovers.Add(item.Id))
            RunAndReport(() => LoadCoverAsync(item.Id));
    }

    private async Task LoadCoverAsync(string id)
    {
        await _coverTurns.WaitAsync();
        try
        {
            FeaturedCovers[id] = await SpotifyClient.GetPlaylistCoverAsync(id);
            if (!IsDisposed)
                Invalidate();
        }
        catch (Exception ex)
            when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            // The playlist still works without its cover.
        }
        finally
        {
            _coverTurns.Release();
        }
    }

    /// <summary>Texts follow the language, and the cover is the latest one known.</summary>
    internal MediaItem Localize(MediaItem item) =>
        item with
        {
            Name = Translate(item.Name),
            Info = Translate(item.Info),
            Cover = FeaturedCovers.GetValueOrDefault(item.Id, item.Cover),
        };

    private void DrawFeatured(float y)
    {
        DrawSectionTitle(Translate("Trending"), y);
        DrawSeeAll(y, Page.SpotifyLists);
        y += SectionTitleHeight;
        float size = FeaturedCoverSize;
        for (int i = 0; i < SpotifyLists.Featured.Length; i++)
        {
            var item = Localize(SpotifyLists.Featured[i]);
            float x = ContentLeft + i * (size + FeaturedGap);
            bool isHovered = Widgets.AddHitArea(x, y, size, size + FeaturedLabelHeight - 4, () =>
                Navigate(Page.Playlist, item)
            );
            Window.OfferMenu(item, Page.Playlist);
            DrawFeaturedCover(item.Cover, item.Name, item.Info, x, y, isHovered, () =>
                Window.TrackListScreen.PlayWholeListAsync(item, Page.Playlist)
            );
        }
    }

    private void DrawSeeAll(float y, Page page)
    {
        string all = Translate("See all");
        Window.GuideScreen.DrawTextLink(
            all,
            ContentRight - Canvas.MeasureText(all, 13, 1),
            y + 3,
            () => Navigate(page)
        );
    }

    /// <summary>Pressing a song plays it, and the others of the row follow.</summary>
    private void DrawSuggestions(float y)
    {
        DrawSectionTitle(Translate("Songs to discover"), y);
        y += SectionTitleHeight;
        float size = FeaturedCoverSize;
        var songs = ShownSuggestions;
        for (int i = 0; i < songs.Count; i++)
        {
            int index = i;
            Song song = songs[i];
            float x = ContentLeft + i * (size + FeaturedGap);
            Task PlayAsync() =>
                Player.PlaySourceAsync(new(Translate("Songs to discover"), null, songs), index);
            bool isHovered = Widgets.AddHitArea(x, y, size, size + FeaturedLabelHeight - 4, () =>
                RunAndReport(PlayAsync)
            );
            Window.OfferMenu(song);
            DrawFeaturedCover(song.Cover, song.Title, song.Artist, x, y, isHovered, PlayAsync);
        }
    }

    private void DrawFeaturedCover(
        string cover,
        string name,
        string info,
        float x,
        float y,
        bool isHovered,
        Func<Task> play
    )
    {
        float size = FeaturedCoverSize;
        DrawCover(cover, x, y, size);
        Window.DrawCoverHighlight(x, y, size, isHovered);
        if (isHovered)
        {
            const float button = 44;
            float buttonX = x + size - button - 8;
            float buttonY = y + size - button - 8;
            Widgets.AddHitArea(buttonX, buttonY, button, button, () => RunAndReport(play));
            Canvas.DrawRoundPlayButton(buttonX, buttonY, button);
        }
        Canvas.DrawLabel(name, x, y + size + 7, size, 21, 15, InkColor, 1);
        Canvas.DrawLabel(info, x, y + size + 28, size, 19, 13, MutedColor);
    }

    private void DrawCountries(float y, int columns)
    {
        DrawSectionTitle(Translate("Top 50 by country"), y);
        DrawShortcuts(
            SpotifyLists.Countries.Select(Localize).ToList(),
            columns,
            y + SectionTitleHeight
        );
    }
}
