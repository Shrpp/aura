namespace Aura;

/// <summary>
/// The search icon of the top bar. It grows into a text field when the search page opens and
/// shrinks back when the user leaves it.
/// </summary>
internal sealed partial class MainWindow
{
    private const float SearchBarTop = 12;
    private const float SearchBarHeight = 36;
    private const float SearchBarMaxWidth = 460;
    private const float SearchIconSize = 20;
    private const float SearchBarPadding = 12;
    private const float SearchBarDurationMs = 260;

    private long _searchToggledAt;

    /// <summary>Where the text goes. It follows the field while it grows.</summary>
    private RectangleF _searchTextArea = new(330, SearchBarTop, 200, SearchBarHeight - 1);

    private void ToggleSearchBar()
    {
        _searchToggledAt = NowMs;
        Animate((int)SearchBarDurationMs + 20);
    }

    /// <param name="x">Left side of the icon, which never moves.</param>
    /// <param name="right">How far the field can reach.</param>
    /// <returns>Where the next control goes.</returns>
    private float DrawSearchBar(float x, float right)
    {
        bool isOpen = _page == Page.Search;
        float progress = GetAnimationProgress(_searchToggledAt, SearchBarDurationMs);
        float openness = isOpen ? progress : 1 - progress;
        float left = x - SearchBarPadding;
        float closedWidth = SearchIconSize + 2 * SearchBarPadding;
        float openWidth = Math.Min(right - left, SearchBarMaxWidth);
        float width = closedWidth + (openWidth - closedWidth) * openness;

        bool isHovered = AddHitArea(left, SearchBarTop, width, SearchBarHeight, () =>
        {
            if (_page == Page.Search)
                _inputBox.Focus();
            else
                Navigate(Page.Search);
        });
        float hover = GetHoverAmount(isHovered);
        if (openness > 0)
            DrawField(_inputBox, left, SearchBarTop, width, SearchBarHeight);
        DrawIcon(
            Icons.Search,
            x + SearchIconSize / 2,
            30.5f,
            SearchIconSize - 2 * openness,
            BlendRgb(MutedColor, InkColor, Math.Max(hover, openness))
        );
        if (isHovered && !isOpen)
            SetTooltip(Translate("Search"), x + SearchIconSize / 2, 30);
        if (isOpen)
            DrawSearchBarContent(x + SearchIconSize + 12, left + width);
        return x + SearchIconSize + 26;
    }

    private void DrawSearchBarContent(float textX, float right)
    {
        const float clearWidth = 34;
        float textWidth = Math.Max(1, right - clearWidth - textX);
        var area = new RectangleF(textX, SearchBarTop, textWidth, SearchBarHeight - 1);
        if (area != _searchTextArea)
        {
            _searchTextArea = area;
            // A control must not move while the window that holds it is being drawn.
            if (IsHandleCreated)
                BeginInvoke(LayoutInputs);
        }
        if (_searchText == "")
            return;
        // Panels hide the real text box, and the pictures of the tests do not include it.
        if (!_inputBox.Visible || _isTestMode)
            DrawLabel(_searchText, textX, SearchBarTop, textWidth, SearchBarHeight, 15);
        DrawIconButton(Icons.Close, right - clearWidth / 2, 30, ClearSearchText, 10, false, 30);
    }

    private void ClearSearchText()
    {
        _inputBox.Clear();
        _inputBox.Focus();
    }
}
