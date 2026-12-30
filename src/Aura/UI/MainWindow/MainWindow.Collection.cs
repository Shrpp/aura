namespace Aura;

internal sealed partial class MainWindow
{
    private const float IndexTop = 78;

    private readonly List<MediaItem> _savedAlbums = [];
    private readonly List<MediaItem> _followedArtists = [];
    private int _indexPreview;

    /// <summary>Large names, with the cover of the one under the pointer beside them.</summary>
    private void DrawCollectionPage()
    {
        if (!_spotify.Connected && !_isTestMode)
        {
            DrawSignInPrompt();
            return;
        }
        var items = GetCollectionItems();
        bool isGrid = _settings.UsesCollectionGrid;
        float listHeight = isGrid ? GetGridHeight(items.Count) : items.Count * ScrollStep;
        float y = BeginScroll(IndexTop + listHeight + 40);
        float x = _contentLeft;
        x = _widgets.DrawTab("Playlists", x, y + 20, _page == Page.Playlists, () =>
            Navigate(Page.Playlists)
        );
        x = _widgets.DrawTab(Translate("Albums"), x, y + 20, _page == Page.SavedAlbums, () =>
            Navigate(Page.SavedAlbums)
        );
        _widgets.DrawTab(Translate("Artists"), x, y + 20, _page == Page.FollowedArtists, () =>
            Navigate(Page.FollowedArtists)
        );
        DrawCollectionTools(y);
        float previewSize = Math.Clamp(_contentWidth * .27f, 200, 300);
        float width = _contentWidth - previewSize - 48;
        float top = y + IndexTop;
        if (isGrid)
            DrawCollectionGrid(items, top);
        for (int i = 0; i < items.Count && !isGrid; i++)
            if (IsInViewport(top + i * ScrollStep, ScrollStep))
                DrawIndexRow(items[i], i, top + i * ScrollStep, width);
        if (items.Count == 0 && IsFetching)
            DrawSkeletonRows(top, 6);
        bool isLimited =
            GetCollectionCount() == 0
            && !IsFetching
            && DrawLimitNotice(PageRequestKinds[0], top + listHeight + 24);
        EndScroll();
        if (items.Count == 0 && !IsFetching)
        {
            if (isLimited)
                return;
            DrawEmptyCollection();
            return;
        }
        if (items.Count == 0 || isGrid)
            return;
        var preview = items[Math.Clamp(_indexPreview, 0, items.Count - 1)];
        float previewX = _contentRight - previewSize;
        float previewY = TopBarHeight + IndexTop;
        DrawCover(
            preview.Cover,
            previewX,
            previewY,
            previewSize,
            IsLikedShortcut(preview) ? Icons.HeartFilled : Icons.Library
        );
        _canvas.DrawLabel(
            preview.Name,
            previewX,
            previewY + previewSize + 14,
            previewSize,
            22,
            15,
            InkColor,
            1
        );
        _canvas.DrawLabel(
            GetItemDetail(preview),
            previewX,
            previewY + previewSize + 37,
            previewSize,
            20,
            13,
            MutedColor
        );
    }

    private static bool IsLikedShortcut(MediaItem item) => item.Id == "";

    /// <summary>Liked goes first because it behaves like one more playlist.</summary>
    private MediaItem LikedShortcut => new("", Translate("Liked Songs"), Count: _likedTotal);

    private List<MediaItem> GetCollectionItems() =>
        _page switch
        {
            Page.SavedAlbums => _savedAlbums,
            Page.FollowedArtists => _followedArtists,
            _ when _playlists.Count == 0 && _isLoadingPlaylists => [],
            _ => [LikedShortcut, .. _playlists],
        };

    /// <summary>What Spotify answered, without the shortcut to Liked.</summary>
    private int GetCollectionCount() =>
        _page switch
        {
            Page.SavedAlbums => _savedAlbums.Count,
            Page.FollowedArtists => _followedArtists.Count,
            _ => _playlists.Count,
        };

    private string GetItemDetail(MediaItem item)
    {
        string count = item.Count > 0 ? FormatTrackCount(item.Count) : "";
        return item.Info == "" ? count
            : count == "" ? item.Info
            : item.Info + "   ·   " + count;
    }

    private static string FormatTrackCount(int count) =>
        count == 1
            ? Translate("1 song")
            : count.ToString("N0", CurrentCulture) + " " + Translate("songs");

    private void OpenItem(MediaItem item)
    {
        if (IsLikedShortcut(item))
            Navigate(Page.Liked);
        else if (_page == Page.FollowedArtists)
            OpenArtist(item);
        else
            Navigate(GetItemPage(), item);
    }

    private void DrawIndexRow(MediaItem item, int index, float y, float width)
    {
        bool isHovered = _widgets.AddHitArea(_contentLeft, y, width, ScrollStep, () =>
            OpenItem(item)
        );
        OfferMenu(item, GetItemPage());
        if ((isHovered || _widgets.IsLastAreaFocused) && _indexPreview != index)
        {
            _indexPreview = index;
            Invalidate();
        }
        bool isSelected = _indexPreview == index;
        float hover = isSelected ? 1 : _widgets.GetHoverAmount(isHovered);
        DrawRowHighlight(_contentLeft, y, width, ScrollStep, .08f * hover);
        _canvas.DrawLabel(
            item.Name,
            _contentLeft + 6 * hover,
            y,
            width - 80,
            ScrollStep,
            26,
            BlendRgb(Shade(0x9c9c9c), InkColor, hover),
            1
        );
        if (item.Count > 0)
            _canvas.DrawLabel(
                item.Count.ToString("N0", CurrentCulture),
                _contentLeft + width - 74,
                y,
                74,
                ScrollStep,
                14,
                MutedColor,
                0,
                2
            );
    }

    private void DrawSignInPrompt() =>
        DrawEmptyState(
            Translate("Connect your account"),
            Translate("Sign in to Spotify to see your library and devices."),
            Translate("Connect Spotify"),
            () => OpenWelcome()
        );

    private void DrawEmptyCollection()
    {
        if (_page == Page.FollowedArtists && !_spotify.CanReadFollowed)
            DrawEmptyState(
                Translate("A permission is missing"),
                Translate("Spotify needs your permission to show the artists you follow."),
                Translate("Allow"),
                () => RunAndReport(RequestSignInAsync)
            );
        else
            DrawEmptyState(
                _page == Page.SavedAlbums
                    ? Translate("No saved albums")
                    : Translate("You don't follow anyone yet"),
                Translate("What you save on Spotify will appear here."),
                Translate("Search"),
                () => Navigate(Page.Search)
            );
    }

    private void DrawDevicesPage()
    {
        if (!_spotify.Connected && !_isTestMode)
        {
            DrawSignInPrompt();
            return;
        }
        const float top = 156;
        float y = BeginScroll(top - TopBarHeight + _devices.Count * 64 + 120);
        _canvas.DrawLabel(Translate("Devices"), _contentLeft, y + 12, 500, 52, 38, InkColor, 2);
        _widgets.DrawIconButton(Icons.Refresh, _contentRight - 14, y + 40, () =>
            RunAndReport(RefreshDevicesAsync)
        );
        y += top - TopBarHeight;
        foreach (MediaItem device in _devices)
        {
            bool isActive = device.Id == _activeDeviceId;
            bool isHovered = _widgets.AddHitArea(_contentLeft, y, _contentWidth, 64, () =>
                RunAndReport(() => SelectOutputAsync(device))
            );
            float hover = _widgets.GetHoverAmount(isHovered);
            DrawRowHighlight(_contentLeft, y, _contentWidth, 64, .05f + .05f * hover);
            _canvas.DrawIcon(
                device.Name == SoloistReceiver.DeviceName ? Icons.Computer : Icons.Devices,
                _contentLeft + 22,
                y + 32,
                20,
                isActive ? ReadyColor : InkColor
            );
            _canvas.DrawLabel(
                device.Name,
                _contentLeft + 58,
                y + 10,
                _contentWidth - 130,
                24,
                17,
                InkColor,
                1
            );
            _canvas.DrawLabel(
                device.Info,
                _contentLeft + 58,
                y + 34,
                _contentWidth - 130,
                20,
                13,
                MutedColor
            );
            if (isActive)
                _canvas.DrawIcon(Icons.CheckMark, _contentRight - 22, y + 32, 15, ReadyColor);
            y += 64;
        }
        if (_devices.Count == 0 && _isScanningDevices)
            DrawSkeletonRows(y, 3);
        else if (_devices.Count == 0)
            _canvas.DrawLabel(
                Translate("Link Aura PC to Spotify from your phone the first time."),
                _contentLeft,
                y,
                _contentWidth,
                40,
                15,
                MutedColor
            );
        if (_devices.Count > 0 || !_isScanningDevices)
            _widgets.DrawButton(
                Translate("Audio on this PC"),
                _contentLeft,
                y + (_devices.Count == 0 ? 56 : 26),
                178,
                OpenLocalAudio,
                false
            );
        EndScroll();
    }
}
