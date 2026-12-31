using System.Net;

namespace Aura;

/// <summary>Repeated songs of a playlist, against a server that keeps a list as Spotify does.</summary>
internal sealed partial class MainWindow
{
    /// <summary>Removes every copy of a song, and answers in pages. "-" is a local file.</summary>
    private sealed class PlaylistServer(params string[] ids) : HttpMessageHandler
    {
        internal readonly List<string> Ids = [.. ids];
        internal readonly List<string> Changes = [];
        internal int Reads;
        internal int Version = 1;
        internal bool RefusesToAdd;

        /// <summary>Removing waits for it, to see what the window shows meanwhile.</summary>
        internal Task Gate = Task.CompletedTask;

        /// <summary>Some future version of Spotify could remove only the first copy.</summary>
        internal bool RemovesOneCopy;

        internal string Text => string.Concat(Ids);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
            string body =
                request.Content == null
                    ? ""
                    : await request.Content.ReadAsStringAsync(cancellationToken);
            object answer = new { snapshot_id = "v" + Version };
            if (request.Method == HttpMethod.Delete)
            {
                await Gate;
                Changes.Add("DELETE");
                foreach (var item in JsonNode.Parse(body)["items"].AsArray())
                {
                    string id = GetText(item, "uri").Split(':')[^1];
                    if (RemovesOneCopy)
                        Ids.Remove(id);
                    else
                        Ids.RemoveAll(known => known == id);
                }
                Version++;
            }
            else if (request.Method == HttpMethod.Post)
            {
                if (RefusesToAdd)
                    return new(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent("{}"),
                    };
                var node = JsonNode.Parse(body);
                var added = node["uris"].AsArray().Select(uri => uri.ToString().Split(':')[^1]);
                int position = GetNumber(node, "position", Ids.Count);
                Changes.Add("POST " + string.Concat(added) + " at " + position);
                Ids.InsertRange(position, added);
                Version++;
            }
            else if (request.RequestUri.AbsolutePath.EndsWith("/items"))
            {
                Reads++;
                int offset = int.Parse(query["offset"] ?? "0");
                int limit = int.Parse(query["limit"]);
                answer = new
                {
                    total = Ids.Count,
                    next = offset + limit < Ids.Count ? "more" : null,
                    items = Ids.Skip(offset)
                        .Take(limit)
                        .Select(id =>
                            id == "-"
                                ? new { added_at = "", item = (object)null }
                                : new
                                {
                                    added_at = "2026-0"
                                        + (1 + Ids.IndexOf(id) % 9)
                                        + "-04T10:00:00Z",
                                    item = (object)Describe(id),
                                }
                        ),
                };
            }
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(answer)),
            };
        }

        /// <summary>"a" and "A" are the same recording on two albums. "R" is its remix.</summary>
        private static object Describe(string id) =>
            new
            {
                uri = "spotify:track:" + id,
                name = id == "R" ? "Paper lantern - Night Remix"
                : id.ToLowerInvariant() == "a" ? "Paper lantern"
                : "Song " + id,
                artists = new[] { new { id = "sail", name = "Sail" } },
                album = new
                {
                    id = "album" + id,
                    name = id == "A" ? "The best of Sail" : "First light",
                },
                external_ids = new { isrc = id is "a" or "A" or "R" ? "LANTERN" : "CODE" + id },
            };
    }

    private static void TestDuplicates(Action<bool, string> check, string dir)
    {
        TestDuplicateGroups(check);
        TestRemovingDuplicates(check, dir);
        TestInterruptedRemoval(check, dir);
        TestAddingKnownSongs(check);
    }

    private static void TestDuplicateGroups(Action<bool, string> check)
    {
        static PlaylistRow Row(int position, string id, string title, string isrc) =>
            new(new Song("spotify:track:" + id, title, "Sail", 1000) { Isrc = isrc }, position);
        var groups = DuplicateFinder.Find([
            Row(0, "a", "Tide", "X"),
            Row(1, "b", "Tide - Live", "X"),
            Row(2, "c", "Tide", "X"),
            Row(3, "d", "Tide - Remastered 2011", "X"),
            Row(4, "e", "Tide (Acoustic)", "X"),
            Row(5, "f", "Tide", "Y"),
            Row(6, "g", "Other", ""),
            Row(7, "g", "Other", ""),
            Row(8, "a", "Tide", "X"),
        ]);
        check(
            groups.Count == 2
                && !groups[0].IsExact
                && groups[0].Rows.Select(row => row.Position).SequenceEqual([0, 2, 8])
                && groups[0].ExtraCopies.Single().Position == 8,
            "a live, acoustic or remastered version is not a copy, even with the same code"
        );
        check(
            groups[1].IsExact && groups[1].ExtraCopies.Single().Position == 7,
            "a song without a code is only a copy of itself"
        );
    }

    private static MainWindow CreateDuplicatesWindow(PlaylistServer server)
    {
        var window = new MainWindow(true, testApi: new SpotifyClient(server));
        window.Motion.IsEnabled = false;
        window.PlaylistEditor.OwnUserId = "me";
        var mine = new MediaItem("mine", "Mornings", Count: server.Ids.Count, OwnerId: "me");
        window.Library.Playlists.Items.Add(mine);
        window.DuplicatesScreen.Open(mine);
        Eventually(() => window.DuplicatesScreen.HasRead);
        return window;
    }

    private static void TestRemovingDuplicates(Action<bool, string> check, string dir)
    {
        var server = new PlaylistServer("a", "b", "-", "a", "A", "R", "c", "b", "d", "b");
        using var window = CreateDuplicatesWindow(server);
        var screen = window.DuplicatesScreen;
        check(
            window.Page == Page.Duplicates
                && screen.Groups.Count == 2
                && screen.Marked.Order().SequenceEqual([3, 7, 9])
                && server.Changes.Count == 0,
            "only the later copies of the same song are marked, and nothing is removed"
        );
        SaveReportSnapshot(window, dir, "duplicates", new(1170, 758));
        SaveReportSnapshot(window, dir, "duplicates-compact", new(880, 610));
        var songB = screen.Groups[1];
        screen.Toggle(songB, songB.Rows[0]);
        check(
            !screen.Marked.Contains(1) && window.Notices.Text == "One copy has to stay.",
            "one copy of each song always stays"
        );
        // The second copy stays instead of the first one.
        screen.Toggle(songB, songB.Rows[1]);
        screen.Toggle(songB, songB.Rows[0]);
        screen.PressRemove();
        Application.DoEvents();
        check(
            server.Changes.Count == 0 && screen.Button.Look == StepLook.Asking,
            "the first press only asks"
        );
        SaveReportSnapshot(window, dir, "duplicates-asking", new(1170, 758));
        var gate = new TaskCompletionSource();
        server.Gate = gate.Task;
        screen.PressRemove();
        check(screen.Button.Look == StepLook.Working, "the button waits for Spotify");
        SaveReportSnapshot(window, dir, "duplicates-working", new(1170, 758));
        gate.SetResult();
        check(
            Eventually(() => window.Notices.Current?.Action != null)
                && server.Text == "a-ARcbd"
                && string.Join(", ", server.Changes) == "DELETE, POST a at 0, POST b at 5",
            "the chosen copies stay in their places and the others go"
        );
        check(
            screen.Groups.Count == 1
                && !screen.Groups[0].IsExact
                && screen.Marked.Count == 0
                && window.Library.Playlists.Items[0].Count == 7,
            "two releases of a recording wait for the user"
        );
        check(screen.Button.Look == StepLook.Done, "the button tells that they went");
        SaveReportSnapshot(window, dir, "duplicates-done", new(1170, 758));
        check(
            Eventually(() =>
            {
                screen.Button.OnClockTick();
                return screen.Button.Look == StepLook.Normal;
            }),
            "and it goes back to how it was"
        );
        window.Notices.Current.Action();
        check(
            Eventually(() => server.Text == "ab-aARcbdb")
                && Eventually(() => window.Library.Playlists.Items[0].Count == 10),
            "undo returns each copy to its place"
        );
        Eventually(() => screen.HasRead && !screen.Remover.IsLoading);

        server.Version++;
        server.Changes.Clear();
        screen.PressRemove();
        screen.PressRemove();
        check(
            Eventually(() => window.Notices.Text.StartsWith("The playlist changed"))
                && server.Changes.Count == 0,
            "a playlist that changed on the phone is read again before touching it"
        );
        Eventually(() => screen.HasRead && !screen.Remover.IsLoading);

        string[] many = [.. Enumerable.Range(0, 130).Select(i => "s" + i), "s4"];
        var longServer = new PlaylistServer(many);
        using var longWindow = CreateDuplicatesWindow(longServer);
        check(
            longServer.Reads == 3
                && longWindow.DuplicatesScreen.Groups.Single().Rows[1].Position == 130,
            "a long playlist is read whole, by pages"
        );

        var clean = new PlaylistServer("a", "b");
        using var cleanWindow = CreateDuplicatesWindow(clean);
        SaveReportSnapshot(cleanWindow, dir, "duplicates-none", new(1170, 758));
        check(cleanWindow.DuplicatesScreen.Groups.Count == 0, "a playlist without copies says so");
    }

    private static void TestInterruptedRemoval(Action<bool, string> check, string dir)
    {
        var server = new PlaylistServer("a", "b", "c", "b") { RefusesToAdd = true };
        using var window = CreateDuplicatesWindow(server);
        var screen = window.DuplicatesScreen;
        screen.PressRemove();
        screen.PressRemove();
        check(
            Eventually(() => screen.Remover.Missing.Count == 1 && !screen.Remover.IsRemoving)
                && server.Text == "ac"
                && window.Notices.Current.IsError
                && screen.Button.Look == StepLook.Normal,
            "if Spotify fails halfway, Aura remembers the song that has to return"
        );
        SaveReportSnapshot(window, dir, "duplicates-missing", new(1170, 758));
        window.Navigate(Page.Home);
        window.DuplicatesScreen.Open(new("other", "Other list"));
        check(
            window.CurrentItem.Id == "mine" && screen.Remover.Missing.Count == 1,
            "it does not forget it by going to another page"
        );
        server.RefusesToAdd = false;
        Pump(screen.ReturnMissingAsync());
        check(
            server.Text == "abc"
                && screen.Remover.Missing.Count == 0
                && window.Library.Playlists.Items[0].Count == 3,
            "trying again returns it to its place"
        );

        var odd = new PlaylistServer("a", "b", "c", "b") { RemovesOneCopy = true };
        using var oddWindow = CreateDuplicatesWindow(odd);
        oddWindow.DuplicatesScreen.PressRemove();
        oddWindow.DuplicatesScreen.PressRemove();
        check(
            Eventually(() => oddWindow.Notices.Text.StartsWith("Spotify has not finished"))
                && string.Join(", ", odd.Changes) == "DELETE",
            "if Spotify left a copy, Aura does not add another one"
        );
    }

    private static void TestAddingKnownSongs(Action<bool, string> check)
    {
        var server = new PlaylistServer("a", "b");
        using var window = new MainWindow(true, testApi: new SpotifyClient(server));
        var mine = new MediaItem("mine", "Mornings", Count: 2, OwnerId: "me");
        window.Library.Playlists.Items.Add(mine);
        var release = new Song("spotify:track:A", "Paper lantern", "Sail", 1000)
        {
            Isrc = "LANTERN",
        };
        Pump(window.PlaylistEditor.AddToPlaylistAsync(mine, [release]));
        check(
            server.Text == "ab"
                && window.Notices.Text == "Already in Mornings"
                && server.Reads == 1,
            "another release of a song that is there is told before adding it"
        );
        window.Notices.Current.Action();
        check(Eventually(() => server.Text == "abA"), "and it can be added anyway");
    }
}
