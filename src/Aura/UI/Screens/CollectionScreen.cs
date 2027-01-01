namespace Aura;

/// <summary>The playlists, albums and artists of the user, as a list or as covers.</summary>
internal sealed partial class CollectionScreen(MainWindow window) : AppScreen(window)
{
    internal const float IndexTop = 78;
    internal int IndexPreview { get; set; }

    /// <summary>In the list, the cover of the one under the pointer is large beside them.</summary>
    internal void Draw()
    {
        if (!Spotify.Connected && !IsTestMode)
        {
            Window.DrawSignInPrompt();
            return;
        }
        var items = GetCollectionItems();
        bool isGrid = Settings.UsesCollectionGrid;
        float listHeight = isGrid
            ? GetGridHeight(items.Count)
            : items.Count * MainWindow.ScrollStep;
        float y = Window.BeginScroll(ListTop + listHeight + 40);
        DrawTabs(y);
        DrawCollectionTools(y);
        if (HasGroups)
            DrawPlaylistTools(y + IndexTop - 2);
        float previewSize = Math.Clamp(ContentWidth * .27f, 200, 300);
        float width = ContentWidth - previewSize - 48;
        float top = y + ListTop;
        if (isGrid)
            DrawTiles(items, top);
        for (int i = 0; i < items.Count && !isGrid; i++)
            if (Window.IsInViewport(top + i * MainWindow.ScrollStep, MainWindow.ScrollStep))
                DrawIndexRow(items[i], i, top + i * MainWindow.ScrollStep, width);
        if (items.Count == 0 && Window.IsFetching)
            Window.DrawSkeletonRows(top, 6);
        bool isLimited =
            GetCollectionCount() == 0
            && !Window.IsFetching
            && Window.DrawLimitNotice(Window.PageRequestKinds[0], top + listHeight + 24);
        Window.EndScroll();
        if (items.Count == 0 && !Window.IsFetching)
        {
            if (isLimited)
                return;
            if (HasGroups)
                Window.DrawHintText(Translate("There is nothing here yet."), top);
            else
                DrawEmptyCollection();
            return;
        }
        if (items.Count == 0 || isGrid)
            return;
        var preview = items[Math.Clamp(IndexPreview, 0, items.Count - 1)];
        float previewX = ContentRight - previewSize;
        float previewY = MainWindow.TopBarHeight + ListTop;
        DrawCover(
            preview.Cover,
            previewX,
            previewY,
            previewSize,
            MainWindow.IsLikedShortcut(preview) ? Icons.HeartFilled : Icons.Library
        );
        Canvas.DrawLabel(
            preview.Name,
            previewX,
            previewY + previewSize + 14,
            previewSize,
            22,
            15,
            InkColor,
            1
        );
        Canvas.DrawLabel(
            GetItemDetail(preview),
            previewX,
            previewY + previewSize + 37,
            previewSize,
            20,
            13,
            MutedColor
        );
    }

    /// <summary>The parts of the collection. The releases have their own screen.</summary>
    internal void DrawTabs(float y)
    {
        float x = ContentLeft;
        x = Widgets.DrawTab("Playlists", x, y + 20, Window.Page == Page.Playlists, () =>
            Navigate(Page.Playlists)
        );
        x = Widgets.DrawTab(Translate("Albums"), x, y + 20, Window.Page == Page.SavedAlbums, () =>
            Navigate(Page.SavedAlbums)
        );
        x = Widgets.DrawTab(
            Translate("Artists"),
            x,
            y + 20,
            Window.Page == Page.FollowedArtists,
            () => Navigate(Page.FollowedArtists)
        );
        Widgets.DrawTab(Translate("Releases"), x, y + 20, Window.Page == Page.Releases, () =>
            Navigate(Page.Releases)
        );
    }

    internal MediaItem LikedShortcut => new("", Translate("Liked Songs"), Count: LikedSongs.Total);

    private List<MediaItem> GetCollectionItems() =>
        Window.Page switch
        {
            Page.SavedAlbums => Library.Albums.Items,
            Page.FollowedArtists => Library.Artists.Items,
            _ when Library.Playlists.Items.Count == 0 && Window.PageItems?.IsLoading == true => [],
            _ => GetShownPlaylists(),
        };

    /// <summary>What Spotify answered, without the shortcut to Liked.</summary>
    private int GetCollectionCount() => Window.PageItems.Items.Count;

    private string GetItemDetail(MediaItem item)
    {
        string count = item.Count > 0 ? MainWindow.FormatTrackCount(item.Count) : "";
        return item.Info == "" ? count
            : count == "" ? item.Info
            : item.Info + "   ·   " + count;
    }

    private void DrawIndexRow(MediaItem item, int index, float y, float width)
    {
        bool isHovered = Widgets.AddHitArea(ContentLeft, y, width, MainWindow.ScrollStep, () =>
            Window.OpenItem(item)
        );
        Window.OfferMenu(item, GetItemPage());
        if ((isHovered || Widgets.IsLastAreaFocused) && IndexPreview != index)
        {
            IndexPreview = index;
            Invalidate();
        }
        bool isSelected = IndexPreview == index;
        float hover = isSelected ? 1 : Widgets.GetHoverAmount(isHovered);
        Window.DrawRowHighlight(ContentLeft, y, width, MainWindow.ScrollStep, .08f * hover);
        const float coverSize = 42;
        float coverY = y + (MainWindow.ScrollStep - coverSize) / 2;
        float coverX = ContentLeft + 8;
        if (Window.Page == Page.FollowedArtists)
            Window.SearchScreen.DrawRoundCover(item.Cover, coverX, coverY, coverSize);
        else
            DrawCover(
                item.Cover,
                coverX,
                coverY,
                coverSize,
                MainWindow.IsLikedShortcut(item) ? Icons.HeartFilled : Icons.Library
            );
        float textX = coverX + coverSize + 16;
        float textWidth = ContentLeft + width - 94 - textX;
        bool hasDetail = item.Info != "";
        Canvas.DrawLabel(
            item.Name,
            textX,
            hasDetail ? y + 6 : y,
            textWidth,
            hasDetail ? 25 : MainWindow.ScrollStep,
            18,
            InkColor,
            1
        );
        Canvas.DrawLabel(item.Info, textX, y + 31, textWidth, 19, 13, MutedColor);
        if (Library.Versions.IsChanged(item))
            DrawChangedDot(ContentLeft + width - 74, y + MainWindow.ScrollStep / 2, isHovered);
        if (item.Count > 0)
            Canvas.DrawLabel(
                item.Count.ToString("N0", CurrentCulture),
                ContentLeft + width - 74,
                y,
                62,
                MainWindow.ScrollStep,
                14,
                MutedColor,
                0,
                2
            );
    }

    /// <summary>A playlist with changes that the user has not seen.</summary>
    internal void DrawChangedDot(float x, float middle, bool isHovered)
    {
        const float size = 8;
        Canvas.FillRoundedRect(x, middle - size / 2, size, size, ReadyColor, size / 2);
        if (isHovered)
            Widgets.SetTooltip(
                Translate("Changed since you last opened it"),
                x + size / 2,
                middle - 4
            );
    }

    private void DrawEmptyCollection()
    {
        if (Window.Page == Page.FollowedArtists && !Spotify.CanReadFollowed)
            Window.DrawEmptyState(
                Translate("A permission is missing"),
                Translate("Spotify needs your permission to show the artists you follow."),
                Translate("Allow"),
                () => RunAndReport(Window.GuideScreen.RequestSignInAsync)
            );
        else
            Window.DrawEmptyState(
                Window.Page == Page.SavedAlbums
                    ? Translate("No saved albums")
                    : Translate("You don't follow anyone yet"),
                Translate("What you save on Spotify will appear here."),
                Translate("Search"),
                () => Navigate(Page.Search)
            );
    }
}
