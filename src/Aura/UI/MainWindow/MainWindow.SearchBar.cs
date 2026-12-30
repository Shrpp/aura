namespace Aura;

/// <summary>
/// The search box of the top bar. A click opens the search page, where it grows into the text
/// field. It also shows the keys of the palette, so that people learn them.
/// </summary>
internal sealed partial class MainWindow
{
    private const float SearchBarTop = 12;
    private const float SearchBarHeight = 36;
    private const float SearchBarMaxWidth = 460;
    private const float SearchBoxWidth = 280;
    private const string SearchKeys = "Ctrl K";
    private const float SearchKeySize = 21;
    private const float SearchKeysMargin = 9;
    private const float SearchBarMiddle = SearchBarTop + SearchBarHeight / 2;

    /// <summary>What the title of a list needs next to the box.</summary>
    private const float StickyTitleRoom = 200;
    private const float SearchIconSize = 20;
    private const float SearchBarPadding = 12;
    private const float SearchBarDurationMs = 260;

    private long _searchToggledAt;

    /// <summary>Where the text goes. It follows the field while it grows.</summary>
    private RectangleF _searchTextArea = new(330, SearchBarTop, 200, SearchBarHeight - 1);

    private void ToggleSearchBar()
    {
        _searchToggledAt = NowMs;
        _motion.Animate((int)SearchBarDurationMs + 20);
    }

    /// <summary>Drops the word first and then the keys when the window is narrow.</summary>
    private float GetSearchBoxWidth(float room)
    {
        const float iconOnly = SearchIconSize + 2 * SearchBarPadding;
        float withKeys = iconOnly + _canvas.MeasureKeys(SearchKeys, SearchKeySize) + 8;
        float withWord = withKeys + _canvas.MeasureText(Translate("Search"), 15) + 16;
        if (IsListPage(_page) || _page == Page.Artist)
            room -= StickyTitleRoom;
        return room >= withWord ? Math.Min(room, SearchBoxWidth)
            : room >= withKeys - StickyTitleRoom / 2 ? withKeys
            : iconOnly;
    }

    /// <param name="x">Left side of the icon, which never moves.</param>
    /// <param name="right">How far the field can reach.</param>
    /// <returns>Where the next control goes.</returns>
    private float DrawSearchBar(float x, float right)
    {
        bool isOpen = _page == Page.Search;
        float progress = _motion.GetProgress(_searchToggledAt, SearchBarDurationMs);
        float openness = isOpen ? progress : 1 - progress;
        float left = x - SearchBarPadding;
        float closedWidth = GetSearchBoxWidth(right - left);
        float openWidth = Math.Min(right - left, SearchBarMaxWidth);
        float width = closedWidth + (openWidth - closedWidth) * openness;

        bool isHovered = _widgets.AddHitArea(left, SearchBarTop, width, SearchBarHeight, () =>
        {
            if (_page == Page.Search)
                _inputBox.Focus();
            else
                Navigate(Page.Search);
        });
        float hover = _widgets.GetHoverAmount(isHovered);
        if (openness > 0)
            DrawField(_inputBox, left, SearchBarTop, width, SearchBarHeight);
        else
        {
            _canvas.FillGlass(
                left,
                SearchBarTop,
                width,
                SearchBarHeight,
                .07f + .05f * hover,
                ControlRadius
            );
            _canvas.DrawOutline(
                left,
                SearchBarTop,
                width,
                SearchBarHeight,
                .1f + .2f * hover,
                ControlRadius
            );
        }
        _canvas.DrawIcon(
            Icons.Search,
            x + SearchIconSize / 2,
            30.5f,
            SearchIconSize - 2,
            BlendRgb(MutedColor, InkColor, Math.Max(hover, openness))
        );
        if (isHovered && !isOpen)
            _widgets.SetTooltip(Translate("Search"), left + width / 2, 30);
        float textX = x + SearchIconSize + 12;
        if (isOpen)
            DrawSearchBarContent(textX, left + width);
        else if (openness <= 0)
            DrawSearchBoxHint(textX, left + width, hover);
        return left + closedWidth + 14;
    }

    private void DrawSearchBoxHint(float textX, float right, float hover)
    {
        float keysLeft = right - SearchKeysMargin - _canvas.MeasureKeys(SearchKeys, SearchKeySize);
        if (keysLeft < textX - 6)
            return;
        _canvas.DrawKeys(SearchKeys, right - SearchKeysMargin, SearchBarMiddle, SearchKeySize);
        string word = Translate("Search");
        float room = keysLeft - 8 - textX;
        if (_canvas.MeasureText(word, 15) <= room)
            _canvas.DrawLabel(
                word,
                textX,
                SearchBarTop,
                room,
                SearchBarHeight,
                15,
                BlendRgb(MutedColor, InkColor, hover)
            );
    }

    private void DrawSearchBarContent(float textX, float right)
    {
        const float clearWidth = 34;
        float endWidth =
            _searchText == ""
                ? _canvas.MeasureKeys(SearchKeys, SearchKeySize) + 2 * SearchKeysMargin
                : clearWidth;
        float textWidth = Math.Max(1, right - endWidth - textX);
        var area = new RectangleF(textX, SearchBarTop, textWidth, SearchBarHeight - 1);
        if (area != _searchTextArea)
        {
            _searchTextArea = area;
            // A control must not move while the window that holds it is being drawn.
            if (IsHandleCreated)
                BeginInvoke(LayoutInputs);
        }
        if (_searchText == "")
        {
            _canvas.DrawKeys(SearchKeys, right - SearchKeysMargin, SearchBarMiddle, SearchKeySize);
            return;
        }
        // Panels hide the real text box, and the pictures of the tests do not include it.
        if (!_inputBox.Visible || _isTestMode)
            _canvas.DrawLabel(_searchText, textX, SearchBarTop, textWidth, SearchBarHeight, 15);
        _widgets.DrawIconButton(
            Icons.Close,
            right - clearWidth / 2,
            30,
            ClearSearchText,
            10,
            false,
            30
        );
    }

    private void ClearSearchText()
    {
        _inputBox.Clear();
        _inputBox.Focus();
    }
}
