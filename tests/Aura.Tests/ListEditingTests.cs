using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    private void TestListEditing(Action<bool, string> check)
    {
        TestListViews(check);
        TestSavedLibrary(check);
        TestFilterPanel(check);
        TestDeletingPlaylist(check);
        TestRecentSearches(check);
        TestClosingToTray(check);
        TestPlaylistEditing(check);
        TestPlaylistDetails(check);
        TestCoverUpload(check);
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
        string Show(ListView view) => JoinIds(view.Apply(tracks, new DateTime(2025, 1, 10)));
        ListView Choose(params (ListFilter, string)[] chosen) => new() { Chosen = chosen };
        check(
            Show(new(Sort: ListSort.Title)) == "bac"
                && Show(new(Sort: ListSort.Artist)) == "bac"
                && Show(new(Sort: ListSort.Added, IsDescending: true)) == "bac"
                && Show(new(Sort: ListSort.Duration)) == "bca"
                && JoinIds(tracks) == "abc",
            "lists sort by each column without changing the original"
        );
        check(
            Show(Choose((ListFilter.Artist, "Sail"))) == "ac"
                && Show(Choose((ListFilter.Era, "1990"))) == "ac"
                && Show(Choose((ListFilter.Era, "1990"), (ListFilter.Era, "2020"))) == "abc"
                && Show(Choose((ListFilter.Added, ListView.LastMonth))) == "b"
                && Show(Choose((ListFilter.Added, "2024"))) == "a"
                && Show(Choose((ListFilter.Length, ListView.Short))) == "abc"
                && Show(Choose((ListFilter.Artist, "Sail")) with { Text = "oxido" }) == "a",
            "the filters work together with the text, and each one accepts several values"
        );
        using var window = new MainWindow(true);
        window.Page = Page.Liked;
        window.Tracks.AddRange(tracks);
        window.TrackListScreen.SortListBy(ListSort.Title);
        bool isAscending = JoinIds(window.TrackListScreen.ShownTracks) == "bac";
        window.TrackListScreen.SortListBy(ListSort.Title);
        bool isDescending = JoinIds(window.TrackListScreen.ShownTracks) == "cab";
        window.TrackListScreen.SortListBy(ListSort.Title);
        check(
            isAscending && isDescending && JoinIds(window.TrackListScreen.ShownTracks) == "abc",
            "a third click returns to the order of the list"
        );
        var today = new DateTime(2026, 5, 10);
        check(
            TrackListScreen.FormatAdded("", today) == ""
                && TrackListScreen.FormatAdded("2026-05-10T12:00:00Z", today) == Translate("Today")
                && TrackListScreen.FormatAdded("2026-05-09T12:00:00Z", today)
                    == Translate("Yesterday"),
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

    private static void TestFilterPanel(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Page = Page.Liked;
        window.ClientSize = new(1170, 758);
        for (int i = 0; i < 12; i++)
            window.Tracks.Add(
                CreateListSong(
                    "s" + (char)('a' + i),
                    "One",
                    i < 6 ? "Óscar" : "Mist " + i,
                    1990 + i
                )
            );
        var panel = window.FilterPanel;
        panel.Open(ListFilter.Artist, new(40, 300));
        check(
            panel.Choices.Count == 7
                && panel.Choices[0] is { Value: "Óscar", Count: 6 }
                && panel.ShowsField,
            "the artists with more songs go first"
        );
        window.InputBox.Text = "oscar";
        panel.ToggleFirst();
        window.InputBox.Text = "mist 7";
        panel.ToggleFirst();
        check(
            window.TrackListScreen.ShownTracks.Count == 7
                && window.OpenOverlay == Overlay.Filter
                && window.TrackListScreen.DescribeFilter(ListFilter.Artist) == "Óscar +1",
            "the panel finds without accents and lets choose several artists"
        );
        window.CloseOverlay();
        panel.Open(ListFilter.Era, new(40, 300));
        check(
            panel.Choices.Single() is { Value: "1990", Count: 7 },
            "each filter counts what the others leave"
        );
        window.CloseOverlay();
        check(
            window.InputBox.Text == "" && window.TrackListScreen.ShownTracks.Count == 7,
            "closing the panel keeps the filters"
        );
        window.DisposeGraphics();
    }

    private static void TestDeletingPlaylist(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var mine = new MediaItem("mine", "Mia", Count: 2, OwnerId: "me");
        var other = new MediaItem("other", "Foreign", OwnerId: "someone");
        var official = new MediaItem("37i9dQZF1DX4sWSpwq3LiO", "Piano", OwnerId: "spotify");
        window.PlaylistEditor.OwnUserId = "me";
        window.Library.Playlists.Items.AddRange([mine, other, official]);
        window.Page = Page.Playlists;
        var collection = window.CollectionScreen;
        string Show(CollectionScreen.PlaylistGroup group)
        {
            collection.Group = group;
            return string.Join(" ", collection.GetShownPlaylists().Select(item => item.Name));
        }
        string liked = collection.LikedShortcut.Name;
        check(
            Show(CollectionScreen.PlaylistGroup.Own) == liked + " Mia"
                && Show(CollectionScreen.PlaylistGroup.Saved) == "Foreign"
                && Show(CollectionScreen.PlaylistGroup.Spotify) == "Piano",
            "the playlists are grouped by who made them"
        );
        collection.Order = CollectionScreen.PlaylistOrder.Name;
        check(
            Show(CollectionScreen.PlaylistGroup.All) == liked + " Foreign Mia Piano",
            "the playlists can go by name"
        );
        bool Offers(MediaItem item) =>
            window
                .GetMenuActions(new(null, item, Page.Playlist))
                .Exists(entry => entry.Text == Translate("Delete playlist"));
        Pump(window.DeletePlaylistPanel.DeleteAsync(other));
        check(
            Offers(mine) && !Offers(other) && !Offers(official) && server.Requests.Count == 0,
            "only the playlists of the user can be deleted"
        );
        window.History.Add(new(Page.Playlists, null, 0, null));
        window.Page = Page.Playlist;
        window.CurrentItem = mine;
        window.RunAndReport(() => window.DeletePlaylistPanel.DeleteAsync(mine));
        server.Reply("");
        check(
            Eventually(() => window.Library.Playlists.Items.Count == 2)
                && Eventually(() => window.Page == Page.Playlists)
                && server.Requests[0].Path == "/v1/me/library?uris=spotify%3Aplaylist%3Amine",
            "deleting a playlist takes it out and leaves its page"
        );
        window.Notices.Current.Action();
        server.Reply("");
        check(
            Eventually(() => window.Library.Playlists.Items[0].Id == "mine")
                && server.Requests.Count == 2,
            "a deleted playlist can come back"
        );
        window.DisposeGraphics();
    }

    private static void TestRecentSearches(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var search = window.SearchScreen;
        window.Page = Page.Search;
        search.Recent = [];
        for (int i = 0; i < SearchScreen.MaxRecentSearches + 2; i++)
        {
            search.SubmittedQuery = "search " + i;
            search.Remember();
        }
        search.SubmittedQuery = "SEARCH 5";
        search.Remember();
        check(
            search.RecentSearches.Count == SearchScreen.MaxRecentSearches
                && search.RecentSearches[0].Text == "SEARCH 5"
                && !search.RecentSearches.Exists(known => known.Text == "search 5"),
            "recent searches are few, without copies and with the last one first"
        );

        search.Recent = [];
        search.SubmittedQuery = "sail";
        search.Remember();
        Song song = CreateListSong("a", "One");
        search.RememberFound(new(Artist: new("sail", "Sail")));
        search.RememberFound(new(Playlist: new("trip", "Trip")));
        search.RememberFound(new(Song: song));
        search.RememberFound(new(Artist: new("sail", "Sail", "newer cover")));
        check(
            search.RecentSearches.Count == 3
                && search.RecentSearches[0].Artist.Cover == "newer cover"
                && search.RecentSearches[1].Song == song
                && search.RecentSearches[2].Playlist.Name == "Trip",
            "what was opened replaces the text that found it"
        );
        var restored = RecentSearch.ParseList(JsonSerializer.Serialize(search.RecentSearches));
        check(
            restored.SequenceEqual(search.RecentSearches),
            "what was opened comes back after closing Aura"
        );
        check(
            RecentSearch.ParseList("""["mist","rain"]""").Select(known => known.Text).ToArray()
                is ["mist", "rain"]
                && RecentSearch.ParseList("{").Count == 0,
            "the searches of earlier versions are still read"
        );

        search.SubmittedQuery = search.SearchText = "";
        window.Output.PrefersLocalOutput = false;
        search.OpenRecent(search.RecentSearches[1]);
        check(
            window.Page == Page.Search
                && window.Player.CurrentTrack?.Id == song.Id
                && search.RecentSearches[0].Song == song
                && server.Requests[0].Path.StartsWith("/v1/me/player/play"),
            "a recent song plays at once, without searching"
        );
        server.Reply("");
        search.OpenRecent(search.RecentSearches[1]);
        check(
            window.Page == Page.Artist && window.CurrentItem.Name == "Sail",
            "a recent artist opens its page"
        );
        search.ForgetRecent();
        check(search.RecentSearches.Count == 0, "signing out forgets the searches");
        window.DisposeGraphics();
    }

    private static void TestClosingToTray(Action<bool, string> check)
    {
        using var window = new MainWindow(true);
        window.Settings.KeepsPlayingOnClose = true;
        window.Player.IsPlaying = false;
        check(
            !window.StaysOpenOnClose(CloseReason.UserClosing),
            "closing without music closes Aura"
        );
        window.Player.IsPlaying = true;
        check(
            !window.StaysOpenOnClose(CloseReason.WindowsShutDown),
            "Aura never delays turning off the PC"
        );
        window.DisposeGraphics();
    }

    private static void TestPlaylistEditing(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var mine = new MediaItem("mine", "Mia", Count: 2, OwnerId: "me");
        var other = new MediaItem("other", "Foreign", OwnerId: "someone");
        window.PlaylistEditor.OwnUserId = "me";
        window.Library.Playlists.Items.AddRange([mine, other]);
        check(
            window.PlaylistEditor.CanEdit(mine)
                && !window.PlaylistEditor.CanEdit(other)
                && window.PlaylistEditor.CanEdit(other with { IsCollaborative = true }),
            "only own and shared playlists can change"
        );
        Song first = CreateListSong("a", "One");
        Song second = CreateListSong("b", "Two");
        window.RunAndReport(() => window.PlaylistEditor.AddToPlaylistAsync(mine, [first]));
        // It looks first at what a short playlist has.
        server.Reply("""{"items":[]}""");
        Eventually(() => server.Requests.Count == 2);
        server.Reply("""{"snapshot_id":"x"}""", HttpStatusCode.Created);
        check(
            Eventually(() => window.Library.Playlists.Items[0].Count == 3)
                && server.Requests[^1].Path == "/v1/playlists/mine/items"
                && server.Requests[^1].Body == """{"uris":["spotify:track:a"]}""",
            "add a song to a playlist"
        );
        window.Page = Page.Playlist;
        window.CurrentItem = mine;
        window.Tracks.AddRange([first, second]);
        window.TrackOffset = window.TrackListScreen.TrackTotal = 2;
        window.RunAndReport(() => window.PlaylistEditor.RemoveFromPlaylistAsync(mine, [first]));
        check(window.Tracks.Count == 2, "a song stays until Spotify confirms");
        server.Reply("""{"snapshot_id":"y"}""");
        check(
            Eventually(() => window.Tracks.Count == 1)
                && window.TrackListScreen.TrackTotal == 1
                && server.Requests[^1].Body == """{"items":[{"uri":"spotify:track:a"}]}""",
            "remove a song from a playlist"
        );
        window.Notices.Current.Action();
        server.Reply("""{"snapshot_id":"z"}""", HttpStatusCode.Created);
        check(
            Eventually(() => window.Tracks.Count == 2)
                && window.Tracks[0] == first
                && server.Requests[^1].Body == """{"uris":["spotify:track:a"],"position":0}""",
            "undo returns the song to its place"
        );
        window.TrackListScreen.ListView = window.TrackListScreen.ListView with { Text = "one" };
        window.PlaylistEditor.OpenNewPlaylist([first]);
        window.InputBox.Text = "Journey";
        window.RunAndReport(window.PlaylistEditor.CreatePlaylistAsync);
        check(
            window.OpenOverlay == Overlay.None
                && window.InputBox.Text == "one"
                && window.TrackListScreen.ListView.Text == "one",
            "naming a playlist does not touch the text of the page"
        );
        server.Reply(
            """{"id":"new1","name":"Journey","owner":{"id":"me","display_name":"Yo"}}""",
            HttpStatusCode.Created
        );
        Eventually(() => server.Requests.Count == 6);
        server.Reply("""{"snapshot_id":"w"}""", HttpStatusCode.Created);
        check(
            Eventually(() => window.Library.Playlists.Items[0].Count == 1)
                && window.Library.Playlists.Items[0].Name == "Journey"
                && server.Requests[4].Path == "/v1/me/playlists"
                && server.Requests[4].Body.Contains("\"public\":false")
                && server.Requests[5].Path == "/v1/playlists/new1/items",
            "create a private playlist with the song"
        );
        var limited = new SpotifyClient(new SlowServer(), "user-library-read");
        using var noPermission = new MainWindow(true, testApi: limited);
        check(
            !noPermission.PlaylistEditor.HasPlaylistPermission()
                && noPermission.OpenOverlay == Overlay.Welcome,
            "without the permission, Aura asks for it"
        );
        noPermission.DisposeGraphics();
        window.DisposeGraphics();
    }

    private static void TestSavedItems(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Page = Page.Artist;
        window.CurrentItem = new("artist1", "Sail");
        window.Library.Artists.Items.Add(new("artist2", "Mist"));
        window.RunAndReport(window.TogglePageItemAsync);
        check(!window.IsPageItemSaved, "following shows once Spotify confirms");
        server.Reply("");
        check(
            Eventually(() => window.IsPageItemSaved)
                && window.Library.Artists.Items[0].Name == "Sail"
                && server.Requests[0].Path == "/v1/me/library?uris=spotify%3Aartist%3Aartist1",
            "follow an artist from their page"
        );
        Eventually(() => !window.Library.IsSaving);
        window.RunAndReport(window.TogglePageItemAsync);
        server.Reply("");
        check(
            Eventually(() => !window.IsPageItemSaved) && window.Library.Artists.Items.Count == 1,
            "stop following an artist"
        );
        Eventually(() => !window.Library.IsSaving);

        window.PlaylistEditor.OwnUserId = "me";
        MediaItem theirs = new("theirs", "Trip", OwnerId: "other");
        MediaItem mine = new("mine", "Mornings", OwnerId: "me");
        window.Library.Playlists.Items.Add(mine);
        check(
            window.CanSaveItem(theirs, Page.Playlist)
                && window.CanSaveItem(SpotifyLists.Featured[0], Page.Playlist)
                && !window.CanSaveItem(mine, Page.Playlist)
                && !window.CanSaveItem(new("mine", "Mornings"), Page.Playlist)
                && !window.CanSaveItem(new("unknown", "Who"), Page.Playlist),
            "a playlist of the user, or without a known owner, never offers to stop following it"
        );
        int before = server.Requests.Count;
        window.RunAndReport(() => window.ToggleItemAsync(mine, Page.Playlist));
        check(server.Requests.Count == before, "a playlist of the user is never removed");
        window.Page = Page.Playlist;
        window.CurrentItem = theirs;
        window.RunAndReport(window.TogglePageItemAsync);
        server.Reply("");
        check(
            Eventually(() => window.IsPageItemSaved)
                && server.Requests[^1].Path == "/v1/me/library?uris=spotify%3Aplaylist%3Atheirs"
                && window.Library.Playlists.Items[0] == theirs,
            "save a playlist of somebody else"
        );
        Eventually(() => !window.Library.IsSaving);
        window.Library.Saved.Clear();
        check(window.IsPageItemSaved, "a playlist in the library shows as saved without asking");
        window.RunAndReport(window.TogglePageItemAsync);
        server.Reply("");
        check(
            Eventually(() => window.Notices.Current?.Action != null)
                && !window.IsPageItemSaved
                && window.Library.Playlists.Items.Count == 1,
            "remove the playlist of somebody else"
        );
        window.Notices.Current.Action();
        server.Reply("");
        check(
            Eventually(() => window.IsPageItemSaved) && window.Library.Playlists.Items.Count == 2,
            "undo saves the playlist again"
        );
        window.DisposeGraphics();
    }

    private static void TestQueueEditing(Action<bool, string> check)
    {
        SlowServer server = new SlowServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var tracks = "abcdefg".Select(id => CreateListSong(id.ToString(), "T" + id)).ToList();
        window.Player.CurrentTrack = tracks[0];
        window.Player.Source = new("List", "spotify:playlist:x", tracks);
        // Spotify only shows a part of what follows.
        window.Player.Upcoming.AddRange(tracks.Skip(1).Take(3));
        window.Player.IsPlaying = true;
        window.QueuePanel.Remove(1);
        check(
            JoinIds(window.Player.Upcoming) == "bdefg" && !window.Player.IsQueueShuffled,
            "removing a song keeps the rest of the playlist and is not a shuffle"
        );
        check(
            window.Player.PendingShuffle.Count == 5 && server.Requests.Count == 0,
            "the new queue does not interrupt the song that plays"
        );
        var message = new Message();
        void PressUndo() => window.ProcessCmdKey(ref message, Keys.Control | Keys.Z);
        PressUndo();
        check(
            JoinIds(window.Player.Upcoming) == "bcd"
                && window.Player.PendingShuffle == null
                && window.Player.Source.ContextUri == "spotify:playlist:x"
                && !window.Player.IsQueueEdited
                && server.Requests.Count == 0,
            "Ctrl Z brings back the removed song and the playlist that Spotify already follows"
        );
        window.QueuePanel.Remove(1);
        window.Player.IsPlaying = false;
        window.Player.PlayNext(2);
        check(
            JoinIds(window.Player.Upcoming) == "ebdfg"
                && window.Player.PendingShuffle.Count == 5
                && server.Requests.Count == 0,
            "in pause, the change waits until the music returns"
        );
        window.QueuePanel.RowsTop = 0;
        window.QueuePanel.Scroll = 0;
        window.QueuePanel.StartDrag(0);
        window.QueuePanel.DragRow(ScrollStep * 2.5f);
        window.QueuePanel.FinishDrag();
        check(JoinIds(window.Player.Upcoming) == "bdefg", "drag a song to another place");
        PressUndo();
        string beforeDrag = JoinIds(window.Player.Upcoming);
        PressUndo();
        check(
            beforeDrag == "ebdfg"
                && JoinIds(window.Player.Upcoming) == "bdefg"
                && window.Player.PendingShuffle.Count == 5,
            "Ctrl Z takes back one change at a time, also a drag"
        );
        window.Player.TryAddToPendingQueue([CreateListSong("h", "Th")]);
        PressUndo();
        check(
            JoinIds(window.Player.Upcoming) == "bdefg",
            "Ctrl Z takes back a song added to the changed queue"
        );
        window.ToggleOverlay(Overlay.Queue, false);
        window.ClientSize = new(1170, 758);
        using var image = new Bitmap(1170, 758);
        using var graphics = Graphics.FromImage(image);
        window.DrawWindow(graphics);
        window.Widgets.Pointer = new(900, window.QueuePanel.RowsTop + 20);
        window.DrawWindow(graphics);
        var grip = window
            .Widgets.HitAreas.Where(area =>
                area.Bounds.Y >= window.QueuePanel.RowsTop && area.Bounds.Width == 30
            )
            .MinBy(area => area.Bounds.X)
            .Bounds;
        MouseEventArgs At(float y) => new(MouseButtons.Left, 1, (int)grip.X + 15, (int)y, 0);
        window.OnMouseDown(At(grip.Y + 15));
        window.OnMouseMove(At(grip.Y + 15 + ScrollStep));
        window.OnMouseUp(At(grip.Y + 15 + ScrollStep));
        check(JoinIds(window.Player.Upcoming) == "dbefg", "the handle of a row follows the mouse");
        window.QueuePanel.StartDrag(0);
        window.Player.Upcoming.Clear();
        window.QueuePanel.DragRow(100);
        window.QueuePanel.FinishDrag();
        check(
            window.QueuePanel.DraggedRow == -1,
            "a queue that empties while dragging is harmless"
        );
        window.DisposeGraphics();
    }
}
