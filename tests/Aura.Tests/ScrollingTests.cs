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
                window._inputBox.Text = "Sail";
                window.SubmitSearchAsync().GetAwaiter().GetResult();
            }
            DrawTest();
            int before = server.Calls;
            window.ScrollRows(100);
            int posBefore = window._scroll;
            DrawTest();
            check(
                server.Calls == before + 1
                    && window._scroll == posBefore
                    && !window.HasNextPage
                    && (
                        target == Page.Playlists ? window._library.Playlists.Items.Count
                        : target == Page.Artist ? window._releases.Count
                        : window._tracks.Count
                    ) == 20,
                "continuous preload of " + target
            );
            window.ScrollRows(100);
            check(server.Calls == before + 1, "no extra requests at the end of " + target);
        }
        check(window._tracks.Count == 10, "ten featured songs above the discography");
        int discPos = window._scroll;
        window.OpenRelease(window._releases[8]);
        window.NavigateBack();
        check(
            window._scroll == discPos && window._releases.Count == 20 && window._tracks.Count == 10,
            "restore the discography when returning from an album"
        );
        window.Navigate(Page.Search);
        window._inputBox.Text = "Search one";
        window.SubmitSearchAsync().GetAwaiter().GetResult();
        DrawTest();
        server.Held = new();
        int n = server.Calls;
        window.ScrollRows(2);
        window.ScrollRows(2);
        window.ScrollRows(1);
        check(
            window._isLoadingTracks && server.Calls == n + 1,
            "scrolling a search sends no duplicate requests"
        );
        window._inputBox.Text = "Search two";
        server.Held.SetResult(FakeScrollServer.Rows(true, false, 10, false));
        server.Held = null;
        Application.DoEvents();
        check(
            window._tracks.Count == 0 && !window._isLoadingTracks && !window._hasMoreTracks,
            "ignore the reply to an earlier search"
        );
        window.Navigate(Page.StreamCounts);
        DrawTest("stream-counts");
        window._streamKeyBox.Text = "valor-ficticio";
        window.Navigate(Page.Home);
        check(
            !window.StreamCountsEnabled && window._streamKeyBox.Text == "",
            "discard the key when leaving the page"
        );
        check(
            ParseLatestTotal(
                JsonNode.Parse(
                    """[{"date":"2026-12-29","total":8700000000,"daily":41},{"date":"2026-12-27","total":5}]"""
                )
            ) == 8700000000,
            "latest cumulative total in 64 bits"
        );
        check(
            ParseLatestTotal(JsonNode.Parse("""[{"daily":321,"date":"2026-12-28"}]""")) == null
                && ParseLatestTotal(new JsonArray()) == null,
            "never turn a daily or missing figure into a total"
        );
        check(IsValidIsrc("AB1231234567") && !IsValidIsrc("AA/../bad"), "only valid ISRC codes");
        using var photo = new Bitmap(64, 64);
        using (var canvas = Graphics.FromImage(photo))
            canvas.Clear(Color.FromArgb(21, 100, 207));
        var blue = ExtractPalette(photo);
        using (var canvas = Graphics.FromImage(photo))
            canvas.Clear(Color.FromArgb(197, 62, 47));
        var red = ExtractPalette(photo);
        check(
            (blue.main & 255) > (blue.main >> 16) && (red.main & 255) < (red.main >> 16),
            "the dominant colour follows the artist photo"
        );
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }
}
