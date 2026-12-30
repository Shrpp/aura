namespace Aura;

/// <summary>Filters, order and columns of Liked and of playlists.</summary>
internal sealed partial class MainWindow
{
    private const float FilterRowHeight = 50;
    private const float ColumnHeaderHeight = 34;
    private const float RowNumberWidth = 40;
    private const float AddedColumnWidth = 120;
    private const int MaxFilterChoices = 30;

    // Spotify limits Aura when it asks for many pages in a row.
    private readonly GenreReader _genreReader;
    private const int WholeListPauseMs = 350;

    private static readonly ListView DefaultListView = new();

    private ListView _listView = DefaultListView;
    private List<Song> _shownTracks = [];
    private object _shownTracksState;
    private bool _isOpeningFilter;

    private bool HasListTools =>
        _page is Page.Playlist or Page.Liked && !IsSpotifyList && _tracks.Count > 0;

    private bool NeedsWholeList => _isFilteringList || _isOpeningFilter || _listView.IsRefined;

    private IReadOnlyList<Song> ShownTracks
    {
        get
        {
            if (_listView == DefaultListView)
                return _tracks;
            // Sorting thousands of songs in every frame would be slow.
            var state = (_listView, _pageGeneration, _tracks.Count, _tracks.FirstOrDefault()?.Id);
            if (!state.Equals(_shownTracksState))
            {
                _shownTracks = _listView.Apply(_tracks, _genreReader.Find);
                _shownTracksState = state;
            }
            return _shownTracks;
        }
    }

    private void ChangeListView(ListView view)
    {
        StartCrossfade();
        _listView = view;
        // Keep the filters in sight instead of jumping to the cover.
        _scroll = Math.Min(_scroll, (int)(ListHeaderHeight / ScrollStep));
        _widgets.FocusedArea = -1;
        if (NeedsWholeList)
            RunAndReport(LoadWholeListAsync);
        Invalidate();
    }

    /// <summary>Filters and orders need every song, not only the pages already seen.</summary>
    private async Task LoadWholeListAsync()
    {
        int generation = _pageGeneration;
        while (NeedsWholeList && _hasMoreTracks && generation == _pageGeneration && !IsDisposed)
        {
            int before = _trackOffset;
            if (_isLoadingTracks)
            {
                await Task.Delay(120);
                continue;
            }
            await LoadTrackPageAsync();
            if (_trackOffset == before)
                return;
            if (!_isTestMode)
                await Task.Delay(WholeListPauseMs);
        }
    }

    /// <summary>First ascending, then descending, and then the order of the list again.</summary>
    private void SortListBy(ListSort sort) =>
        ChangeListView(
            _listView.Sort != sort ? _listView with { Sort = sort, IsDescending = false }
            : !_listView.IsDescending ? _listView with { IsDescending = true }
            : _listView with { Sort = ListSort.Original, IsDescending = false }
        );

    private void OpenFilter(
        PointF place,
        Func<List<(string Text, ListView View)>> getChoices,
        Func<Task> prepare = null
    ) =>
        RunAndReport(async () =>
        {
            int generation = _pageGeneration;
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
            if (generation != _pageGeneration || IsDisposed)
                return;
            var choices = getChoices();
            if (choices.Count > 0)
                ShowMenuAt(
                    place,
                    choices
                        .Select(choice => new MenuEntry(choice.Text, () =>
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
            _tracks.Select(track => track.PrimaryArtist).Where(name => name != ""),
            name => name,
            name => _listView with { Artist = name }
        );

    private List<(string Text, ListView View)> GetDecadeChoices() =>
        CountChoices(
                _tracks.Select(ListView.GetDecade).Where(decade => decade > 0),
                FormatDecade,
                decade => _listView with { Decade = decade }
            )
            .OrderByDescending(choice => choice.View.Decade)
            .ToList();

    private List<(string Text, ListView View)> GetGenreChoices() =>
        CountChoices(
            _tracks.SelectMany(track => _genreReader.Find(track.ArtistId)),
            genre => char.ToUpper(genre[0], CurrentCulture) + genre[1..],
            genre => _listView with { Genre = genre }
        );

    private async Task LoadGenresAsync()
    {
        bool wasUnavailable = _genreReader.IsUnavailable;
        await _genreReader.LoadAsync(_tracks.Select(track => track.ArtistId));
        if (_genreReader.IsUnavailable && !wasUnavailable && !IsDisposed)
            ShowToast(Translate("Spotify no longer shares genres with personal apps."), 7);
    }

    private static string FormatDecade(int decade) =>
        string.Format(Translate("{0}s"), decade < 2000 ? decade % 100 : decade);

    private void DrawFilterRow(float y)
    {
        float x = _contentLeft;
        if (!_genreReader.IsUnavailable)
            x = DrawFilterChip(
                Translate("Genre"),
                _listView.Genre,
                x,
                y,
                place => OpenFilter(place, GetGenreChoices, LoadGenresAsync),
                _listView with
                {
                    Genre = "",
                }
            );
        x = DrawFilterChip(
            Translate("Artist"),
            _listView.Artist,
            x,
            y,
            place => OpenFilter(place, GetArtistChoices),
            _listView with
            {
                Artist = "",
            }
        );
        x = DrawFilterChip(
            Translate("Era"),
            _listView.Decade == 0 ? "" : FormatDecade(_listView.Decade),
            x,
            y,
            place => OpenFilter(place, GetDecadeChoices),
            _listView with
            {
                Decade = 0,
            }
        );
        string state =
            NeedsWholeList && _hasMoreTracks
                ? string.Format(
                    Translate("Loading {0} of {1}"),
                    _tracks.Count.ToString("N0", CurrentCulture),
                    _trackTotal.ToString("N0", CurrentCulture)
                )
            : _listView.HasFilters ? FormatTrackCount(ShownTracks.Count)
            : "";
        _canvas.DrawLabel(state, x + 8, y, 260, 34, 13, MutedColor);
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
        float textWidth = Math.Min(_canvas.MeasureText(text, 14, 1) + 2, 220);
        float width = textWidth + 46;
        bool isHovered = _widgets.AddHitArea(x, y, width, height, () =>
        {
            if (isActive)
                ChangeListView(withoutFilter);
            else
                open(new(x, y + height + 4));
        });
        float hover = _widgets.GetHoverAmount(isHovered);
        if (isActive)
            _canvas.FillRoundedRect(
                x,
                y,
                width,
                height,
                BlendRgb(InkColor, Shade(0xd4d4d4), hover),
                ControlRadius
            );
        else
            _canvas.FillGlass(x, y, width, height, .1f + .1f * hover, ControlRadius);
        int color = isActive ? BackgroundColor : InkColor;
        _canvas.DrawLabel(text, x + 14, y, textWidth, height, 14, color, 1);
        _canvas.DrawIcon(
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
        float x = _contentLeft + RowNumberWidth;
        float width = _contentWidth - RowNumberWidth;
        _canvas.DrawLabel("#", _contentLeft + 2, y, 30, ColumnHeaderHeight, 13, MutedColor);
        float artistX = DrawColumnName(Translate("Title"), ListSort.Title, x + 58, y);
        DrawColumnName(Translate("Artist"), ListSort.Artist, artistX, y);
        if (width > MinWidthForAlbum)
            DrawColumnName(Translate("Album"), ListSort.Album, x + width * AlbumColumnStart, y);
        if (ShowsAddedColumn(width))
            DrawColumnName(Translate("Added"), ListSort.Added, GetAddedColumnX(x + width), y);
        string duration = Translate("Duration");
        float durationWidth =
            _canvas.MeasureText(duration, 13, 1) + (_listView.Sort == ListSort.Duration ? 16 : 0);
        DrawColumnName(duration, ListSort.Duration, _contentRight - durationWidth - 4, y);
    }

    private float DrawColumnName(string name, ListSort sort, float x, float y)
    {
        bool isSorted = _listView.Sort == sort;
        float width = _canvas.MeasureText(name, 13, 1) + 2;
        bool isHovered = _widgets.AddHitArea(x - 6, y, width + 24, ColumnHeaderHeight, () =>
            SortListBy(sort)
        );
        int color = isSorted
            ? InkColor
            : BlendRgb(MutedColor, InkColor, _widgets.GetHoverAmount(isHovered));
        _canvas.DrawLabel(name, x, y, width, ColumnHeaderHeight, 13, color, 1);
        if (isSorted)
            _canvas.DrawIcon(
                _listView.IsDescending ? Icons.ChevronDown : Icons.ChevronUp,
                x + width + 8,
                y + ColumnHeaderHeight / 2,
                9,
                color
            );
        return x + width + 24;
    }

    private bool ShowsAddedColumn(float width) =>
        width > 840
        && _page is Page.Playlist or Page.Liked
        && _tracks.Count > 0
        && _tracks[0].Added != "";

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
            if (shown[i].RecordingKey == _currentTrack?.RecordingKey)
                return i;
        return -1;
    }

    /// <summary>Goes to the song that is playing, reading the list until it appears.</summary>
    private async Task GoToCurrentTrackAsync()
    {
        if (!CanFilterList || _currentTrack == null)
            return;
        int generation = _pageGeneration;
        while (FindCurrentInList() < 0 && _hasMoreTracks && !_isLoadingTracks)
        {
            int before = _trackOffset;
            await LoadTrackPageAsync();
            if (generation != _pageGeneration || IsDisposed || _trackOffset == before)
                return;
            if (!_isTestMode)
                await Task.Delay(WholeListPauseMs);
        }
        if (generation != _pageGeneration || IsDisposed)
            return;
        int index = FindCurrentInList();
        if (index < 0)
        {
            ShowToast(Translate("The current song is not in this list."));
            return;
        }
        float rowTop = ListHeaderHeight + index * ScrollStep;
        float third = (_playerTop - TopBarHeight) / 3;
        // Drawing corrects a position beyond the end.
        _scroll = Math.Max(0, (int)((rowTop - third) / ScrollStep));
        Invalidate();
    }
}
