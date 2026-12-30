using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    private void TestListEditing(Action<bool, string> check)
    {
        TestListViews(check);
        TestSavedLibrary(check);
        TestGenres(check);
        TestRecentSearches(check);
        TestClosingToTray(check);
        TestPlaylistEditing(check);
        TestSavedItems(check);
        TestQueueEditing(check);
    }

    private static Song CreateListSong(
        string id,
        string title,
        string artist = "Sail",
        int year = 0,
        string added = "",
        int duration = 1000
    ) =>
        new("spotify:track:" + id, title, artist, duration)
        {
            ArtistId = artist,
            Year = year,
            Added = added,
        };

    private static string JoinIds(IEnumerable<Song> tracks) =>
        string.Concat(tracks.Select(track => track.Id[^1]));

    private static void TestListViews(Action<bool, string> check)
    {
        List<Song> tracks =
        [
            CreateListSong("a", "Óxido", "Sail", 1994, "2024-01-02T00:00:00Z", 300),
            CreateListSong("b", "norte", "Mist", 2021, "2025-01-02T00:00:00Z", 100),
            CreateListSong("c", "Zinc", "Sail", 1999, "2023-01-02T00:00:00Z", 200),
        ];
        string Show(ListView view) =>
            JoinIds(view.Apply(tracks, artist => artist == "Sail" ? ["rock"] : []));
        check(
            Show(new(Sort: ListSort.Title)) == "bac"
                && Show(new(Sort: ListSort.Artist)) == "bac"
                && Show(new(Sort: ListSort.Added, IsDescending: true)) == "bac"
                && Show(new(Sort: ListSort.Duration)) == "bca"
                && JoinIds(tracks) == "abc",
            "lists sort by each column without changing the original"
        );
        check(
            Show(new(Artist: "Sail")) == "ac"
                && Show(new(Decade: 1990)) == "ac"
                && Show(new(Decade: 2020)) == "b"
                && Show(new(Genre: "rock", Text: "oxido")) == "a",
            "filters by artist, decade and genre work together with the text"
        );
        using var window = new MainWindow(true);
        window._page = Page.Liked;
        window._tracks.AddRange(tracks);
        window.SortListBy(ListSort.Title);
        bool isAscending = JoinIds(window.ShownTracks) == "bac";
        window.SortListBy(ListSort.Title);
        bool isDescending = JoinIds(window.ShownTracks) == "cab";
        window.SortListBy(ListSort.Title);
        check(
            isAscending && isDescending && JoinIds(window.ShownTracks) == "abc",
            "a third click returns to the order of the list"
        );
        var today = new DateTime(2026, 5, 10);
        check(
            FormatAdded("", today) == ""
                && FormatAdded("2026-05-10T12:00:00Z", today) == Translate("Today")
                && FormatAdded("2026-05-09T12:00:00Z", today) == Translate("Yesterday"),
            "the date added is written in words when it is recent"
        );
        window.DisposeGraphics();
    }

    private static void TestSavedLibrary(Action<bool, string> check)
    {
        Song[] all = "abcdef".Select(id => CreateListSong(id.ToString(), "T" + id)).ToArray();
        List<Song> known = [all[2], all[3], all[4], all[5]];
        string Merge(List<Song> page, int total) =>
            LikedSongs.MergeFirstPage(known, 4, page, total) is { } merged ? JoinIds(merged) : null;
        check(
            Merge([all[0], all[1], all[2]], 6) == "abcdef"
                && Merge([all[2], all[3]], 4) == "cdef"
                && Merge([all[2], all[4]], 3) == "cef"
                && Merge([all[0], all[1]], 6) == null
                && Merge([all[2], all[3]], 3) == null,
            "a saved list only asks for what changed, or starts again if it does not match"
        );
    }

    private static void TestGenres(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window._page = Page.Liked;
        window._tracks.Add(CreateListSong("a", "One", "artist1"));
        window._tracks.Add(CreateListSong("b", "Two", "artist2"));
        window.RunAndReport(window.LoadGenresAsync);
        server.Reply("""{"artists":[{"id":"artist1","genres":["latin rock"]},{"id":"artist2"}]}""");
        check(
            Eventually(() => window.GetGenreChoices().Count == 1)
                && window.GetGenreChoices()[0].Text.StartsWith("Latin rock")
                && !window._genreReader.IsUnavailable
                && server.Requests[0].Path == "/v1/artists?ids=artist1,artist2",
            "genres come from the artists of the list"
        );
        window._genreReader.Forget();
        window.RunAndReport(window.LoadGenresAsync);
        server.Reply("""{"artists":[{"id":"artist1"},{"id":"artist2"}]}""");
        check(
            Eventually(() => window._genreReader.IsUnavailable) && window.ToastText != "",
            "the genre filter goes away and says why when Spotify sends none"
        );
        window.DisposeGraphics();
    }

    private static void TestRecentSearches(Action<bool, string> check)
    {
        using var window = new MainWindow(true);
        window._page = Page.Search;
        window._recentSearches = [];
        for (int i = 0; i < MaxRecentSearches + 2; i++)
        {
            window._submittedQuery = "search " + i;
            window.RememberSearch();
        }
        window._submittedQuery = "SEARCH 5";
        window.RememberSearch();
        check(
            window.RecentSearches.Count == MaxRecentSearches
                && window.RecentSearches[0] == "SEARCH 5"
                && !window.RecentSearches.Contains("search 5"),
            "recent searches are few, without copies and with the last one first"
        );
        window.ForgetSearches();
        check(window.RecentSearches.Count == 0, "signing out forgets the searches");
        window.DisposeGraphics();
    }

    private static void TestClosingToTray(Action<bool, string> check)
    {
        using var window = new MainWindow(true);
        window._settings.KeepsPlayingOnClose = true;
        window._isPlaying = false;
        check(
            !window.StaysOpenOnClose(CloseReason.UserClosing),
            "closing without music closes Aura"
        );
        window._isPlaying = true;
        check(
            !window.StaysOpenOnClose(CloseReason.WindowsShutDown),
            "Aura never delays turning off the PC"
        );
        window.DisposeGraphics();
    }

    private static void TestPlaylistEditing(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var mine = new MediaItem("mine", "Mia", Count: 2, OwnerId: "me");
        var other = new MediaItem("other", "Foreign", OwnerId: "someone");
        window._ownUserId = "me";
        window._library.Playlists.Items.AddRange([mine, other]);
        check(
            window.CanEdit(mine)
                && !window.CanEdit(other)
                && window.CanEdit(other with { IsCollaborative = true }),
            "only own and shared playlists can change"
        );
        Song first = CreateListSong("a", "One");
        Song second = CreateListSong("b", "Two");
        window.RunAndReport(() => window.AddToPlaylistAsync(mine, [first]));
        server.Reply("""{"snapshot_id":"x"}""", HttpStatusCode.Created);
        check(
            Eventually(() => window._library.Playlists.Items[0].Count == 3)
                && server.Requests[^1].Path == "/v1/playlists/mine/items"
                && server.Requests[^1].Body == """{"uris":["spotify:track:a"]}""",
            "add a song to a playlist"
        );
        window._page = Page.Playlist;
        window._currentItem = mine;
        window._tracks.AddRange([first, second]);
        window._trackOffset = window._trackTotal = 2;
        window.RunAndReport(() => window.RemoveFromPlaylistAsync(mine, [first]));
        check(window._tracks.Count == 2, "a song stays until Spotify confirms");
        server.Reply("""{"snapshot_id":"y"}""");
        check(
            Eventually(() => window._tracks.Count == 1)
                && window._trackTotal == 1
                && server.Requests[^1].Body == """{"items":[{"uri":"spotify:track:a"}]}""",
            "remove a song from a playlist"
        );
        window._toast.Action();
        server.Reply("""{"snapshot_id":"z"}""", HttpStatusCode.Created);
        check(
            Eventually(() => window._tracks.Count == 2)
                && window._tracks[0] == first
                && server.Requests[^1].Body == """{"uris":["spotify:track:a"],"position":0}""",
            "undo returns the song to its place"
        );
        window._listView = window._listView with { Text = "one" };
        window.OpenNewPlaylist([first]);
        window._inputBox.Text = "Journey";
        window.RunAndReport(window.CreatePlaylistAsync);
        check(
            window._overlay == Overlay.None
                && window._inputBox.Text == "one"
                && window._listView.Text == "one",
            "naming a playlist does not touch the text of the page"
        );
        server.Reply(
            """{"id":"new1","name":"Journey","owner":{"id":"me","display_name":"Yo"}}""",
            HttpStatusCode.Created
        );
        Eventually(() => server.Requests.Count == 5);
        server.Reply("""{"snapshot_id":"w"}""", HttpStatusCode.Created);
        check(
            Eventually(() => window._library.Playlists.Items[0].Count == 1)
                && window._library.Playlists.Items[0].Name == "Journey"
                && server.Requests[3].Path == "/v1/me/playlists"
                && server.Requests[3].Body.Contains("\"public\":false")
                && server.Requests[4].Path == "/v1/playlists/new1/items",
            "create a private playlist with the song"
        );
        var limited = new SpotifyClient(new SlowServer(), "user-library-read");
        using var noPermission = new MainWindow(true, testApi: limited);
        check(
            !noPermission.HasPlaylistPermission() && noPermission._overlay == Overlay.Welcome,
            "without the permission, Aura asks for it"
        );
        noPermission.DisposeGraphics();
        window.DisposeGraphics();
    }

    private static void TestSavedItems(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window._page = Page.Artist;
        window._currentItem = new("artist1", "Sail");
        window._library.Artists.Items.Add(new("artist2", "Mist"));
        window.RunAndReport(window.TogglePageItemAsync);
        check(!window.IsPageItemSaved, "following shows once Spotify confirms");
        server.Reply("");
        check(
            Eventually(() => window.IsPageItemSaved)
                && window._library.Artists.Items[0].Name == "Sail"
                && server.Requests[0].Path == "/v1/me/library?uris=spotify%3Aartist%3Aartist1",
            "follow an artist from their page"
        );
        Eventually(() => !window._library.IsSaving);
        window.RunAndReport(window.TogglePageItemAsync);
        server.Reply("");
        check(
            Eventually(() => !window.IsPageItemSaved) && window._library.Artists.Items.Count == 1,
            "stop following an artist"
        );
        window.DisposeGraphics();
    }

    private static void TestQueueEditing(Action<bool, string> check)
    {
        var server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var tracks = "abcdefg".Select(id => CreateListSong(id.ToString(), "T" + id)).ToList();
        window._currentTrack = tracks[0];
        window._playbackSource = new("List", "spotify:playlist:x", tracks);
        // Spotify only shows a part of what follows.
        window._upcoming.AddRange(tracks.Skip(1).Take(3));
        window._isPlaying = true;
        window.RemoveFromQueue(1);
        check(
            JoinIds(window._upcoming) == "bdefg" && !window.IsQueueShuffled,
            "removing a song keeps the rest of the playlist and is not a shuffle"
        );
        check(
            window._pendingShuffle.Count == 5 && server.Requests.Count == 0,
            "the new queue does not interrupt the song that plays"
        );
        window._isPlaying = false;
        window.PlayNext(2);
        check(
            JoinIds(window._upcoming) == "ebdfg"
                && window._pendingShuffle.Count == 5
                && server.Requests.Count == 0,
            "in pause, the change waits until the music returns"
        );
        window._queueRowsTop = 0;
        window._overlayScroll = 0;
        window.StartQueueDrag(0);
        window.DragQueueRow(ScrollStep * 2.5f);
        window.FinishQueueDrag();
        check(JoinIds(window._upcoming) == "bdefg", "drag a song to another place");
        window.ToggleOverlay(Overlay.Queue, false);
        window.ClientSize = new(1170, 758);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        window.DrawWindow(graphics);
        window._widgets.Pointer = new(900, window._queueRowsTop + 20);
        window.DrawWindow(graphics);
        var grip = window
            ._widgets.HitAreas.Where(area =>
                area.Bounds.Y >= window._queueRowsTop && area.Bounds.Width == 30
            )
            .MinBy(area => area.Bounds.X)
            .Bounds;
        MouseEventArgs At(float y) => new(MouseButtons.Left, 1, (int)grip.X + 15, (int)y, 0);
        window.OnMouseDown(At(grip.Y + 15));
        window.OnMouseMove(At(grip.Y + 15 + ScrollStep));
        window.OnMouseUp(At(grip.Y + 15 + ScrollStep));
        check(JoinIds(window._upcoming) == "dbefg", "the handle of a row follows the mouse");
        window.StartQueueDrag(0);
        window._upcoming.Clear();
        window.DragQueueRow(100);
        window.FinishQueueDrag();
        check(window._draggedQueueRow == -1, "a queue that empties while dragging is harmless");
        window.DisposeGraphics();
    }
}
