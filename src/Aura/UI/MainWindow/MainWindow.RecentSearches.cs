namespace Aura;

/// <summary>
/// Offers the last searches again. Only those that led somewhere are kept, because Aura searches
/// while the user is still typing.
/// </summary>
internal sealed partial class MainWindow
{
    private const int MaxRecentSearches = 8;
    private const float RecentSearchHeight = 48;

    private List<string> _recentSearches;

    private static string RecentSearchesFile => ServiceSecret.GetFile("searches");

    private List<string> RecentSearches => _recentSearches ??= ReadRecentSearches();

    private static List<string> ReadRecentSearches()
    {
        try
        {
            string text = ServiceSecret.Read(RecentSearchesFile);
            return text == "" ? [] : JsonSerializer.Deserialize<List<string>>(text) ?? [];
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next search.
            return [];
        }
    }

    private void RememberSearch()
    {
        string query = _submittedQuery;
        if (_page != Page.Search || query == "")
            return;
        RecentSearches.RemoveAll(known => IsSameSearch(known, query));
        RecentSearches.Insert(0, query);
        if (RecentSearches.Count > MaxRecentSearches)
            RecentSearches.RemoveAt(MaxRecentSearches);
        SaveRecentSearches();
    }

    private static bool IsSameSearch(string first, string second) =>
        string.Equals(first, second, StringComparison.CurrentCultureIgnoreCase);

    private void ForgetSearch(string query)
    {
        RecentSearches.Remove(query);
        SaveRecentSearches();
    }

    private void ForgetSearches()
    {
        RecentSearches.Clear();
        ServiceSecret.Delete(RecentSearchesFile);
    }

    private void SaveRecentSearches()
    {
        try
        {
            ServiceSecret.Save(RecentSearchesFile, JsonSerializer.Serialize(RecentSearches));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // They still work until Aura closes.
        }
    }

    private void SearchAgain(string query)
    {
        _inputBox.Text = query;
        _inputBox.SelectionStart = query.Length;
        _inputBox.Focus();
    }

    private void DrawRecentSearches(float y)
    {
        DrawSectionTitle(Translate("Recent searches"), y);
        string clear = Translate("Clear all");
        DrawTextLink(
            clear,
            _contentRight - _canvas.MeasureText(clear, 13, 1),
            y + 3,
            ForgetSearches
        );
        y += SectionTitleHeight;
        foreach (string query in RecentSearches)
        {
            bool isHovered = _widgets.AddHitArea(
                _contentLeft,
                y,
                _contentWidth,
                RecentSearchHeight,
                () => SearchAgain(query)
            );
            float hover = _widgets.GetHoverAmount(isHovered);
            DrawRowHighlight(_contentLeft, y, _contentWidth, RecentSearchHeight, .08f * hover);
            _canvas.DrawIcon(
                Icons.Clock,
                _contentLeft + 14,
                y + RecentSearchHeight / 2,
                16,
                MutedColor
            );
            float width = _contentWidth - 96;
            _canvas.DrawLabel(
                query,
                _contentLeft + 40,
                y,
                width,
                RecentSearchHeight,
                16,
                InkColor,
                1
            );
            _widgets.DrawIconButton(
                Icons.Close,
                _contentRight - 22,
                y + RecentSearchHeight / 2,
                () => ForgetSearch(query),
                10
            );
            y += RecentSearchHeight;
        }
    }
}
