using System.Net;

namespace Aura;

/// <summary>The mark on the playlists that changed since the user opened them.</summary>
internal sealed partial class MainWindow
{
    private sealed class VersionServer : HttpMessageHandler
    {
        internal readonly Dictionary<string, string> Versions = new()
        {
            ["run"] = "1",
            ["rain"] = "1",
            ["drive"] = "1",
        };
        internal readonly List<string> Paths = [];
        internal bool RefusesSongs;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = request.RequestUri.AbsolutePath;
            Paths.Add(path);
            if (path.EndsWith("/items") && RefusesSongs)
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent("{}"),
                    }
                );
            object answer = path.EndsWith("/me/playlists")
                ? new
                {
                    total = Versions.Count,
                    items = Versions.Select(entry => new
                    {
                        id = entry.Key,
                        name = "Songs to " + entry.Key,
                        snapshot_id = entry.Value,
                        owner = new { id = "me", display_name = "Me" },
                        items = new { total = 24 },
                    }),
                }
                : new
                {
                    total = 1,
                    snapshot_id = "x",
                    items = new[] { new { item = new { uri = "spotify:track:a", name = "Tide" } } },
                };
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(answer)),
                }
            );
        }
    }

    private static void TestChangedPlaylists(Action<bool, string> check, string dir)
    {
        ServiceSecret.Delete(PlaylistVersions.SavedFile);
        var server = new VersionServer();
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Motion.IsEnabled = false;
        window.PlaylistEditor.OwnUserId = "me";
        var library = window.Library;
        MediaItem Find(string id) => library.Playlists.Items.Find(item => item.Id == id);
        string GetMarked() =>
            string.Join(
                " ",
                library.Playlists.Items.Where(library.Versions.IsChanged).Select(item => item.Id)
            );

        Pump(library.Playlists.ReloadAsync());
        check(
            library.Playlists.Items.Count == 3 && GetMarked() == "",
            "the first time no playlist has a mark"
        );
        server.Versions["rain"] = server.Versions["drive"] = "2";
        server.Versions["new"] = "1";
        Pump(library.Playlists.ReloadAsync());
        check(
            GetMarked() == "rain drive",
            "a new version marks the playlist, and a new one starts clean"
        );
        var reopened = new PlaylistVersions();
        check(
            reopened.IsChanged(Find("rain")) && !reopened.IsChanged(Find("run")),
            "the marks are still there after closing Aura"
        );
        window.Navigate(Page.Playlists);
        Eventually(() => !library.Playlists.IsLoading);
        foreach (bool isGrid in new[] { true, false })
        {
            window.Settings.UsesCollectionGrid = isGrid;
            string name = "changed-playlists-" + (isGrid ? "grid" : "list");
            SaveReportSnapshot(window, dir, name, new(1170, 758));
        }
        window.Settings.UsesCollectionGrid = true;

        server.RefusesSongs = true;
        window.OpenItem(Find("rain"));
        Eventually(() => !window.IsLoadingTracks);
        check(GetMarked() == "rain drive", "the mark stays if Spotify did not give the songs");
        server.RefusesSongs = false;
        window.TrackListScreen.TrackLists[TrackListScreen.GetListKey(Page.Playlist, Find("rain"))] =
            new([CreateListSong("old", "Old")], 1, 1, false, NowMs);
        window.OpenItem(Find("rain"));
        check(
            Eventually(() => GetMarked() == "drive") && window.Tracks.Single().Title == "Tide",
            "opening it reads the songs again and takes the mark away"
        );

        window.PlaylistEditor.ForgetPlaylistTracks(Find("run"), 1);
        window.PlaylistEditor.ForgetPlaylistTracks(Find("drive"), 1);
        server.Versions["run"] = "2";
        Pump(library.Playlists.ReloadAsync());
        check(
            GetMarked() == "drive",
            "a change made in Aura is not news, and does not hide an earlier one"
        );
        server.Versions["run"] = "3";
        server.Versions.Remove("drive");
        Pump(library.Playlists.ReloadAsync());
        check(GetMarked() == "run", "the next change from outside is news again");
        check(
            !File.ReadAllText(PlaylistVersions.SavedFile).Contains("run")
                && !ServiceSecret.Read(PlaylistVersions.SavedFile).Contains("drive"),
            "the versions are encrypted, and a playlist that left is forgotten"
        );
        library.Reset();
        check(!File.Exists(PlaylistVersions.SavedFile), "signing out deletes the versions");
    }
}
