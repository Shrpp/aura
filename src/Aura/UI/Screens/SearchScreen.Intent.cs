namespace Aura;

/// <summary>
/// Understands a sentence or a name with mistakes before asking Spotify, and always offers the
/// search of what was really typed.
/// </summary>
internal sealed partial class SearchScreen
{
    private const float InterpretationHeight = 36;

    /// <summary>What the sentence asks for, or null when it is a name.</summary>
    internal SearchIntent Intent { get; private set; }

    /// <summary>The name that the user surely meant, or null.</summary>
    internal string CorrectedQuery { get; private set; }

    /// <summary>The user prefers what they typed, until they type something else.</summary>
    private bool _isLiteral;

    private bool _needsLikedList;

    /// <summary>The filter that a mood changed, to put it back with the next text.</summary>
    private SearchFilter? _filterBefore;

    private KnownMusic Known => Window.KnownMusic;

    private string RequestQuery => Intent?.BuildQuery() ?? CorrectedQuery ?? SubmittedQuery;

    private bool HasInterpretation => Intent != null || CorrectedQuery != null || _needsLikedList;

    private void ForgetInterpretation()
    {
        Intent = null;
        CorrectedQuery = null;
        _needsLikedList = false;
        _filterBefore = null;
    }

    private void Interpret()
    {
        if (_isLiteral)
            return;
        Intent = SearchIntent.Parse(SubmittedQuery, Known.FindArtist);
        if (Intent == null)
            CorrectedQuery = NameMatch.Correct(SubmittedQuery, Known.Artists);
        else if (Intent.Mood != "" && !Intent.IsMine && Filter == SearchFilter.All)
        {
            // Spotify gives no mood for a song. People do name their playlists after one.
            _filterBefore = Filter;
            Filter = SearchFilter.Playlists;
        }
    }

    /// <summary>Looks in the list saved on this PC, so it asks Spotify for nothing.</summary>
    private async Task FindInLikedAsync()
    {
        int generation = Window.PageGeneration;
        var intent = Intent;
        Window.IsLoadingTracks = true;
        Window.GenreReader.ReadSaved();
        var liked = await Task.Run(Known.ReadLiked);
        if (generation != Window.PageGeneration || IsDisposed)
            return;
        Window.IsLoadingTracks = false;
        if (liked.Count == 0)
        {
            Intent = null;
            _needsLikedList = true;
            await FetchAsync(true);
            return;
        }
        Window.Tracks.AddRange(intent.Filter(liked, Window.GenreReader.Find));
        Filter = SearchFilter.Songs;
        Invalidate();
    }

    /// <summary>The filters of Spotify may find nothing where the plain words do.</summary>
    private async Task RetryLiterallyAsync()
    {
        bool isEmpty =
            Window.Tracks.Count + FoundArtists.Count + FoundAlbums.Count + FoundPlaylists.Count
            == 0;
        if (
            !isEmpty
            || RequestQuery == SubmittedQuery
            || Window.Page != Page.Search
            || Window.IsLoadingTracks
            || Spotify.IsLimited("search")
        )
            return;
        Intent = null;
        CorrectedQuery = null;
        await FetchAsync(true);
    }

    internal void SearchLiterally()
    {
        Filter = _filterBefore ?? Filter;
        _isLiteral = true;
        RunAndReport(SubmitAsync);
    }

    private void DrawInterpretation(float y)
    {
        string text =
            _needsLikedList ? Translate("Open Liked Songs once, so that Aura can search inside it.")
            : Intent != null ? Intent.Describe()
            : string.Format(Translate("Results for “{0}”"), CorrectedQuery);
        float textWidth = Math.Min(ContentWidth * .6f, Canvas.MeasureText(text, 14, 1) + 4);
        Canvas.DrawLabel(text, ContentLeft, y - 4, textWidth, 24, 14, InkColor, 1);
        if (!_needsLikedList)
            Window.GuideScreen.DrawTextLink(
                string.Format(Translate("Search “{0}” instead"), SubmittedQuery),
                ContentLeft + textWidth + 18,
                y - 4,
                SearchLiterally
            );
    }
}
