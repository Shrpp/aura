using System.Net;

namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>A small library behind a connection that the test can cut.</summary>
    private sealed class CutServer : HttpMessageHandler
    {
        internal bool IsReachable = true;
        internal readonly List<string> Paths = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri.AbsolutePath.Replace("/v1/", "");
            Paths.Add(path);
            if (!IsReachable)
                return Task.FromException<HttpResponseMessage>(new HttpRequestException());
            string text = path switch
            {
                "me" => """{"id":"me"}""",
                "me/playlists" => """
                    {"total":2,"items":[
                    {"id":"1111111111111111111111","name":"Night ideas","owner":{"id":"me","display_name":"Me"},"items":{"total":12}},
                    {"id":"2222222222222222222222","name":"Quiet mornings","owner":{"id":"other","display_name":"Sail"},"items":{"total":30}}]}
                    """,
                _ => "{}",
            };
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) }
            );
        }
    }

    private static void TestOffline(Action<bool, string> check)
    {
        var server = new CutServer();
        using (var online = new MainWindow(true, testApi: new SpotifyClient(server)))
        {
            online.Library.Playlists.ReloadAsync().GetAwaiter().GetResult();
            online.PlaylistEditor.ReadOwnUserAsync().GetAwaiter().GetResult();
        }

        server.IsReachable = false;
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Library.ReadSaved();
        window.PlaylistEditor.IsUserFromDisk = true;
        window.CollectionScreen.Group = CollectionScreen.PlaylistGroup.Own;
        check(
            window.Library.Playlists is { Items.Count: 2, Total: 2, IsFresh: false }
                && window
                    .CollectionScreen.GetShownPlaylists()
                    .Exists(item => item.Name == "Night ideas")
                && !window
                    .CollectionScreen.GetShownPlaylists()
                    .Exists(item => item.Name == "Quiet mornings"),
            "without a connection the collection is the saved one, with its groups"
        );

        window.ConnectionPill.Show(Connection.Offline);
        window._pageShownAt = NowMs - 20000;
        window._userActedAt = NowMs - 10000;
        window.RunAndReport(window.Library.Playlists.ReloadAsync);
        check(
            window.Notices.Text == "" && window.Library.Playlists.Items.Count == 2,
            "a failure in the background keeps the list and repeats no notice"
        );
        window.NoteUserAction();
        window.RunAndReport(window.Library.Playlists.ReloadAsync);
        check(window.Notices.Text != "", "what the user just pressed does say that it failed");
        window.Notices.Current = null;
        window.Navigate(Page.Playlist, window.Library.Playlists.Items[0]);
        check(
            window.Notices.Text == "" && !window.IsLoadingTracks && window.Tracks.Count == 0,
            "opening a page without a connection leaves the notice to the page"
        );
        window.HomeScreen.RecentItems.Add(window.Library.Playlists.Items[0]);
        window.HomeScreen.LoadRecentAsync(() => true).GetAwaiter().GetResult();
        check(
            window.HomeScreen.RecentItems.Count == 1,
            "without an answer, Home keeps what was played lately"
        );

        server.IsReachable = true;
        server.Paths.Clear();
        window.ConnectionPill.Show(Connection.Fine);
        check(
            Eventually(() =>
                window.Library.Playlists.IsFresh
                && server.Paths.Contains("playlists/1111111111111111111111/items")
            ),
            "when the connection returns, the library and the page load by themselves"
        );
        int asked = server.Paths.Count(path => path == "me/playlists");
        window.ConnectionPill.Show(Connection.Offline);
        window.ConnectionPill.Show(Connection.Fine);
        check(
            server.Paths.Count(path => path == "me/playlists") == asked,
            "a short cut that broke nothing asks for nothing more"
        );
        window.Library.Reset();
        window.Library.ReadSaved();
        check(
            window.Library.Playlists.Items.Count == 0,
            "signing out forgets the saved collection"
        );

        var list = new ItemList(_ =>
            Task.FromResult(new ItemPage([new("a", "A"), new("b", "B")], "2", 3))
        );
        var earlier = new Library.SavedItems(3, [new("b", "B"), new("c", "C"), new("d", "D")]);
        check(Library.Join(list, earlier) == earlier, "a list that was not read stays as it was");
        list.ReloadAsync().GetAwaiter().GetResult();
        check(
            string.Concat(Library.Join(list, earlier).Items.Select(item => item.Id)) == "abc",
            "the first page does not erase the rest of the saved list"
        );
    }
}
