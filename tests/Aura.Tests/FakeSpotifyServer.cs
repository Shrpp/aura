namespace Aura;

internal sealed partial class MainWindow
{
    private sealed class FakeSpotifyServer : HttpMessageHandler
    {
        public bool Played;
        public int RequestCount;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            RequestCount++;
            if (
                request.Headers.Authorization?.Parameter != "aura-offline-test"
                || request.RequestUri.Host != "api.spotify.com"
            )
                throw new Exception("Unexpected server.");
            string raw = request.RequestUri.PathAndQuery switch
            {
                "/v1/me/playlists?limit=50&offset=0" =>
                    """{"items":[{"name":"My favourites","id":"abc"}],"next":"next"}""",
                "/v1/me/playlists?limit=50&offset=1" =>
                    """{"items":[{"name":"Another list","id":"def"}],"next":null}""",
                "/v1/playlists/abc/items?limit=50&offset=0" =>
                    """{"items":[{"item":{"uri":"spotify:track:123","name":"One"}}]}""",
                "/v1/me/player/play" => "",
                "/v1/me/player/play?device_id=testpc" => "",
                "/v1/me/player/devices" =>
                    """{"devices":[{"id":"testpc","name":"Aura PC","type":"Computer"},{"id":"other","name":"Phone"}]}""",
                _ => throw new Exception("Unexpected route."),
            };
            if (request.Method == HttpMethod.Put)
            {
                var json = JsonNode.Parse(
                    request.Content.ReadAsStringAsync(cancellationToken).Result
                );
                Played =
                    GetText(json, "context_uri") == "spotify:playlist:abc"
                    && GetText(json["offset"], "uri") == "spotify:track:123";
            }
            return Task.FromResult(
                new HttpResponseMessage(
                    raw == "" ? System.Net.HttpStatusCode.NoContent : System.Net.HttpStatusCode.OK
                )
                {
                    Content = new StringContent(raw),
                }
            );
        }
    }
}
