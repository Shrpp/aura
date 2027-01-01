namespace Aura;

/// <summary>The collection as covers. The other view is a list.</summary>
internal sealed partial class CollectionScreen
{
    private const float TileGap = 22;
    private const float TileTextHeight = 62;
    private int GridColumns => Math.Clamp((int)((ContentWidth + TileGap) / 200), 3, 8);

    private float GridTileSize => (ContentWidth + TileGap) / GridColumns - TileGap;

    internal float GetGridHeight(int count) =>
        (count + GridColumns - 1) / GridColumns * (GridTileSize + TileTextHeight);

    private void DrawCollectionTools(float y)
    {
        Widgets.DrawIconButton(
            Settings.UsesCollectionGrid ? Icons.List : Icons.Grid,
            ContentRight - 14,
            y + 38,
            () =>
            {
                Window.StartCrossfade();
                Window.ChangeSetting(() =>
                    Settings.UsesCollectionGrid = !Settings.UsesCollectionGrid
                );
                Window.ScrollTarget = 0;
            },
            17
        );
        if (Window.Page != Page.Playlists)
            return;
        string label = Translate("New playlist");
        float width = Canvas.MeasureText(label, 14, 1) + 32;
        Widgets.DrawButton(
            label,
            ContentRight - 50 - width,
            y + 20,
            width,
            () => Window.PlaylistEditor.OpenNewPlaylist(),
            false,
            36
        );
    }

    /// <param name="describe">The second line of each tile. Without it, what the item says.</param>
    /// <param name="prepare">Runs for each tile in sight, before drawing it.</param>
    internal void DrawTiles(
        List<MediaItem> items,
        float top,
        Func<int, string> describe = null,
        Action<int> prepare = null
    )
    {
        float size = GridTileSize;
        float rowHeight = size + TileTextHeight;
        for (int i = 0; i < items.Count; i++)
        {
            float y = top + i / GridColumns * rowHeight;
            if (!Window.IsInViewport(y, rowHeight))
                continue;
            prepare?.Invoke(i);
            DrawCollectionTile(
                items[i],
                ContentLeft + i % GridColumns * (size + TileGap),
                y,
                size,
                describe?.Invoke(i) ?? GetItemDetail(items[i])
            );
        }
    }

    private void DrawCollectionTile(MediaItem item, float x, float y, float size, string detail)
    {
        bool isLiked = MainWindow.IsLikedShortcut(item);
        bool isArtist = Window.Page == Page.FollowedArtists;
        var page = GetItemPage();
        bool isHovered = Widgets.AddHitArea(x, y, size, size + 52, () => Window.OpenItem(item));
        var tile = Widgets.HitAreas[^1].Bounds;
        Window.OfferMenu(item, page);
        if (isArtist)
            Window.SearchScreen.DrawRoundCover(item.Cover, x, y, size);
        else
        {
            DrawCover(item.Cover, x, y, size, isLiked ? Icons.HeartFilled : Icons.Library);
            Window.DrawCoverHighlight(x, y, size, isHovered);
        }
        if (tile.Contains(Widgets.Pointer) && !isLiked && !isArtist)
        {
            const float button = 44;
            float buttonX = x + size - button - 10;
            float buttonY = y + size - button - 10;
            Widgets.AddHitArea(buttonX, buttonY, button, button, () =>
                RunAndReport(() => Window.TrackListScreen.PlayWholeListAsync(item, page))
            );
            Canvas.DrawRoundPlayButton(buttonX, buttonY, button);
            DrawMoreButton(item, page, x + size - 27, y + 27);
        }
        int alignment = isArtist ? 1 : 0;
        bool isChanged = Library.Versions.IsChanged(item);
        if (isChanged)
            DrawChangedDot(x + size - 8, y + size + 18, isHovered);
        float nameWidth = size - (isChanged ? 18 : 0);
        Canvas.DrawLabel(item.Name, x, y + size + 7, nameWidth, 21, 15, InkColor, 1, alignment);
        Canvas.DrawLabel(detail, x, y + size + 28, size, 19, 13, MutedColor, 0, alignment);
    }

    private void DrawMoreButton(MediaItem item, Page page, float centerX, float centerY)
    {
        const float size = 34;
        float left = centerX - size / 2;
        float top = centerY - size / 2;
        bool isHovered = Widgets.AddHitArea(left, top, size, size, () =>
            Window.ShowItemMenu(item, page, new(left, top + size + 4))
        );
        int opacity = isHovered ? 225 : 165;
        Canvas.FillShape(left, top, size, size, Color.FromArgb(opacity, Color.Black), size / 2);
        Canvas.DrawIcon(Icons.More, centerX, centerY, 17, OnCoverColor);
        if (isHovered)
            Widgets.SetTooltip(Translate("More options"), centerX, centerY);
    }

    internal Page GetItemPage() =>
        Window.Page switch
        {
            Page.SavedAlbums or Page.Releases => Page.Album,
            Page.FollowedArtists => Page.Artist,
            _ => Page.Playlist,
        };
}
