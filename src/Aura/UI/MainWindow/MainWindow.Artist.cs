namespace Aura;

internal sealed partial class MainWindow
{
    private const int FeaturedTrackCount = 10;
    private const float FeaturedColumnGap = 40;
    private const float RankWidth = 44;

    private enum ReleaseFilter
    {
        All,
        Albums,
        Singles,
    }

    private sealed record ReleaseList(MediaItem[] Items, int Offset, bool HasMore);

    private readonly List<MediaItem> _releases = [];

    // The other filters keep what they loaded, because Spotify limits this request the most.
    private readonly Dictionary<ReleaseFilter, ReleaseList> _otherReleases = [];
    private ReleaseFilter _releaseFilter;
    private string _artistPortraitUrl = "";
    private int _albumOffset;
    private bool _hasMoreAlbums;
    private bool _isLoadingAlbums;
    private Bitmap _artistPhoto;
    private (Bitmap Source, int Width, int Height) _artistPhotoKey;
    private long _artistPhotoShownAt;

    private sealed record ArtistPageState(
        Song[] Songs,
        MediaItem[] Releases,
        string Portrait,
        int Scroll,
        int AlbumOffset,
        bool HasMoreAlbums,
        ReleaseFilter Filter
    );

    private void RestoreArtistPage(ArtistPageState prior)
    {
        _tracks.AddRange(prior.Songs);
        _releases.AddRange(prior.Releases);
        _artistPortraitUrl = prior.Portrait;
        _scroll = prior.Scroll;
        _albumOffset = prior.AlbumOffset;
        _hasMoreAlbums = prior.HasMoreAlbums;
        _releaseFilter = prior.Filter;
        if (_tracks.Count == 0)
            RunAndReport(LoadArtistTracksAsync);
        if (_albumOffset == 0)
            RunAndReport(LoadAlbumsAsync);
    }

    private ArtistPageState SaveArtistPage() =>
        new(
            _tracks.ToArray(),
            _releases.ToArray(),
            _artistPortraitUrl,
            _scroll,
            _albumOffset,
            _hasMoreAlbums || _isLoadingAlbums,
            _releaseFilter
        );

    private void SetReleaseFilter(ReleaseFilter filter)
    {
        if (_releaseFilter == filter)
            return;
        StartCrossfade();
        // A list that was still loading starts again when the user returns to it.
        if (!_isLoadingAlbums)
            _otherReleases[_releaseFilter] = new(_releases.ToArray(), _albumOffset, _hasMoreAlbums);
        _releaseFilter = filter;
        _releases.Clear();
        _albumOffset = 0;
        _hasMoreAlbums = _isLoadingAlbums = false;
        _prefetchGeneration = -1;
        if (_otherReleases.Remove(filter, out var known) && known.Offset > 0)
        {
            _releases.AddRange(known.Items);
            _albumOffset = known.Offset;
            _hasMoreAlbums = known.HasMore;
        }
        else
            RunAndReport(LoadAlbumsAsync);
        Invalidate();
    }

    private static bool IsValidId(string id) =>
        !string.IsNullOrEmpty(id) && Regex.IsMatch(id, "^[a-zA-Z0-9]+$");

    private static string BuildArtistTracksPath(string name, int start = 0) =>
        "search?type=track&limit=10&q="
        + Uri.EscapeDataString("artist:\"" + name.Replace("\"", "") + "\"")
        + "&offset="
        + start;

    private void DrawArtistLink(
        Song track,
        float x,
        float y,
        float width,
        float height,
        float size,
        int? color = null,
        int weight = 0
    )
    {
        bool isHovered =
            IsValidId(track.ArtistId)
            && _widgets.AddHitArea(
                x,
                y,
                Math.Min(width, _canvas.MeasureText(track.Artist, size, weight) + 6),
                height,
                () => OpenArtist(new(track.ArtistId, track.PrimaryArtist))
            );
        _canvas.DrawLabel(
            track.Artist,
            x,
            y,
            width,
            height,
            size,
            isHovered ? InkColor : color ?? MutedColor,
            weight
        );
        if (isHovered)
        {
            float lineWidth = Math.Min(width, _canvas.MeasureText(track.Artist, size, weight));
            _canvas.FillGlass(x, y + height / 2 + size * .55f, lineWidth, 1, .8f);
        }
    }

    private void OpenArtist(MediaItem artist)
    {
        if (!IsValidId(artist.Id))
            return;
        Navigate(Page.Artist, artist);
    }

    private async Task LoadArtistAsync()
    {
        int requestGeneration = _pageGeneration;
        MediaItem artist = _currentItem;
        _artistPortraitUrl = artist.Cover;
        RunAndReport(LoadAlbumsAsync);
        if (_artistPortraitUrl == "")
            RunAndReport(async () =>
            {
                try
                {
                    var profile = await _spotify.SendAsync("artists/" + artist.Id);
                    if (requestGeneration == _pageGeneration)
                        _artistPortraitUrl = GetImageUrl(profile);
                }
                catch (InvalidOperationException) { }
                catch (HttpRequestException) { }
            });
        await LoadArtistTracksAsync();
    }

    /// <summary>
    /// Fills the featured songs in the order of Spotify's search. Personal apps can no longer
    /// read the most played songs of an artist, so the page does not call them a top.
    /// </summary>
    private async Task LoadArtistTracksAsync()
    {
        // Other artists can share the name, so the first page may not be enough.
        const int maxPages = 3;
        if (_isLoadingTracks)
            return;
        int requestGeneration = _pageGeneration;
        _isLoadingTracks = true;
        try
        {
            int offset = 0;
            for (int i = 0; i < maxPages && _tracks.Count < FeaturedTrackCount; i++)
            {
                var result = (
                    await _spotify.SendAsync(BuildArtistTracksPath(_currentItem.Name, offset))
                )?["tracks"];
                if (IsDisposed || requestGeneration != _pageGeneration)
                    return;
                _tracks.AddRange(
                    SpotifyClient
                        .ParseTracks(result)
                        .Where(track =>
                            track.ArtistId == _currentItem.Id
                            && !_tracks.Any(known => known.RecordingKey == track.RecordingKey)
                        )
                        .DistinctBy(track => track.RecordingKey)
                        .Take(FeaturedTrackCount - _tracks.Count)
                        .ToList()
                );
                Invalidate();
                offset += (result?["items"] as JsonArray)?.Count ?? 0;
                if (result?["next"] == null)
                    break;
            }
            if (!_isTestMode)
                RunAndReport(() => LoadLikesAsync(_tracks.ToList()));
        }
        finally
        {
            if (requestGeneration == _pageGeneration)
                _isLoadingTracks = false;
        }
    }

    private async Task LoadAlbumsAsync()
    {
        if (_isLoadingAlbums)
            return;
        int requestGeneration = _pageGeneration;
        var filter = _releaseFilter;
        bool IsCurrent() =>
            !IsDisposed && requestGeneration == _pageGeneration && filter == _releaseFilter;
        string groups = filter switch
        {
            ReleaseFilter.Albums => "album",
            ReleaseFilter.Singles => "single",
            _ => "album,single",
        };
        _isLoadingAlbums = true;
        BeginLoader();
        try
        {
            var pageData = await _spotify.SendAsync(
                "artists/"
                    + _currentItem.Id
                    + "/albums?limit=10&include_groups="
                    + groups
                    + "&offset="
                    + _albumOffset
            );
            if (!IsCurrent())
                return;
            var rows = pageData?["items"] as JsonArray ?? new();
            foreach (var node in rows)
            {
                string id = GetText(node, "id");
                string date = GetText(node, "release_date");
                if (!IsValidId(id) || _releases.Any(item => item.Id == id))
                    continue;
                string type =
                    GetText(node, "album_type") == "single"
                        ? (GetNumber(node, "total_tracks") > 1 ? "EP" : Translate("Single"))
                        : Translate("Album");
                _releases.Add(
                    new(
                        id,
                        GetText(node, "name"),
                        GetImageUrl(node),
                        date[..Math.Min(date.Length, 4)] + "   ·   " + type
                    )
                );
            }
            _albumOffset += rows.Count;
            _hasMoreAlbums = rows.Count > 0 && pageData?["next"] != null;
        }
        finally
        {
            if (IsCurrent())
                _isLoadingAlbums = false;
        }
    }

    private void OpenRelease(MediaItem album) => Navigate(Page.Album, album);

    /// <summary>Height of the photo, which starts behind the top bar.</summary>
    private float ArtistPhotoHeight => Math.Clamp(_playerTop * .5f, 280, 460);

    private void DrawArtistPage()
    {
        const float gap = 22;
        const float labelHeight = 62;
        bool showsStreams = StreamCountsEnabled && _contentWidth > 690;
        int trackColumns = _contentWidth >= 860 && !showsStreams ? 2 : 1;
        // The place of the songs is kept while they load, so that the releases do not jump.
        bool isWaiting = _tracks.Count == 0 && _isLoadingTracks;
        int trackCount = isWaiting ? FeaturedTrackCount : Math.Max(1, _tracks.Count);
        int trackRows = (trackCount + trackColumns - 1) / trackColumns;
        int columns = Math.Clamp((int)((_contentWidth + gap) / 200), 3, 8);
        float cellSize = (_contentWidth + gap) / columns - gap;
        float rowHeight = cellSize + labelHeight;
        int rows = Math.Max(1, (_releases.Count + columns - 1) / columns);
        float headerHeight = ArtistPhotoHeight - TopBarHeight;
        float tracksHeight = SectionTitleHeight + trackRows * ScrollStep + SectionGap;

        float y = BeginScroll(
            headerHeight + tracksHeight + SectionTitleHeight + rows * rowHeight + 24
        );
        if (IsInViewport(y, headerHeight))
            DrawArtistHeader(y, headerHeight);
        y += headerHeight;
        DrawSectionTitle(Translate("Featured"), y);
        float tracksTop = y + SectionTitleHeight;
        if (isWaiting)
            DrawSkeletonRows(tracksTop, trackRows);
        else if (_tracks.Count == 0 && DrawLimitNotice("search", tracksTop)) { }
        else if (_tracks.Count == 0)
            DrawHintText(Translate("Browse the discography for more songs."), tracksTop);
        else
            DrawFeaturedTracks(tracksTop, trackColumns, trackRows, showsStreams);
        ObserveStreamTotals();

        y += tracksHeight;
        DrawSectionTitle(Translate("Discography"), y);
        float filterX = _contentLeft + _canvas.MeasureText(Translate("Discography"), 21, 1) + 36;
        (string Name, ReleaseFilter Kind)[] filters =
        [
            (Translate("All"), ReleaseFilter.All),
            (Translate("Albums"), ReleaseFilter.Albums),
            (Translate("Singles and EPs"), ReleaseFilter.Singles),
        ];
        foreach (var (name, kind) in filters)
            filterX = _widgets.DrawTab(
                name,
                filterX,
                y - 2,
                _releaseFilter == kind,
                () => SetReleaseFilter(kind),
                14
            );
        y += SectionTitleHeight;
        for (int i = 0; i < _releases.Count; i++)
        {
            float cellY = y + i / columns * rowHeight;
            if (IsInViewport(cellY, rowHeight))
                DrawRelease(
                    _releases[i],
                    _contentLeft + i % columns * (cellSize + gap),
                    cellY,
                    cellSize
                );
        }
        if (_releases.Count == 0 && !_isLoadingAlbums && !DrawLimitNotice(ArtistAlbumsKind, y))
            DrawHintText(Translate("No releases available."), y);
        EndScroll();
    }

    /// <summary>Numbered songs that go down the first column and continue in the second.</summary>
    private void DrawFeaturedTracks(float top, int columns, int rows, bool showsStreams)
    {
        float width = (_contentWidth - (columns - 1) * FeaturedColumnGap) / columns;
        for (int i = 0; i < _tracks.Count; i++)
        {
            float x = _contentLeft + i / rows * (width + FeaturedColumnGap);
            float y = top + i % rows * ScrollStep;
            if (!IsInViewport(y, ScrollStep))
                continue;
            bool isCurrent = _tracks[i].Id == _currentTrack?.Id;
            _canvas.DrawLabel(
                (i + 1).ToString(),
                x,
                y,
                RankWidth,
                ScrollStep,
                24,
                isCurrent ? AccentColor : InkColor,
                2
            );
            DrawTrackRow(
                _tracks[i],
                i,
                x + RankWidth,
                y,
                width - RankWidth,
                RankWidth,
                index => RunAndReport(() => PlayFromListAsync(_tracks[index], _tracks, index)),
                true,
                showsStreams
            );
        }
    }

    private void DrawArtistHeader(float y, float height)
    {
        bool hasPhoto = DrawArtistPhoto();
        float bottom = y + height - 34;
        float width = _contentWidth;
        if (!hasPhoto)
        {
            // Without a photo the usual icon takes its place.
            float iconSize = height - 68;
            width -= iconSize + 32;
            DrawCover("", _contentRight - iconSize, y + 34, iconSize, Icons.Person);
        }
        string name = _currentItem.Name;
        float titleSize = Math.Min(112, height * .38f);
        while (titleSize > 34 && _canvas.MeasureText(name, titleSize, 2) > width)
            titleSize -= 3;
        _canvas.DrawLabel(
            name,
            _contentLeft - titleSize * .04f,
            bottom - 56 - titleSize * 1.2f,
            width + 8,
            titleSize * 1.2f,
            titleSize,
            InkColor,
            2
        );
        _widgets.DrawButton(
            Translate("Play"),
            _contentLeft,
            bottom - 40,
            136,
            () =>
            {
                if (_tracks.Count > 0)
                    RunAndReport(() =>
                        PlaySourceAsync(new(GetPageCaption(), null, _tracks.ToList()), 0)
                    );
                else
                    ShowToast(Translate("No songs available yet."));
            },
            showsPlay: true
        );
        string followLabel = IsPageItemSaved ? Translate("Following") : Translate("Follow");
        float followWidth = _canvas.MeasureText(followLabel, 14, 1) + 36;
        _widgets.DrawButton(
            followLabel,
            _contentLeft + 148,
            bottom - 40,
            followWidth,
            () => RunAndReport(TogglePageItemAsync),
            false
        );
        string openLabel = Translate("View on Spotify");
        _widgets.DrawButton(
            openLabel,
            _contentLeft + 160 + followWidth,
            bottom - 40,
            _canvas.MeasureText(openLabel, 14, 1) + 36,
            () => OpenUrl("https://open.spotify.com/artist/" + _currentItem.Id),
            false
        );
    }

    /// <summary>False when the artist has no photo or it has not arrived yet.</summary>
    private bool DrawArtistPhoto()
    {
        if (_artistPortraitUrl == "")
            return false;
        var source = FindCover(GetLargeCover(_artistPortraitUrl)) ?? FindCover(_artistPortraitUrl);
        int height = _canvas.ToPixels(ArtistPhotoHeight);
        int width = Math.Min((int)(height * 1.7f), ClientSize.Width * 7 / 10);
        var key = (source, width, height);
        if (source != null && key != _artistPhotoKey)
        {
            if (_artistPhoto == null)
            {
                _artistPhotoShownAt = NowMs;
                _motion.Animate(ColorChangeMs);
            }
            _artistPhoto?.Dispose();
            _artistPhoto = ArtistPhoto.Render(source, width, height);
            _artistPhotoKey = key;
        }
        if (_artistPhoto == null)
            return true;

        // It leaves while the page moves up, before its bright part gets behind the top bar.
        float scrolled = Math.Clamp(_scrollOffset / (ArtistPhotoHeight - TopBarHeight), 0, 1);
        float opacity =
            _motion.GetProgress(_artistPhotoShownAt, ColorChangeMs) * (1 - scrolled * scrolled);
        // The page is clipped below the top bar, and the photo starts behind it.
        _canvas.Graphics.Restore(_scrollState);
        _scrollState = _canvas.Graphics.Save();
        _canvas.Graphics.ResetTransform();
        using var alpha = new ImageAttributes();
        alpha.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        _canvas.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        _canvas.Graphics.DrawImage(
            _artistPhoto,
            new Rectangle(
                ClientSize.Width - _artistPhoto.Width,
                -_canvas.ToPixels(_scrollOffset),
                _artistPhoto.Width,
                _artistPhoto.Height
            ),
            0,
            0,
            _artistPhoto.Width,
            _artistPhoto.Height,
            GraphicsUnit.Pixel,
            opacity < 1 ? alpha : null
        );
        _canvas.Graphics.Restore(_scrollState);
        _scrollState = _canvas.Graphics.Save();
        _canvas.Graphics.SetClip(_widgets.Viewport.Value, CombineMode.Intersect);
        return true;
    }

    private void ReleaseArtistPhoto()
    {
        _artistPhoto?.Dispose();
        _artistPhoto = null;
        _artistPhotoKey = default;
    }

    private void DrawRelease(MediaItem release, float x, float y, float size)
    {
        bool isHovered = _widgets.AddHitArea(x, y, size, size + 52, () => OpenRelease(release));
        DrawCover(release.Cover, x, y, size);
        DrawCoverHighlight(x, y, size, isHovered);
        _canvas.DrawLabel(release.Name, x, y + size + 7, size, 21, 15, InkColor, 1);
        _canvas.DrawLabel(release.Info, x, y + size + 28, size, 19, 13, MutedColor);
    }

    private static (int main, int second) ExtractPalette(Bitmap photo)
    {
        // Sample 24 × 24 points per portrait. Favour mid tones so that neither
        // black backgrounds nor white highlights dominate the header.
        var bins = new (double weight, double r, double g, double b)[25];
        for (int i = 0; i < 24; i++)
        for (int j = 0; j < 24; j++)
        {
            var pixel = photo.GetPixel(
                (2 * i + 1) * photo.Width / 48,
                (2 * j + 1) * photo.Height / 48
            );
            if (pixel.A < 160)
                continue;
            double saturation = pixel.GetSaturation();
            double brightness = pixel.GetBrightness();
            int bin = saturation < .10 ? 24 : (int)((pixel.GetHue() + 7.5) / 15) % 24;
            double weight =
                (.14 + saturation * saturation * 3.2) * (.08 + 4 * brightness * (1 - brightness));
            ref var bucket = ref bins[bin];
            bucket.weight += weight;
            bucket.r += pixel.R * weight;
            bucket.g += pixel.G * weight;
            bucket.b += pixel.B * weight;
        }
        int first = Enumerable.Range(0, 25).MaxBy(i => bins[i].weight);
        if (bins[first].weight == 0)
            return (0x414051, 0x232333);
        int Tone(int index)
        {
            var average = bins[index];
            double peak = Math.Max(average.r, Math.Max(average.g, average.b)) / average.weight;
            double scale = peak < 1 ? 1 : Math.Min(2.4, Math.Clamp(peak, 110, 210) / peak);
            int Channel(double value) => (int)Math.Clamp(value / average.weight * scale, 0, 255);
            return Channel(average.r) << 16 | Channel(average.g) << 8 | Channel(average.b);
        }
        int second = Enumerable
            .Range(0, 25)
            .Where(i => i == 24 || first == 24 ? i != first : Math.Abs(i - first) is > 2 and < 22)
            .MaxBy(i => bins[i].weight);
        int mainColor = Tone(first);
        return (
            mainColor,
            bins[second].weight < bins[first].weight * .08
                ? BlendRgb(mainColor, 0x161624, .43f)
                : Tone(second)
        );
    }
}
