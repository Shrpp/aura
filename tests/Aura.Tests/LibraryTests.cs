namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeLibraryServer : HttpMessageHandler
    {
        public TaskCompletionSource<HttpResponseMessage> WaitPage;
        public int MoreRequests;

        public static HttpResponseMessage PageResult(int start)
        {
            var rows = Enumerable
                .Range(start, 50)
                .Select(i => new
                {
                    track = new
                    {
                        uri = "spotify:track:n" + i,
                        name = "Song " + i,
                        artists = new[] { new { id = "a" + i % 16, name = "Band " + i % 16 } },
                        duration_ms = 173000,
                    },
                })
                .ToArray();
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(
                        new
                        {
                            total = 250,
                            items = rows,
                            next = start < 200 ? "next" : null,
                        }
                    )
                ),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var path = Uri.UnescapeDataString(request.RequestUri.PathAndQuery);
            if (path.StartsWith("/v1/me/tracks?"))
            {
                int offset = int.Parse(path.Split("offset=")[1]);
                if (offset > 0)
                {
                    MoreRequests++;
                    if (WaitPage != null)
                        return WaitPage.Task;
                }
                return Task.FromResult(PageResult(offset));
            }
            string body = path switch
            {
                "/v1/me/library/contains?uris=spotify:track:other" => "[false]",
                "/v1/me/library/contains?uris=spotify:track:album" => "[true]",
                "/v1/search?type=track&limit=10&q=isrc:AA1112223333" =>
                    """{"tracks":{"items":[{"uri":"spotify:track:album","name":"Track","external_ids":{"isrc":"AA1112223333"}},{"uri":"spotify:track:unrelated","name":"Track","external_ids":{"isrc":"OTHER"}}]}}""",
                "/v1/artists/a0" => """{"name":"Band"}""",
                "/v1/artists/a0/albums?limit=10&include_groups=album,single&offset=0" =>
                    """{"items":[{"id":"album1","name":"First record","release_date":"2024-03-05","album_type":"album"}]}""",
                "/v1/search?type=track&limit=10&q=artist:\"Band\"&offset=0" =>
                    """{"tracks":{"items":[{"uri":"spotify:track:one","name":"Track","artists":[{"id":"a0","name":"Band"}]},{"uri":"spotify:track:two","name":"Other","artists":[{"id":"x","name":"Band"}]}]}}""",
                "/v1/albums/album1/tracks?limit=50&offset=0" =>
                    """{"items":[{"uri":"spotify:track:one","name":"One"}]}""",
                _ => throw new InvalidOperationException("Unexpected request " + path),
            };
            return Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(body),
                }
            );
        }
    }

    private void TestLibrary(string dir, Action<bool, string> check)
    {
        FakeLibraryServer mock = new FakeLibraryServer();
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(mock));
        var edition = new Song(
            "spotify:track:other",
            "Track",
            "Band",
            190000,
            ArtistId: "a0",
            Isrc: "AA1112223333"
        );
        window.Player.CurrentTrack = edition;
        window.LikedSongs.LoadAsync([edition]).GetAwaiter().GetResult();
        check(
            window.FindSavedEdition(edition) == "spotify:track:album",
            "heart from another edition of the same recording"
        );
        check(
            window.FindSavedEdition(edition with { Isrc = "OTHER" }) == null,
            "equal titles with different ISRCs stay separate"
        );
        window.Navigate(Page.Liked);
        window.ScrollLimit = 43;
        window.ScrollTarget = 30;
        check(
            window.Tracks.Count == 50 && window.HasMoreTracks && window.TrackOffset == 50,
            "first page of Liked"
        );
        mock.WaitPage = new();
        window.ScrollRows(7);
        window.ScrollRows(2);
        window.ScrollRows(1);
        check(
            window.IsLoadingTracks && mock.MoreRequests == 1 && window.ScrollTarget == 40,
            "a single request during continuous scrolling"
        );
        window.ClientSize = new(1170, 758);
        using (var shot = new Bitmap(1170, 758))
        {
            using var surface = Graphics.FromImage(shot);
            window.Motion.IsEnabled = true;
            window._loadingStartedAt = NowMs - 360;
            window.DrawWindow(surface);
            window.Motion.IsEnabled = false;
            shot.Save(Path.Combine(dir, "liked.png"), System.Drawing.Imaging.ImageFormat.Png);
            check(
                window.ScrollTarget == 40 && window.IsLoadingTracks,
                "animated indicator while preloading Liked"
            );
        }
        mock.WaitPage.SetResult(FakeLibraryServer.PageResult(50));
        long deadline = NowMs + 2000;
        while (window.IsLoadingTracks && NowMs < deadline)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
        check(
            window.Tracks.Count == 100 && window.TrackOffset == 100 && window.ScrollTarget == 40,
            "append 50 liked tracks without moving the row"
        );
        mock.WaitPage = new();
        window.ScrollLimit = 93;
        window.ScrollRows(50);
        window.OpenArtist(new("a0", "Band"));
        mock.WaitPage.SetResult(FakeLibraryServer.PageResult(100));
        mock.WaitPage = null;
        Application.DoEvents();
        check(
            window.Tracks.Count == 1
                && window.Tracks[0].ArtistId == "a0"
                && window.ArtistScreen.Releases.Count == 1,
            "filter artists with the same name and ignore a late Liked page"
        );
        window.OpenRelease(window.ArtistScreen.Releases[0]);
        check(window.Tracks[0].Album == "First record", "open an album from the artist");
        window.NavigateBack();
        check(
            window.Page == Page.Artist && window.CurrentItem.Id == "a0",
            "return from the album to the artist"
        );
        var mixer = window.Dj.BuildMixerAsync(true, () => true).GetAwaiter().GetResult();
        var order = mixer.Build(
            DjLevel.Familiar,
            new(),
            DjMixer.SessionLength,
            DateTimeOffset.UtcNow
        );
        check(
            order.Count == 40
                && order.DistinctBy(track => track.Id).Count() == 40
                && mixer.Count == 250,
            "the DJ picks 40 distinct tracks from five pages"
        );
        window.Player.Source = new("Aura DJ", null, order);
        var shortQueue = order.Skip(1).Take(4).ToList();
        window.Player.CompleteQueue(order[0].Id, shortQueue);
        check(shortQueue.Count == 39, "complete Spotify's partial four-track DJ preview");
        var relinked = order.Skip(1).Take(20).ToList();
        relinked[10] = edition;
        window.Player.CompleteQueue(order[0].Id, relinked);
        check(relinked.Count == 39, "another edition in the reply does not shorten the queue");
        var external = new List<Song> { edition };
        window.Player.CompleteQueue(order[0].Id, external);
        check(external.Count == 1, "respect a queue changed elsewhere");
        window.DisposeGraphics();
    }
}
