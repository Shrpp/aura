namespace Aura;

/// <summary>
/// The values of a filter, below its button. Each one says how many songs it leaves, and the list
/// behind changes at once. It stays open so that the user can choose several.
/// </summary>
internal sealed class FilterPanel(MainWindow window) : AppScreen(window)
{
    private const float Width = 340;
    private const float Padding = 10;
    private const float FieldHeight = 40;
    private const float FooterHeight = 42;
    private const float RowHeight = 44;
    private const float CountWidth = 52;
    private const int MinRows = 3;
    private const int MaxRows = 9;

    private PointF _place;
    private List<FilterChoice> _choices = [];
    private object _choicesState;

    internal ListFilter Filter { get; private set; }

    internal bool IsOpen => Window.OpenOverlay == MainWindow.Overlay.Filter;

    /// <summary>A list can have hundreds of artists, but only some decades.</summary>
    private bool HasField => Filter is ListFilter.Artist or ListFilter.Album;

    private bool HasPictures => HasField;

    private ListView View => Window.TrackListScreen.ListView;

    private float RowsTop => Padding + (HasField ? FieldHeight + 8 : 0);

    /// <param name="place">The lower left corner of the button.</param>
    internal void Open(ListFilter filter, PointF place)
    {
        Filter = filter;
        _place = place;
        _choicesState = null;
        Window.ToggleOverlay(MainWindow.Overlay.Filter);
        Window.InputBox.PlaceholderText = GetName(filter);
        Window.InputBox.Text = "";
        Window.LayoutInputs();
        if (HasField)
            Window.InputBox.Focus();
        Window.TrackListScreen.ReadWholeList();
    }

    internal static string GetName(ListFilter filter) =>
        filter switch
        {
            ListFilter.Artist => Translate("Artist"),
            ListFilter.Album => Translate("Album"),
            ListFilter.Era => Translate("Era"),
            ListFilter.Added => Translate("Added"),
            _ => Translate("Duration"),
        };

    /// <param name="example">A song with this value. Only albums need it.</param>
    internal static string GetValueName(ListFilter filter, string value, Song example) =>
        (filter, value) switch
        {
            (ListFilter.Album, _) => example?.Album ?? GetName(filter),
            (ListFilter.Era, _) => FormatDecade(int.Parse(value, CultureInfo.InvariantCulture)),
            (ListFilter.Added, ListView.LastWeek) => Translate("Last 7 days"),
            (ListFilter.Added, ListView.LastMonth) => Translate("Last 30 days"),
            (ListFilter.Length, ListView.Short) => Translate("Under 3 min"),
            (ListFilter.Length, ListView.Medium) => Translate("3 to 5 min"),
            (ListFilter.Length, _) => Translate("Over 5 min"),
            _ => value,
        };

    private static string FormatDecade(int decade) =>
        string.Format(Translate("{0}s"), decade < 2000 ? decade % 100 : decade);

    /// <summary>They are counted again only when the songs or the other filters change.</summary>
    internal List<FilterChoice> Choices
    {
        get
        {
            var others = View.Without(Filter);
            var state = (
                Filter,
                Window.PageGeneration,
                Window.Tracks.Count,
                others.Text,
                string.Join("\n", others.Chosen)
            );
            if (!state.Equals(_choicesState))
            {
                _choices = View.CountChoices(Window.Tracks, Filter, DateTime.Today);
                _choicesState = state;
            }
            return _choices;
        }
    }

    internal List<FilterChoice> ShownChoices
    {
        get
        {
            string text = HasField ? Window.InputBox.Text.Trim() : "";
            return text == ""
                ? Choices
                : Choices
                    .Where(choice =>
                        ListView.MatchesText(
                            GetValueName(Filter, choice.Value, choice.Example),
                            text
                        )
                    )
                    .ToList();
        }
    }

    internal RectangleF GetBounds()
    {
        float windowWidth = Window.ClientSize.Width / Canvas.Scale;
        float bottom = Window.ClientSize.Height / Canvas.Scale - MainWindow.PlayerHeight - 8;
        float fixedHeight = RowsTop + FooterHeight;
        int rows = Math.Clamp((int)((bottom - _place.Y - fixedHeight) / RowHeight), 4, MaxRows);
        float height = fixedHeight + Math.Clamp(Choices.Count, MinRows, rows) * RowHeight;
        return new(
            Math.Min(_place.X, windowWidth - Width - 12),
            Math.Max(MainWindow.TopBarHeight, Math.Min(_place.Y, bottom - height)),
            Width,
            height
        );
    }

    /// <summary>Places the text box of the page.</summary>
    internal void Layout()
    {
        var panel = GetBounds();
        Window.PlaceField(
            Window.InputBox,
            panel.X + Padding + 38,
            panel.Y + Padding,
            Width - 2 * Padding - 52,
            FieldHeight - 1,
            15
        );
    }

    internal bool ShowsField => IsOpen && HasField;

    internal void ToggleFirst()
    {
        if (ShownChoices.FirstOrDefault() is FilterChoice choice)
            Toggle(choice);
    }

    private void Toggle(FilterChoice choice) =>
        Window.TrackListScreen.ChangeListView(View.Toggle(Filter, choice.Value));

    internal void Draw(float x, float y, float height)
    {
        if (HasField)
            DrawSearch(x + Padding, y + Padding);
        var shown = ShownChoices;
        float rowsY = y + RowsTop;
        float rowsHeight = height - RowsTop - FooterHeight;
        int visible = (int)(rowsHeight / RowHeight + .01f);
        var panel = Window.QueuePanel;
        panel.ScrollLimit = Math.Max(0, shown.Count - visible);
        panel.Scroll = Math.Clamp(panel.Scroll, 0, panel.ScrollLimit);
        int most = shown.Count == 0 ? 1 : shown.Max(choice => choice.Count);
        var chosen = View.GetChosen(Filter);
        for (int i = 0; i < visible && panel.Scroll + i < shown.Count; i++)
        {
            var choice = shown[panel.Scroll + i];
            DrawChoice(
                choice,
                chosen.Contains(choice.Value),
                (float)choice.Count / most,
                x + Padding,
                rowsY + i * RowHeight
            );
        }
        if (shown.Count == 0)
            Canvas.DrawLabel(
                Window.TrackListScreen.IsReadingWholeList
                    ? Translate("Loading…")
                    : Translate("Nothing matches your search."),
                x + Padding + 10,
                rowsY,
                Width - 2 * Padding - 20,
                RowHeight,
                14,
                MutedColor
            );
        if (panel.ScrollLimit > 0)
        {
            float thumb = Math.Max(24, rowsHeight * visible / shown.Count);
            float travelled = (float)panel.Scroll / panel.ScrollLimit;
            Canvas.FillGlass(
                x + Width - 7,
                rowsY + travelled * (rowsHeight - thumb),
                3,
                thumb,
                .3f,
                1.5f
            );
        }
        DrawFooter(x, y + height - FooterHeight, chosen.Length);
    }

    private void DrawSearch(float x, float y)
    {
        const float width = Width - 2 * Padding;
        Window.DrawField(Window.InputBox, x, y, width, FieldHeight);
        Canvas.DrawIcon(Icons.Search, x + 20, y + FieldHeight / 2, 15, MutedColor);
        // The pictures of the tests do not include the real text box.
        if (IsTestMode)
            Canvas.DrawLabel(
                Window.InputBox.Text == "" ? Window.InputBox.PlaceholderText : Window.InputBox.Text,
                x + 38,
                y,
                width - 52,
                FieldHeight,
                15,
                Window.InputBox.Text == "" ? MutedColor : InkColor
            );
    }

    /// <param name="part">How many songs it has, next to the value that has the most.</param>
    private void DrawChoice(FilterChoice choice, bool isChosen, float part, float x, float y)
    {
        const float width = Width - 2 * Padding;
        const float middle = RowHeight / 2;
        bool isHovered = Widgets.AddHitArea(x, y, width, RowHeight, () => Toggle(choice));
        Canvas.FillGlass(
            x,
            y + 1,
            width,
            RowHeight - 2,
            (isChosen ? .1f : 0) + .07f * Widgets.GetHoverAmount(isHovered),
            6
        );
        DrawCheckBox(x + 10, y + middle - 9, isChosen);
        float textX = x + 40;
        if (HasPictures)
        {
            if (Filter == ListFilter.Artist)
                Window.SearchScreen.DrawRoundCover(choice.Example.Cover, textX, y + 7, 30);
            else
                DrawCover(choice.Example.Cover, textX, y + 7, 30);
            textX += 42;
        }
        float textWidth = x + width - CountWidth - textX;
        float barWidth = 0;
        if (!HasPictures)
        {
            // The bars compare the values at a glance.
            const float nameWidth = 128;
            barWidth = textWidth - nameWidth;
            textWidth = nameWidth - 8;
            Canvas.FillGlass(textX + nameWidth, y + middle - 3, barWidth, 6, .08f, 3);
            Canvas.FillRoundedRect(
                textX + nameWidth,
                y + middle - 3,
                Math.Max(6, barWidth * part),
                6,
                isChosen ? InkColor : Window.Backdrop.AccentColor,
                3
            );
        }
        Canvas.DrawLabel(
            GetValueName(Filter, choice.Value, choice.Example),
            textX,
            y,
            textWidth,
            RowHeight,
            14,
            InkColor,
            isChosen ? 1 : 0
        );
        Canvas.DrawLabel(
            choice.Count.ToString("N0", CurrentCulture),
            x + width - CountWidth,
            y,
            CountWidth - 10,
            RowHeight,
            13,
            MutedColor,
            0,
            2
        );
    }

    private void DrawCheckBox(float x, float y, bool isChecked)
    {
        const float size = 18;
        if (!isChecked)
        {
            Canvas.DrawOutline(x, y, size, size, .4f, 5);
            return;
        }
        Canvas.FillRoundedRect(x, y, size, size, InkColor, 5);
        Canvas.DrawIcon(Icons.CheckMark, x + size / 2, y + size / 2, 11, BackgroundColor);
    }

    /// <summary>How much of the list was read, and a way to choose nothing.</summary>
    private void DrawFooter(float x, float y, int chosenCount)
    {
        Canvas.DrawRule(x + Padding, y + 2, Width - 2 * Padding);
        string text = Window.TrackListScreen.IsReadingWholeList
            ? $"{Window.Tracks.Count.ToString("N0", CurrentCulture)} / {Window.TrackListScreen.TrackTotal.ToString("N0", CurrentCulture)}"
            : MainWindow.FormatTrackCount(Window.TrackListScreen.ShownTracks.Count);
        Canvas.DrawLabel(text, x + Padding + 10, y + 2, 180, FooterHeight - 2, 13, MutedColor);
        if (chosenCount == 0)
            return;
        string clear = Translate("Clear filter");
        Window.GuideScreen.DrawTextLink(
            clear,
            x + Width - Padding - 10 - Canvas.MeasureText(clear, 13, 1),
            y + 10,
            () => Window.TrackListScreen.ChangeListView(View.Without(Filter))
        );
    }
}
