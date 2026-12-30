namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeScrollServer : HttpMessageHandler
    {
        public int Calls;
        public TaskCompletionSource<HttpResponseMessage> Held;

        public static HttpResponseMessage Rows(bool search, bool albums, int start, bool more)
        {
            var items = Enumerable
                .Range(start, 10)
                .Select(i => new
                {
                    id = "id" + i,
                    uri = "spotify:track:id" + i,
                    name = "Fila " + i,
                    artists = new[] { new { id = "art", name = "Sail" } },
                    album_type = albums ? "album" : null,
                    release_date = "2026",
                })
                .ToArray();
            var data = new
            {
                items = items,
                total = 20,
                next = more ? "siguiente" : null,
            };
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    search
                        ? JsonSerializer.Serialize(new { tracks = data })
                        : JsonSerializer.Serialize(data)
                ),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = request.RequestUri.AbsolutePath;
            int start = int.Parse(
                System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["offset"]
            );
            Calls++;
            if (Held != null)
                return Held.Task;
            return Task.FromResult(
                Rows(path == "/v1/search", path.EndsWith("/albums"), start, start < 10)
            );
        }
    }

    private void TestScrolling(Action<bool, string> check, string dir)
    {
        FakeScrollServer server = new FakeScrollServer();
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(server));
        window.ClientSize = new Size(1170, 758);
        void DrawTest(string name = "")
        {
            using var bitmap = new Bitmap(1170, 758);
            using (var graphics = Graphics.FromImage(bitmap))
                window.DrawWindow(graphics);
            if (name != "")
                bitmap.Save(
                    Path.Combine(dir, name + ".png"),
                    System.Drawing.Imaging.ImageFormat.Png
                );
        }
        foreach (
            var target in new[]
            {
                Page.Playlists,
                Page.Playlist,
                Page.Album,
                Page.Search,
                Page.Artist,
            }
        )
        {
            window.Navigate(target, new("art", "Sail", "preview"));
            if (target == Page.Search)
            {
                window.InputBox.Text = "Sail";
                window.SearchScreen.SubmitAsync().GetAwaiter().GetResult();
            }
            DrawTest();
            int before = server.Calls;
            window.ScrollRows(100);
            int posBefore = window.ScrollTarget;
            DrawTest();
            check(
                server.Calls == before + 1
                    && window.ScrollTarget == posBefore
                    && !window.HasNextPage
                    && (
                        target == Page.Playlists ? window.Library.Playlists.Items.Count
                        : target == Page.Artist ? window.ArtistScreen.Releases.Count
                        : window.Tracks.Count
                    ) == 20,
                "continuous preload of " + target
            );
            window.ScrollRows(100);
            check(server.Calls == before + 1, "no extra requests at the end of " + target);
        }
        check(window.Tracks.Count == 10, "ten featured songs above the discography");
        int discPos = window.ScrollTarget;
        window.OpenRelease(window.ArtistScreen.Releases[8]);
        window.NavigateBack();
        check(
            window.ScrollTarget == discPos
                && window.ArtistScreen.Releases.Count == 20
                && window.Tracks.Count == 10,
            "restore the discography when returning from an album"
        );
        window.Navigate(Page.Search);
        window.InputBox.Text = "Search one";
        window.SearchScreen.SubmitAsync().GetAwaiter().GetResult();
        DrawTest();
        server.Held = new();
        int n = server.Calls;
        window.ScrollRows(2);
        window.ScrollRows(2);
        window.ScrollRows(1);
        check(
            window.IsLoadingTracks && server.Calls == n + 1,
            "scrolling a search sends no duplicate requests"
        );
        window.InputBox.Text = "Search two";
        server.Held.SetResult(FakeScrollServer.Rows(true, false, 10, false));
        server.Held = null;
        Application.DoEvents();
        check(
            window.Tracks.Count == 0 && !window.IsLoadingTracks && !window.HasMoreTracks,
            "ignore the reply to an earlier search"
        );
        window.Navigate(Page.StreamCounts);
        DrawTest("stream-counts");
        window.StreamCountsScreen.KeyBox.Text = "valor-ficticio";
        window.Navigate(Page.Home);
        check(
            !window.StreamCountsScreen.IsEnabled && window.StreamCountsScreen.KeyBox.Text == "",
            "discard the key when leaving the page"
        );
        check(
            StreamCountsScreen.ParseLatestTotal(
                JsonNode.Parse(
                    """[{"date":"2026-12-29","total":8700000000,"daily":41},{"date":"2026-12-27","total":5}]"""
                )
            ) == 8700000000,
            "latest cumulative total in 64 bits"
        );
        check(
            StreamCountsScreen.ParseLatestTotal(
                JsonNode.Parse("""[{"daily":321,"date":"2026-12-28"}]""")
            ) == null
                && StreamCountsScreen.ParseLatestTotal(new JsonArray()) == null,
            "never turn a daily or missing figure into a total"
        );
        check(
            StreamCountsScreen.IsValidIsrc("AB1231234567")
                && !StreamCountsScreen.IsValidIsrc("AA/../bad"),
            "only valid ISRC codes"
        );
        using var photo = new Bitmap(64, 64);
        using (var canvas = Graphics.FromImage(photo))
            canvas.Clear(Color.FromArgb(21, 100, 207));
        var blue = ArtistScreen.ExtractPalette(photo);
        using (var canvas = Graphics.FromImage(photo))
            canvas.Clear(Color.FromArgb(197, 62, 47));
        var red = ArtistScreen.ExtractPalette(photo);
        check(
            (blue.main & 255) > (blue.main >> 16) && (red.main & 255) < (red.main >> 16),
            "the dominant colour follows the artist photo"
        );
        window.DisposeGraphics();
        window.StreamCountsScreen.Timer.Dispose();
    }
}
