namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeSearchServer : HttpMessageHandler
    {
        public int Multi;
        public int Artists;
        public int Playlists;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string path = Uri.UnescapeDataString(request.RequestUri.PathAndQuery);
            string body = "";
            var code = System.Net.HttpStatusCode.OK;
            if (path == "/v1/search?type=track,artist,playlist&limit=10&q=gta 6&offset=0")
            {
                Multi++;
                body =
                    """{"tracks":{"items":[{"uri":"spotify:track:T","name":"Song"}]},"artists":{"items":[{"id":"A","name":"Artist"}],"next":"page2"},"playlists":{"items":[null,{"id":"P","name":"List","owner":{"display_name":"Author"}}],"next":"page2"}}""";
            }
            else if (path == "/v1/search?type=artist&limit=10&q=gta 6&offset=1")
            {
                Artists++;
                body = """{"artists":{"items":[{"id":"B","name":"Other artist"}]}}""";
            }
            else if (path == "/v1/search?type=playlist&limit=10&q=gta 6&offset=2")
            {
                Playlists++;
                body =
                    """{"playlists":{"items":[{"id":"P","name":"List"},{"id":"Q","name":"Other"}]}}""";
            }
            else if (path.StartsWith("/v1/playlists/P/items?"))
                code = System.Net.HttpStatusCode.Forbidden;
            else if (path.StartsWith("/v1/artists/"))
                body = """{"items":[]}""";
            else if (path.StartsWith("/v1/search?type=track&limit=10&q=artist:"))
                body = """{"tracks":{"items":[]}}""";
            else
                throw new Exception("Unexpected query in the fake search server.");
            return Task.FromResult(
                new HttpResponseMessage(code) { Content = new StringContent(body) }
            );
        }
    }

    private void TestSearch(Action<bool, string> check)
    {
        FakeSearchServer fake = new FakeSearchServer();
        using MainWindow window = new MainWindow(true, false, new SpotifyClient(fake));
        window.Navigate(Page.Search);
        window._inputBox.Text = "gta 6";
        window.SubmitSearchAsync().GetAwaiter().GetResult();
        check(
            fake.Multi == 1
                && window._tracks.Count == 1
                && window._foundArtists.Count == 1
                && window._foundPlaylists.Count == 1,
            "one query for tracks, artists and playlists"
        );
        window.SetSearchFilter(SearchFilter.Playlists);
        window.ScrollRows(1);
        check(
            fake.Playlists == 1
                && window._foundPlaylists.Count == 2
                && window._foundPlaylists[0].Info == "By Author",
            "playlist cursor with nulls and duplicates"
        );
        window._scroll = 1;
        window.Navigate(Page.Playlist, window._foundPlaylists[0]);
        check(window._isPlaylistBlocked, "fallback for playlists Spotify does not share");
        window.NavigateBack();
        check(
            window._page == Page.Search
                && window._scroll == 1
                && window._foundPlaylists.Count == 2
                && window._searchFilter == SearchFilter.Playlists,
            "returning from a playlist keeps search, filter and position"
        );
        window.SetSearchFilter(SearchFilter.Artists);
        window.ScrollRows(1);
        window.OpenArtist(window._foundArtists[0]);
        window.NavigateBack();
        check(
            fake.Artists == 1
                && fake.Multi == 1
                && window._foundArtists.Count == 2
                && window._searchFilter == SearchFilter.Artists
                && window._tracks.Count == 1,
            "artists page independently and return to the results"
        );
        window._inputBox.Text = "diferente";
        check(
            window._foundPlaylists.Count == 0
                && window._foundArtists.Count == 0
                && window._tracks.Count == 0,
            "results from different queries never mix"
        );
        window.DisposeGraphics();
        window._streamTimer.Dispose();
    }
}
