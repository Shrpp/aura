namespace Aura;

/// <summary>Filters, order and columns of Liked and of playlists.</summary>
internal sealed partial class TrackListScreen
{
    private const float FilterRowHeight = 50;
    private const float ColumnHeaderHeight = 34;
    private const float RowNumberWidth = 40;
    private const float AddedColumnWidth = 120;
    private const int MaxFilterChoices = 30;

    // Spotify limits Aura when it asks for many pages in a row.
    private const int WholeListPauseMs = 350;
    internal static readonly ListView DefaultListView = new();
    internal ListView ListView { get; set; } = DefaultListView;
    private List<Song> _shownTracks = [];
    private object _shownTracksState;
    private bool _isOpeningFilter;

    private bool HasListTools =>
        Window.Page is Page.Playlist or Page.Liked
        && !Window.IsSpotifyList
        && Window.Tracks.Count > 0;

    private bool NeedsWholeList => IsFilteringList || _isOpeningFilter || ListView.IsRefined;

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
                _shownTracks = ListView.Apply(Window.Tracks, Window.GenreReader.Find);
                _shownTracksState = state;
            }
            return _shownTracks;
        }
    }

    private void ChangeListView(ListView view)
    {
        Window.StartCrossfade();
        ListView = view;
        // Keep the filters in sight instead of jumping to the cover.
        Window.ScrollTarget = Math.Min(
            Window.ScrollTarget,
            (int)(ListHeaderHeight / MainWindow.ScrollStep)
        );
        Widgets.FocusedArea = -1;
        if (NeedsWholeList)
            RunAndReport(LoadWholeListAsync);
        Invalidate();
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
            if (Window.IsLoadingTracks)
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

    private void OpenFilter(
        PointF place,
        Func<List<(string Text, ListView View)>> getChoices,
        Func<Task> prepare = null
    ) =>
        RunAndReport(async () =>
        {
            int generation = Window.PageGeneration;
            _isOpeningFilter = true;
            try
            {
                await LoadWholeListAsync();
                if (prepare != null)
                    await prepare();
            }
            finally
            {
                _isOpeningFilter = false;
            }
            if (generation != Window.PageGeneration || IsDisposed)
                return;
            var choices = getChoices();
            if (choices.Count > 0)
                Window.ShowMenuAt(
                    place,
                    choices
                        .Select(choice => new MainWindow.MenuEntry(choice.Text, () =>
                            ChangeListView(choice.View)
                        ))
                        .ToList()
                );
        });

    /// <summary>The most common values first, with the number of songs of each one.</summary>
    private static List<(string Text, ListView View)> CountChoices<TValue>(
        IEnumerable<TValue> values,
        Func<TValue, string> getName,
        Func<TValue, ListView> getView
    ) =>
        values
            .GroupBy(value => value, (value, equals) => (Value: value, Count: equals.Count()))
            .OrderByDescending(choice => choice.Count)
            .Take(MaxFilterChoices)
            .Select(choice =>
                ($"{getName(choice.Value)}   ({choice.Count})", getView(choice.Value))
            )
            .ToList();

    private List<(string Text, ListView View)> GetArtistChoices() =>
        CountChoices(
            Window.Tracks.Select(track => track.PrimaryArtist).Where(name => name != ""),
            name => name,
            name => ListView with { Artist = name }
        );

    private List<(string Text, ListView View)> GetDecadeChoices() =>
        CountChoices(
                Window.Tracks.Select(ListView.GetDecade).Where(decade => decade > 0),
                FormatDecade,
                decade => ListView with { Decade = decade }
            )
            .OrderByDescending(choice => choice.View.Decade)
            .ToList();

    internal List<(string Text, ListView View)> GetGenreChoices() =>
        CountChoices(
            Window.Tracks.SelectMany(track => Window.GenreReader.Find(track.ArtistId)),
            genre => char.ToUpper(genre[0], CurrentCulture) + genre[1..],
            genre => ListView with { Genre = genre }
        );

    internal async Task LoadGenresAsync()
    {
        bool wasUnavailable = Window.GenreReader.IsUnavailable;
        await Window.GenreReader.LoadAsync(Window.Tracks.Select(track => track.ArtistId));
        if (Window.GenreReader.IsUnavailable && !wasUnavailable && !IsDisposed)
            ShowToast(Translate("Spotify no longer shares genres with personal apps."), 7);
    }

    private static string FormatDecade(int decade) =>
        string.Format(Translate("{0}s"), decade < 2000 ? decade % 100 : decade);

    private void DrawFilterRow(float y)
    {
        float x = ContentLeft;
        if (!Window.GenreReader.IsUnavailable)
            x = DrawFilterChip(
                Translate("Genre"),
                ListView.Genre,
                x,
                y,
                place => OpenFilter(place, GetGenreChoices, LoadGenresAsync),
                ListView with
                {
                    Genre = "",
                }
            );
        x = DrawFilterChip(
            Translate("Artist"),
            ListView.Artist,
            x,
            y,
            place => OpenFilter(place, GetArtistChoices),
            ListView with
            {
                Artist = "",
            }
        );
        x = DrawFilterChip(
            Translate("Era"),
            ListView.Decade == 0 ? "" : FormatDecade(ListView.Decade),
            x,
            y,
            place => OpenFilter(place, GetDecadeChoices),
            ListView with
            {
                Decade = 0,
            }
        );
        string state =
            NeedsWholeList && Window.HasMoreTracks
                ? string.Format(
                    Translate("Loading {0} of {1}"),
                    Window.Tracks.Count.ToString("N0", CurrentCulture),
                    TrackTotal.ToString("N0", CurrentCulture)
                )
            : ListView.HasFilters ? MainWindow.FormatTrackCount(ShownTracks.Count)
            : "";
        Canvas.DrawLabel(state, x + 8, y, 260, 34, 13, MutedColor);
    }

    /// <summary>A button that opens its values, or the chosen value with a cross to remove it.</summary>
    private float DrawFilterChip(
        string name,
        string value,
        float x,
        float y,
        Action<PointF> open,
        ListView withoutFilter
    )
    {
        const float height = 34;
        bool isActive = value != "";
        string text = isActive ? value : name;
        float textWidth = Math.Min(Canvas.MeasureText(text, 14, 1) + 2, 220);
        float width = textWidth + 46;
        bool isHovered = Widgets.AddHitArea(x, y, width, height, () =>
        {
            if (isActive)
                ChangeListView(withoutFilter);
            else
                open(new(x, y + height + 4));
        });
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

    /// <summary>"Today", "Yesterday" or the date. An unknown date leaves the place empty.</summary>
    internal static string FormatAdded(string added, DateTime today)
    {
        bool isKnown = DateTimeOffset.TryParse(
            added,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out var moment
        );
        if (!isKnown)
            return "";
        var day = moment.ToLocalTime().Date;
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
            if (shown[i].RecordingKey == Window.CurrentTrack?.RecordingKey)
                return i;
        return -1;
    }

    /// <summary>Goes to the song that is playing, reading the list until it appears.</summary>
    internal async Task GoToCurrentTrackAsync()
    {
        if (!CanFilterList || Window.CurrentTrack == null)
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
