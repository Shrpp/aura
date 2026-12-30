namespace Aura;

/// <summary>The page of an artist: their picture, best known songs and releases.</summary>
internal sealed partial class ArtistScreen(MainWindow window) : AppScreen(window)
{
    internal const int FeaturedTrackCount = 10;
    private const float FeaturedColumnGap = 40;
    private const float RankWidth = 44;
    internal List<MediaItem> Releases { get; } = [];

    // The other filters keep what they loaded, because Spotify limits this request the most.
    internal Dictionary<ReleaseFilter, ReleaseList> OtherReleases { get; } = [];
    internal ReleaseFilter ShownKind { get; set; }
    internal string PortraitUrl { get; set; } = "";
    internal int AlbumOffset { get; set; }
    internal bool HasMoreAlbums { get; set; }
    internal bool IsLoadingAlbums { get; set; }
    private Bitmap Photo;
    private (Bitmap Source, int Width, int Height) PhotoKey;
    private long PhotoShownAt;

    internal enum ReleaseFilter
    {
        All,
        Albums,
        Singles,
    }

    internal sealed record ReleaseList(MediaItem[] Items, int Offset, bool HasMore);

    internal sealed record ArtistPageState(
        Song[] Songs,
        MediaItem[] Releases,
        string Portrait,
        int Scroll,
        int AlbumOffset,
        bool HasMoreAlbums,
        ReleaseFilter Filter
    );

    internal void Restore(ArtistPageState prior)
    {
        Window.Tracks.AddRange(prior.Songs);
        Releases.AddRange(prior.Releases);
        PortraitUrl = prior.Portrait;
        Window.ScrollTarget = prior.Scroll;
        AlbumOffset = prior.AlbumOffset;
        HasMoreAlbums = prior.HasMoreAlbums;
        ShownKind = prior.Filter;
        if (Window.Tracks.Count == 0)
            RunAndReport(LoadTracksAsync);
        if (AlbumOffset == 0)
            RunAndReport(LoadAlbumsAsync);
    }

    internal ArtistPageState Save() =>
        new(
            Window.Tracks.ToArray(),
            Releases.ToArray(),
            PortraitUrl,
            Window.ScrollTarget,
            AlbumOffset,
            HasMoreAlbums || IsLoadingAlbums,
            ShownKind
        );

    private void SetReleaseFilter(ReleaseFilter filter)
    {
        if (ShownKind == filter)
            return;
        Window.StartCrossfade();
        // A list that was still loading starts again when the user returns to it.
        if (!IsLoadingAlbums)
            OtherReleases[ShownKind] = new(Releases.ToArray(), AlbumOffset, HasMoreAlbums);
        ShownKind = filter;
        Releases.Clear();
        AlbumOffset = 0;
        HasMoreAlbums = IsLoadingAlbums = false;
        Window.PrefetchGeneration = -1;
        if (OtherReleases.Remove(filter, out ReleaseList known) && known.Offset > 0)
        {
            Releases.AddRange(known.Items);
            AlbumOffset = known.Offset;
            HasMoreAlbums = known.HasMore;
        }
        else
            RunAndReport(LoadAlbumsAsync);
        Invalidate();
    }

    internal static string BuildArtistTracksPath(string name, int start = 0) =>
        "search?type=track&limit=10&q="
        + Uri.EscapeDataString("artist:\"" + name.Replace("\"", "") + "\"")
        + "&offset="
        + start;

    internal async Task LoadAsync()
    {
        int requestGeneration = Window.PageGeneration;
        MediaItem artist = Window.CurrentItem;
        PortraitUrl = artist.Cover;
        RunAndReport(LoadAlbumsAsync);
        if (PortraitUrl == "")
            RunAndReport(async () =>
            {
                try
                {
                    var profile = await Spotify.SendAsync("artists/" + artist.Id);
                    if (requestGeneration == Window.PageGeneration)
                        PortraitUrl = GetImageUrl(profile);
                }
                catch (InvalidOperationException) { }
                catch (HttpRequestException) { }
            });
        await LoadTracksAsync();
    }

    /// <summary>
    /// Fills the featured songs in the order of Spotify's search. Personal apps can no longer
    /// read the most played songs of an artist, so the page does not call them a top.
    /// </summary>
    internal async Task LoadTracksAsync()
    {
        // Other artists can share the name, so the first page may not be enough.
        const int maxPages = 3;
        if (Window.IsLoadingTracks)
            return;
        int requestGeneration = Window.PageGeneration;
        Window.IsLoadingTracks = true;
        try
        {
            int offset = 0;
            for (int i = 0; i < maxPages && Window.Tracks.Count < FeaturedTrackCount; i++)
            {
                var result = (
                    await Spotify.SendAsync(BuildArtistTracksPath(Window.CurrentItem.Name, offset))
                )?["tracks"];
                if (IsDisposed || requestGeneration != Window.PageGeneration)
                    return;
                Window.Tracks.AddRange(
                    SpotifyClient
                        .ParseTracks(result)
                        .Where(track =>
                            track.ArtistId == Window.CurrentItem.Id
                            && !Window.Tracks.Any(known => known.RecordingKey == track.RecordingKey)
                        )
                        .DistinctBy(track => track.RecordingKey)
                        .Take(FeaturedTrackCount - Window.Tracks.Count)
                        .ToList()
                );
                Invalidate();
                offset += (result?["items"] as JsonArray)?.Count ?? 0;
                if (result?["next"] == null)
                    break;
            }
            if (!IsTestMode)
                RunAndReport(() => LikedSongs.LoadAsync(Window.Tracks.ToList()));
        }
        finally
        {
            if (requestGeneration == Window.PageGeneration)
                Window.IsLoadingTracks = false;
        }
    }

    internal async Task LoadAlbumsAsync()
    {
        if (IsLoadingAlbums)
            return;
        int requestGeneration = Window.PageGeneration;
        ReleaseFilter filter = ShownKind;
        bool IsCurrent() =>
            !IsDisposed && requestGeneration == Window.PageGeneration && filter == ShownKind;
        string groups = filter switch
        {
            ReleaseFilter.Albums => "album",
            ReleaseFilter.Singles => "single",
            _ => "album,single",
        };
        IsLoadingAlbums = true;
        Window.BeginLoader();
        try
        {
            var pageData = await Spotify.SendAsync(
                "artists/"
                    + Window.CurrentItem.Id
                    + "/albums?limit=10&include_groups="
                    + groups
                    + "&offset="
                    + AlbumOffset
            );
            if (!IsCurrent())
                return;
            var rows = pageData?["items"] as JsonArray ?? new();
            foreach (var node in rows)
            {
                string id = GetText(node, "id");
                string date = GetText(node, "release_date");
                if (!IsValidId(id) || Releases.Any(item => item.Id == id))
                    continue;
                string type =
                    GetText(node, "album_type") == "single"
                        ? (GetNumber(node, "total_tracks") > 1 ? "EP" : Translate("Single"))
                        : Translate("Album");
                Releases.Add(
                    new(
                        id,
                        GetText(node, "name"),
                        GetImageUrl(node),
                        date[..Math.Min(date.Length, 4)] + "   ·   " + type
                    )
                );
            }
            AlbumOffset += rows.Count;
            HasMoreAlbums = rows.Count > 0 && pageData?["next"] != null;
        }
        finally
        {
            if (IsCurrent())
                IsLoadingAlbums = false;
        }
    }

    /// <summary>Height of the photo, which starts behind the top bar.</summary>
    internal float ArtistPhotoHeight => Math.Clamp(PlayerTop * .5f, 280, 460);

    internal void Draw()
    {
        const float gap = 22;
        const float labelHeight = 62;
        bool showsStreams = Window.StreamCountsScreen.IsEnabled && ContentWidth > 690;
        int trackColumns = ContentWidth >= 860 && !showsStreams ? 2 : 1;
        // The place of the songs is kept while they load, so that the releases do not jump.
        bool isWaiting = Window.Tracks.Count == 0 && Window.IsLoadingTracks;
        int trackCount = isWaiting ? FeaturedTrackCount : Math.Max(1, Window.Tracks.Count);
        int trackRows = (trackCount + trackColumns - 1) / trackColumns;
        int columns = Math.Clamp((int)((ContentWidth + gap) / 200), 3, 8);
        float cellSize = (ContentWidth + gap) / columns - gap;
        float rowHeight = cellSize + labelHeight;
        int rows = Math.Max(1, (Releases.Count + columns - 1) / columns);
        float headerHeight = ArtistPhotoHeight - MainWindow.TopBarHeight;
        float tracksHeight =
            HomeScreen.SectionTitleHeight
            + trackRows * MainWindow.ScrollStep
            + HomeScreen.SectionGap;

        float y = Window.BeginScroll(
            headerHeight + tracksHeight + HomeScreen.SectionTitleHeight + rows * rowHeight + 24
        );
        if (Window.IsInViewport(y, headerHeight))
            DrawArtistHeader(y, headerHeight);
        y += headerHeight;
        Window.HomeScreen.DrawSectionTitle(Translate("Featured"), y);
        float tracksTop = y + HomeScreen.SectionTitleHeight;
        if (isWaiting)
            Window.DrawSkeletonRows(tracksTop, trackRows);
        else if (Window.Tracks.Count == 0 && Window.DrawLimitNotice("search", tracksTop)) { }
        else if (Window.Tracks.Count == 0)
            Window.DrawHintText(Translate("Browse the discography for more songs."), tracksTop);
        else
            DrawFeaturedTracks(tracksTop, trackColumns, trackRows, showsStreams);
        Window.StreamCountsScreen.Observe();

        y += tracksHeight;
        Window.HomeScreen.DrawSectionTitle(Translate("Discography"), y);
        float filterX = ContentLeft + Canvas.MeasureText(Translate("Discography"), 21, 1) + 36;
        (string Name, ReleaseFilter Kind)[] filters =
        [
            (Translate("All"), ReleaseFilter.All),
            (Translate("Albums"), ReleaseFilter.Albums),
            (Translate("Singles and EPs"), ReleaseFilter.Singles),
        ];
        foreach (var (name, kind) in filters)
            filterX = Widgets.DrawTab(
                name,
                filterX,
                y - 2,
                ShownKind == kind,
                () => SetReleaseFilter(kind),
                14
            );
        y += HomeScreen.SectionTitleHeight;
        for (int i = 0; i < Releases.Count; i++)
        {
            float cellY = y + i / columns * rowHeight;
            if (Window.IsInViewport(cellY, rowHeight))
                DrawRelease(
                    Releases[i],
                    ContentLeft + i % columns * (cellSize + gap),
                    cellY,
                    cellSize
                );
        }
        if (
            Releases.Count == 0
            && !IsLoadingAlbums
            && !Window.DrawLimitNotice(MainWindow.ArtistAlbumsKind, y)
        )
            Window.DrawHintText(Translate("No releases available."), y);
        Window.EndScroll();
    }

    /// <summary>Numbered songs that go down the first column and continue in the second.</summary>
    private void DrawFeaturedTracks(float top, int columns, int rows, bool showsStreams)
    {
        float width = (ContentWidth - (columns - 1) * FeaturedColumnGap) / columns;
        for (int i = 0; i < Window.Tracks.Count; i++)
        {
            float x = ContentLeft + i / rows * (width + FeaturedColumnGap);
            float y = top + i % rows * MainWindow.ScrollStep;
            if (!Window.IsInViewport(y, MainWindow.ScrollStep))
                continue;
            bool isCurrent = Window.Tracks[i].Id == Player.CurrentTrack?.Id;
            Canvas.DrawLabel(
                (i + 1).ToString(),
                x,
                y,
                RankWidth,
                MainWindow.ScrollStep,
                24,
                isCurrent ? Window.Backdrop.AccentColor : InkColor,
                2
            );
            Window.TrackListScreen.DrawTrackRow(
                Window.Tracks[i],
                i,
                x + RankWidth,
                y,
                width - RankWidth,
                RankWidth,
                index =>
                    RunAndReport(() =>
                        Window.TrackListScreen.PlayFromListAsync(
                            Window.Tracks[index],
                            Window.Tracks,
                            index
                        )
                    ),
                true,
                showsStreams
            );
        }
    }

    private void DrawArtistHeader(float y, float height)
    {
        bool hasPhoto = DrawArtistPhoto();
        float bottom = y + height - 34;
        float width = ContentWidth;
        if (!hasPhoto)
        {
            // Without a photo the usual icon takes its place.
            float iconSize = height - 68;
            width -= iconSize + 32;
            DrawCover("", ContentRight - iconSize, y + 34, iconSize, Icons.Person);
        }
        string name = Window.CurrentItem.Name;
        float titleSize = Math.Min(112, height * .38f);
        while (titleSize > 34 && Canvas.MeasureText(name, titleSize, 2) > width)
            titleSize -= 3;
        Canvas.DrawLabel(
            name,
            ContentLeft - titleSize * .04f,
            bottom - 56 - titleSize * 1.2f,
            width + 8,
            titleSize * 1.2f,
            titleSize,
            InkColor,
            2
        );
        Widgets.DrawButton(
            Translate("Play"),
            ContentLeft,
            bottom - 40,
            136,
            () =>
            {
                if (Window.Tracks.Count > 0)
                    RunAndReport(() =>
                        Player.PlaySourceAsync(
                            new(Window.TopBar.GetPageCaption(), null, Window.Tracks.ToList()),
                            0
                        )
                    );
                else
                    ShowToast(Translate("No songs available yet."));
            },
            showsPlay: true
        );
        string followLabel = Window.IsPageItemSaved ? Translate("Following") : Translate("Follow");
        float followWidth = Canvas.MeasureText(followLabel, 14, 1) + 36;
        Widgets.DrawButton(
            followLabel,
            ContentLeft + 148,
            bottom - 40,
            followWidth,
            () => RunAndReport(Window.TogglePageItemAsync),
            false
        );
        string openLabel = Translate("View on Spotify");
        Widgets.DrawButton(
            openLabel,
            ContentLeft + 160 + followWidth,
            bottom - 40,
            Canvas.MeasureText(openLabel, 14, 1) + 36,
            () => OpenUrl("https://open.spotify.com/artist/" + Window.CurrentItem.Id),
            false
        );
    }

    /// <summary>False when the artist has no photo or it has not arrived yet.</summary>
    private bool DrawArtistPhoto()
    {
        if (PortraitUrl == "")
            return false;
        var source = Window.CoverStore.Find(CoverStore.GetLargeCover(PortraitUrl))
            ?? Window.CoverStore.Find(PortraitUrl);
        int height = Canvas.ToPixels(ArtistPhotoHeight);
        int width = Math.Min((int)(height * 1.7f), Window.ClientSize.Width * 7 / 10);
        var key = (source, width, height);
        if (source != null && key != PhotoKey)
        {
            if (Photo == null)
            {
                PhotoShownAt = NowMs;
                Motion.Animate(Backdrop.ColorChangeMs);
            }
            Photo?.Dispose();
            Photo = ArtistPhoto.Render(source, width, height);
            PhotoKey = key;
        }
        if (Photo == null)
            return true;

        // It leaves while the page moves up, before its bright part gets behind the top bar.
        float scrolled = Math.Clamp(
            Window.ScrollOffset / (ArtistPhotoHeight - MainWindow.TopBarHeight),
            0,
            1
        );
        float opacity =
            Motion.GetProgress(PhotoShownAt, Backdrop.ColorChangeMs) * (1 - scrolled * scrolled);
        // The page is clipped below the top bar, and the photo starts behind it.
        Canvas.Graphics.Restore(Window.ScrollState);
        Window.ScrollState = Canvas.Graphics.Save();
        Canvas.Graphics.ResetTransform();
        using var alpha = new ImageAttributes();
        alpha.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        Canvas.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        Canvas.Graphics.DrawImage(
            Photo,
            new Rectangle(
                Window.ClientSize.Width - Photo.Width,
                -Canvas.ToPixels(Window.ScrollOffset),
                Photo.Width,
                Photo.Height
            ),
            0,
            0,
            Photo.Width,
            Photo.Height,
            GraphicsUnit.Pixel,
            opacity < 1 ? alpha : null
        );
        Canvas.Graphics.Restore(Window.ScrollState);
        Window.ScrollState = Canvas.Graphics.Save();
        Canvas.Graphics.SetClip(Widgets.Viewport.Value, CombineMode.Intersect);
        return true;
    }

    internal void ReleasePhoto()
    {
        Photo?.Dispose();
        Photo = null;
        PhotoKey = default;
    }

    private void DrawRelease(MediaItem release, float x, float y, float size)
    {
        bool isHovered = Widgets.AddHitArea(x, y, size, size + 52, () =>
            Window.OpenRelease(release)
        );
        DrawCover(release.Cover, x, y, size);
        Window.DrawCoverHighlight(x, y, size, isHovered);
        Canvas.DrawLabel(release.Name, x, y + size + 7, size, 21, 15, InkColor, 1);
        Canvas.DrawLabel(release.Info, x, y + size + 28, size, 19, 13, MutedColor);
    }

    internal static (int main, int second) ExtractPalette(Bitmap photo)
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
