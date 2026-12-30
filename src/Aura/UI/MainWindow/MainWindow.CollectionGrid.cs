namespace Aura;

/// <summary>The collection as covers. The other view is the list of large names.</summary>
internal sealed partial class MainWindow
{
    private const float TileGap = 22;
    private const float TileTextHeight = 62;

    private int GridColumns => Math.Clamp((int)((_contentWidth + TileGap) / 200), 3, 8);

    private float GridTileSize => (_contentWidth + TileGap) / GridColumns - TileGap;

    private float GetGridHeight(int count) =>
        (count + GridColumns - 1) / GridColumns * (GridTileSize + TileTextHeight);

    private void DrawCollectionTools(float y)
    {
        _widgets.DrawIconButton(
            _settings.UsesCollectionGrid ? Icons.List : Icons.Grid,
            _contentRight - 14,
            y + 38,
            () =>
            {
                StartCrossfade();
                ChangeSetting(() => _settings.UsesCollectionGrid = !_settings.UsesCollectionGrid);
                _scroll = 0;
            },
            17
        );
        if (_page != Page.Playlists)
            return;
        string label = Translate("New playlist");
        float width = _canvas.MeasureText(label, 14, 1) + 32;
        _widgets.DrawButton(
            label,
            _contentRight - 50 - width,
            y + 20,
            width,
            () => OpenNewPlaylist(),
            false,
            36
        );
    }

    private void DrawCollectionGrid(List<MediaItem> items, float top)
    {
        float size = GridTileSize;
        float rowHeight = size + TileTextHeight;
        for (int i = 0; i < items.Count; i++)
        {
            float y = top + i / GridColumns * rowHeight;
            if (IsInViewport(y, rowHeight))
                DrawCollectionTile(
                    items[i],
                    _contentLeft + i % GridColumns * (size + TileGap),
                    y,
                    size
                );
        }
    }

    private void DrawCollectionTile(MediaItem item, float x, float y, float size)
    {
        bool isLiked = IsLikedShortcut(item);
        bool isArtist = _page == Page.FollowedArtists;
        var page = GetItemPage();
        bool isHovered = _widgets.AddHitArea(x, y, size, size + 52, () => OpenItem(item));
        var tile = _widgets.HitAreas[^1].Bounds;
        OfferMenu(item, page);
        if (isArtist)
            DrawRoundCover(item.Cover, x, y, size);
        else
        {
            DrawCover(item.Cover, x, y, size, isLiked ? Icons.HeartFilled : Icons.Library);
            DrawCoverHighlight(x, y, size, isHovered);
        }
        if (tile.Contains(_widgets.Pointer) && !isLiked && !isArtist)
        {
            const float button = 44;
            float buttonX = x + size - button - 10;
            float buttonY = y + size - button - 10;
            _widgets.AddHitArea(buttonX, buttonY, button, button, () =>
                RunAndReport(() => PlayWholeListAsync(item, page))
            );
            _canvas.DrawRoundPlayButton(buttonX, buttonY, button);
        }
        int alignment = isArtist ? 1 : 0;
        _canvas.DrawLabel(item.Name, x, y + size + 7, size, 21, 15, InkColor, 1, alignment);
        _canvas.DrawLabel(
            GetItemDetail(item),
            x,
            y + size + 28,
            size,
            19,
            13,
            MutedColor,
            0,
            alignment
        );
    }

    private Page GetItemPage() =>
        _page switch
        {
            Page.SavedAlbums => Page.Album,
            Page.FollowedArtists => Page.Artist,
            _ => Page.Playlist,
        };
}
