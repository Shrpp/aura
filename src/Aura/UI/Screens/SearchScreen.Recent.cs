namespace Aura;

/// <summary>
/// Offers the last searches again. Only those that led somewhere are kept, because Aura searches
/// while the user is still typing.
/// </summary>
internal sealed partial class SearchScreen
{
    internal const int MaxRecentSearches = 8;
    private const float RecentSearchHeight = 48;
    internal List<string> Recent { get; set; }
    private static string RecentSearchesFile => ServiceSecret.GetFile("searches");

    internal List<string> RecentSearches => Recent ??= ReadRecentSearches();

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

    internal void Remember()
    {
        string query = SubmittedQuery;
        if (Window.Page != Page.Search || query == "")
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

    internal void ForgetRecent()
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
        Window.InputBox.Text = query;
        Window.InputBox.SelectionStart = query.Length;
        Window.InputBox.Focus();
    }

    private void DrawRecentSearches(float y)
    {
        Window.HomeScreen.DrawSectionTitle(Translate("Recent searches"), y);
        string clear = Translate("Clear all");
        Window.GuideScreen.DrawTextLink(
            clear,
            ContentRight - Canvas.MeasureText(clear, 13, 1),
            y + 3,
            ForgetRecent
        );
        y += HomeScreen.SectionTitleHeight;
        foreach (string query in RecentSearches)
        {
            bool isHovered = Widgets.AddHitArea(
                ContentLeft,
                y,
                ContentWidth,
                RecentSearchHeight,
                () => SearchAgain(query)
            );
            float hover = Widgets.GetHoverAmount(isHovered);
            Window.DrawRowHighlight(ContentLeft, y, ContentWidth, RecentSearchHeight, .08f * hover);
            Canvas.DrawIcon(
                Icons.Clock,
                ContentLeft + 14,
                y + RecentSearchHeight / 2,
                16,
                MutedColor
            );
            float width = ContentWidth - 96;
            Canvas.DrawLabel(
                query,
                ContentLeft + 40,
                y,
                width,
                RecentSearchHeight,
                16,
                InkColor,
                1
            );
            Widgets.DrawIconButton(
                Icons.Close,
                ContentRight - 22,
                y + RecentSearchHeight / 2,
                () => ForgetSearch(query),
                10
            );
            y += RecentSearchHeight;
        }
    }
}
