namespace Aura;

/// <summary>
/// Chooses what each section shows. Nothing appears in two of them, and what the user is looking
/// at does not change under the pointer.
/// </summary>
internal sealed partial class HomeScreen
{
    private const int MaxShortcuts = 8;
    private const int PointerRestMs = 3000;

    /// <param name="Albums">Of the same songs as the recent items, to replace the repeated ones.</param>
    private sealed record SavedHome(
        List<MediaItem> Shortcuts,
        List<MediaItem> Recent,
        List<MediaItem> Albums,
        bool HasHistory
    );

    private static string SavedFile => ServiceSecret.GetFile("home");

    private List<MediaItem> _recentAlbums = [];
    private int _arrangedVisit = -1;

    /// <summary>Liked first, and then up to seven playlists.</summary>
    internal List<MediaItem> Shortcuts { get; private set; } = [];

    /// <summary>One large cover and four small ones, or nothing.</summary>
    internal List<MediaItem> ShownRecent { get; private set; } = [];
    internal List<Song> ShownSuggestions { get; private set; } = [];
    internal List<ReleaseReader.Release> ShownReleases { get; private set; } = [];

    /// <summary>What Home had last time, so that it is not empty while Spotify answers.</summary>
    internal void ReadSaved()
    {
        Window.Releases.ReadSaved();
        try
        {
            string text = ServiceSecret.Read(SavedFile);
            var saved = text == "" ? null : JsonSerializer.Deserialize<SavedHome>(text);
            if (saved?.Shortcuts == null || saved.Recent == null || saved.Albums == null)
                return;
            Shortcuts = saved.Shortcuts;
            RecentItems.Clear();
            RecentItems.AddRange(saved.Recent);
            _recentAlbums = saved.Albums;
            HasRecentHistory = saved.HasHistory;
        }
        catch (JsonException)
        {
            // A damaged file is replaced with the next load.
        }
    }

    private void Save()
    {
        if (Library.Playlists.Items.Count == 0)
            return;
        var home = new SavedHome(
            ChooseShortcuts(),
            RecentItems.ToList(),
            _recentAlbums,
            HasRecentHistory
        );
        try
        {
            ServiceSecret.Save(SavedFile, JsonSerializer.Serialize(home));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next start waits for Spotify.
        }
    }

    internal void ForgetItem(string id)
    {
        RecentItems.RemoveAll(item => item.Id == id);
        Shortcuts.RemoveAll(item => item.Id == id);
        ShownRecent = ShownRecent.Exists(item => item.Id == id) ? ChooseRecent() : ShownRecent;
        Save();
    }

    private void ForgetContent()
    {
        ServiceSecret.Delete(SavedFile);
        RecentItems.Clear();
        _recentAlbums = [];
        Shortcuts = [];
        ShownRecent = [];
        ShownSuggestions = [];
        ShownReleases = [];
        _arrangedVisit = -1;
    }

    /// <summary>
    /// A new visit takes everything new. During the visit, a section waits until the pointer rests,
    /// and nothing moves once the user went down.
    /// </summary>
    internal void Arrange()
    {
        bool isNewVisit = _arrangedVisit != Window.PageGeneration;
        _arrangedVisit = Window.PageGeneration;
        bool isPointing = NowMs - Window.PointerMovedAt < PointerRestMs;
        List<T> Update<T>(List<T> shown, Func<List<T>> choose)
        {
            bool canChange =
                isNewVisit || Window.ScrollTarget == 0 && (!isPointing || shown.Count == 0);
            return canChange ? choose() : shown;
        }
        Shortcuts = Update(Shortcuts, ChooseShortcuts);
        ShownRecent = Update(ShownRecent, ChooseRecent);
        ShownSuggestions = Update(ShownSuggestions, ChooseSuggestions);
        ShownReleases = Update(ShownReleases, ChooseReleases);
    }

    /// <summary>
    /// Those played lately, those that changed and then others, which are not the same every day.
    /// </summary>
    private List<MediaItem> ChooseShortcuts()
    {
        var playlists = Library.Playlists.Items;
        // The ones of the last time stay until Spotify gives the list.
        if (playlists.Count == 0)
            return Shortcuts.Count > 0 ? Shortcuts : [Window.CollectionScreen.LikedShortcut];
        var recent = RecentItems
            .Select(item => playlists.Find(known => known.Id == item.Id))
            .OfType<MediaItem>();
        var others = playlists.ToArray();
        if (!IsTestMode)
            new Random(DateTime.Today.DayOfYear).Shuffle(others);
        return
        [
            Window.CollectionScreen.LikedShortcut,
            .. recent
                .Concat(playlists.Where(Library.Versions.IsChanged))
                .Concat(others)
                .DistinctBy(item => item.Id)
                .Take(MaxShortcuts - 1),
        ];
    }

    /// <summary>
    /// A playlist that is already on the page gives its place to the albums that sounded in it.
    /// </summary>
    private List<MediaItem> ChooseRecent()
    {
        var shown = Shortcuts
            .Concat(SpotifyLists.Featured)
            .Concat(SpotifyLists.Countries)
            .Select(item => item.Id)
            .ToHashSet();
        var items = RecentItems
            .Where(item => !shown.Contains(item.Id))
            .Concat(_recentAlbums)
            .DistinctBy(item => item.Id)
            .Take(RecentItemCount)
            .ToList();
        return items.Count == RecentItemCount ? items : [];
    }

    private List<Song> ChooseSuggestions()
    {
        var shown = ShownRecent.Select(item => item.Id).ToHashSet();
        var songs = Dj
            .Suggestions.Where(song => !shown.Contains(song.AlbumId) && !Dj.Taste.HasPlayed(song))
            .DistinctBy(song => song.AlbumId)
            .Take(SuggestionsShown)
            .ToList();
        return songs.Count == SuggestionsShown ? songs : [];
    }

    private List<ReleaseReader.Release> ChooseReleases()
    {
        var shown = ShownRecent
            .Select(item => item.Id)
            .Concat(ShownSuggestions.Select(song => song.AlbumId))
            .ToHashSet();
        return Window
            .Releases.Items.Where(release => !shown.Contains(release.Album.Id))
            .Take(NewsShown)
            .ToList();
    }
}
