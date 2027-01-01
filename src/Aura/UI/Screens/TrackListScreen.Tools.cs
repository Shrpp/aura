namespace Aura;

/// <summary>Filters, order and columns of Liked and of playlists.</summary>
internal sealed partial class TrackListScreen
{
    private const float FilterRowHeight = 50;
    private const float ColumnHeaderHeight = 34;
    private const float RowNumberWidth = 40;
    private const float AddedColumnWidth = 120;

    // Spotify limits Aura when it asks for many pages in a row.
    private const int WholeListPauseMs = 350;
    internal static readonly ListView DefaultListView = new();
    internal ListView ListView { get; set; } = DefaultListView;
    private List<Song> _shownTracks = [];
    private object _shownTracksState;

    private bool HasListTools =>
        Window.Page is Page.Playlist or Page.Liked && !IsSpotifyList && Window.Tracks.Count > 0;

    /// <summary>Filters wait for it instead of asking Spotify for the same pages.</summary>
    private bool IsReadingLiked => Window.Page == Page.Liked && Window.LikedReader.IsReading;

    private bool NeedsWholeList =>
        IsFilteringList || Window.FilterPanel.IsOpen || ListView.IsRefined;

    internal IReadOnlyList<Song> ShownTracks
    {
        get
        {
            if (ListView == DefaultListView)
                return Window.Tracks;
            // Sorting thousands of songs in every frame would be slow.
            var state = (
                ListView,
                Window.PageGeneration,
                Window.Tracks.Count,
                Window.Tracks.FirstOrDefault()?.Id
            );
            if (!state.Equals(_shownTracksState))
            {
                _shownTracks = ListView.Apply(Window.Tracks, DateTime.Today);
                _shownTracksState = state;
            }
            return _shownTracks;
        }
    }

    internal void ChangeListView(ListView view)
    {
        Window.StartCrossfade();
        ListView = view;
        // Keep the filters in sight instead of jumping to the cover.
        Window.ScrollTarget = Math.Min(
            Window.ScrollTarget,
            (int)(ListHeaderHeight / MainWindow.ScrollStep)
        );
        Widgets.FocusedArea = -1;
        ReadWholeList();
        Invalidate();
    }

    /// <summary>Whether songs are still missing for what the user chose.</summary>
    internal bool IsReadingWholeList => NeedsWholeList && Window.HasMoreTracks;

    internal void ReadWholeList()
    {
        if (NeedsWholeList)
            RunAndReport(LoadWholeListAsync);
    }

    /// <summary>Filters and orders need every song, not only the pages already seen.</summary>
    private async Task LoadWholeListAsync()
    {
        int generation = Window.PageGeneration;
        while (
            NeedsWholeList
            && Window.HasMoreTracks
            && generation == Window.PageGeneration
            && !IsDisposed
        )
        {
            int before = Window.TrackOffset;
            if (Window.IsLoadingTracks || IsReadingLiked)
            {
                await Task.Delay(120);
                continue;
            }
            await Window.LoadTrackPageAsync();
            if (Window.TrackOffset == before)
                return;
            if (!IsTestMode)
                await Task.Delay(WholeListPauseMs);
        }
    }

    /// <summary>First ascending, then descending, and then the order of the list again.</summary>
    internal void SortListBy(ListSort sort) =>
        ChangeListView(
            ListView.Sort != sort ? ListView with { Sort = sort, IsDescending = false }
            : !ListView.IsDescending ? ListView with { IsDescending = true }
            : ListView with { Sort = ListSort.Original, IsDescending = false }
        );

    private void DrawFilterRow(float y)
    {
        var filters = Enum.GetValues<ListFilter>();
        // A narrow window still shows them all in one line.
        float room = (ContentWidth - 190) / filters.Length - 8;
        float x = ContentLeft;
        foreach (var filter in filters)
            x = DrawFilterChip(filter, x, y, room);
        if (!ListView.HasFilters)
            return;
        string count = MainWindow.FormatTrackCount(ShownTracks.Count);
        float countWidth = Canvas.MeasureText(count, 13) + 4;
        Canvas.DrawLabel(count, x + 8, y, countWidth, 34, 13, MutedColor);
        if (ListView.Chosen.Select(entry => entry.Filter).Distinct().Count() > 1)
            Window.GuideScreen.DrawTextLink(
                Translate("Clear filters"),
                x + countWidth + 24,
                y + 5,
                () => ChangeListView(ListView with { Chosen = [] })
            );
    }

    /// <summary>What a button says: its name, its value or its first value and how many more.</summary>
    internal string DescribeFilter(ListFilter filter)
    {
        var chosen = ListView.GetChosen(filter);
        if (chosen.Length == 0)
            return FilterPanel.GetName(filter);
        var example =
            filter == ListFilter.Album
                ? Window.Tracks.Find(track => track.AlbumId == chosen[0])
                : null;
        string name = FilterPanel.GetValueName(filter, chosen[0], example);
        return chosen.Length == 1 ? name : $"{name} +{chosen.Length - 1}";
    }

    /// <summary>It opens its values. With one chosen, it also has a cross to remove it.</summary>
    private float DrawFilterChip(ListFilter filter, float x, float y, float maxWidth)
    {
        const float height = 34;
        const float crossWidth = 30;
        bool isActive = ListView.GetChosen(filter).Length > 0;
        string text = DescribeFilter(filter);
        float textWidth = Math.Min(Canvas.MeasureText(text, 14, 1) + 2, maxWidth - 46);
        float width = textWidth + 46;
        bool isHovered = Widgets.AddHitArea(x, y, width, height, () =>
            Window.FilterPanel.Open(filter, new(x, y + height + 4))
        );
        float hover = Widgets.GetHoverAmount(isHovered);
        if (isActive)
            Canvas.FillRoundedRect(
                x,
                y,
                width,
                height,
                BlendRgb(InkColor, Shade(0xd4d4d4), hover),
                ControlRadius
            );
        else
            Canvas.FillGlass(x, y, width, height, .1f + .1f * hover, ControlRadius);
        int color = isActive ? BackgroundColor : InkColor;
        Canvas.DrawLabel(text, x + 14, y, textWidth, height, 14, color, 1);
        if (isActive)
            Widgets.AddHitArea(x + width - crossWidth, y, crossWidth, height, () =>
                ChangeListView(ListView.Without(filter))
            );
        Canvas.DrawIcon(
            isActive ? Icons.Close : Icons.ChevronDown,
            x + width - 17,
            y + height / 2,
            isActive ? 9 : 10,
            color
        );
        return x + width + 8;
    }

    /// <summary>
    /// The names of the columns, which also order the list. They stay under the top bar while the
    /// songs move.
    /// </summary>
    private void DrawColumnHeader(float y)
    {
        float x = ContentLeft + RowNumberWidth;
        float width = ContentWidth - RowNumberWidth;
        Canvas.DrawLabel("#", ContentLeft + 2, y, 30, ColumnHeaderHeight, 13, MutedColor);
        float artistX = DrawColumnName(Translate("Title"), ListSort.Title, x + 58, y);
        DrawColumnName(Translate("Artist"), ListSort.Artist, artistX, y);
        if (width > MinWidthForAlbum)
            DrawColumnName(Translate("Album"), ListSort.Album, x + width * AlbumColumnStart, y);
        if (ShowsAddedColumn(width))
            DrawColumnName(Translate("Added"), ListSort.Added, GetAddedColumnX(x + width), y);
        string duration = Translate("Duration");
        float durationWidth =
            Canvas.MeasureText(duration, 13, 1) + (ListView.Sort == ListSort.Duration ? 16 : 0);
        DrawColumnName(duration, ListSort.Duration, ContentRight - durationWidth - 4, y);
    }

    private float DrawColumnName(string name, ListSort sort, float x, float y)
    {
        bool isSorted = ListView.Sort == sort;
        float width = Canvas.MeasureText(name, 13, 1) + 2;
        bool isHovered = Widgets.AddHitArea(x - 6, y, width + 24, ColumnHeaderHeight, () =>
            SortListBy(sort)
        );
        int color = isSorted
            ? InkColor
            : BlendRgb(MutedColor, InkColor, Widgets.GetHoverAmount(isHovered));
        Canvas.DrawLabel(name, x, y, width, ColumnHeaderHeight, 13, color, 1);
        if (isSorted)
            Canvas.DrawIcon(
                ListView.IsDescending ? Icons.ChevronDown : Icons.ChevronUp,
                x + width + 8,
                y + ColumnHeaderHeight / 2,
                9,
                color
            );
        return x + width + 24;
    }

    private bool ShowsAddedColumn(float width) =>
        width > 840
        && Window.Page is Page.Playlist or Page.Liked
        && Window.Tracks.Count > 0
        && Window.Tracks[0].Added != "";

    /// <summary>The day in this PC, or null when Spotify does not say it.</summary>
    internal static DateTime? ParseAdded(string added) =>
        DateTimeOffset.TryParse(
            added,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out var moment
        )
            ? moment.ToLocalTime().Date
            : null;

    /// <summary>"Today", "Yesterday" or the date. An unknown date leaves the place empty.</summary>
    internal static string FormatAdded(string added, DateTime today)
    {
        if (ParseAdded(added) is not DateTime day)
            return "";
        return (today - day).Days switch
        {
            0 => Translate("Today"),
            1 => Translate("Yesterday"),
            _ => day.ToString("d MMM yyyy", CurrentCulture),
        };
    }

    private int FindCurrentInList()
    {
        var shown = ShownTracks;
        for (int i = 0; i < shown.Count; i++)
            if (shown[i].RecordingKey == Player.CurrentTrack?.RecordingKey)
                return i;
        return -1;
    }

    /// <summary>Goes to the song that is playing, reading the list until it appears.</summary>
    internal async Task GoToCurrentTrackAsync()
    {
        if (!CanFilterList || Player.CurrentTrack == null)
            return;
        int generation = Window.PageGeneration;
        while (FindCurrentInList() < 0 && Window.HasMoreTracks && !Window.IsLoadingTracks)
        {
            int before = Window.TrackOffset;
            await Window.LoadTrackPageAsync();
            if (generation != Window.PageGeneration || IsDisposed || Window.TrackOffset == before)
                return;
            if (!IsTestMode)
                await Task.Delay(WholeListPauseMs);
        }
        if (generation != Window.PageGeneration || IsDisposed)
            return;
        int index = FindCurrentInList();
        if (index < 0)
        {
            ShowToast(Translate("The current song is not in this list."));
            return;
        }
        float rowTop = ListHeaderHeight + index * MainWindow.ScrollStep;
        float third = (PlayerTop - MainWindow.TopBarHeight) / 3;
        // Drawing corrects a position beyond the end.
        Window.ScrollTarget = Math.Max(0, (int)((rowTop - third) / MainWindow.ScrollStep));
        Invalidate();
    }
}
