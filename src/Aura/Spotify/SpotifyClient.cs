using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Web;

namespace Aura;

internal sealed class SpotifyClient
{
    public const string RedirectUri = "http://127.0.0.1:43821/callback";
    private const string TokenEndpoint = "https://accounts.spotify.com/api/token";
    private const string Scopes =
        "playlist-read-private playlist-read-collaborative user-library-read user-library-modify user-read-playback-state user-modify-playback-state user-top-read user-read-recently-played user-follow-read user-follow-modify playlist-modify-private playlist-modify-public";

    /// <summary>
    /// It is requested with the others, but a session without it is complete: only changing a cover
    /// needs it.
    /// </summary>
    private const string CoverScope = "ugc-image-upload";
    private static readonly HttpClient SharedHttp = new(
        new HttpClientHandler { AllowAutoRedirect = false }
    )
    {
        Timeout = TimeSpan.FromSeconds(16),
    };
    private readonly HttpClient _http;

    internal SpotifyClient()
    {
        _http = SharedHttp;
    }

    internal SpotifyClient(
        HttpMessageHandler fixture,
        string grantedScopes = Scopes + " " + CoverScope
    )
    {
        _http = new HttpClient(fixture);
        _grantedScopes = grantedScopes;
        _accessToken = _refreshToken = "aura-offline-test";
        _accessTokenExpiresAt = DateTime.UtcNow.AddMinutes(2);
    }

    private static string SessionFile => Path.Combine(DataFolder, "spotify.dat");
    private string _accessToken = "";
    private string _refreshToken = "";
    private string _grantedScopes = "";
    internal bool CanLike => HasPermission("user-library-modify");
    internal bool CanFollow => HasPermission("user-follow-modify");
    internal bool CanEditPlaylists =>
        HasPermission("playlist-modify-private") && HasPermission("playlist-modify-public");
    internal bool CanChangeCovers => HasPermission(CoverScope);
    internal bool CanReadTop => HasPermission("user-top-read");
    internal bool CanReadRecent => HasPermission("user-read-recently-played");
    internal bool CanReadFollowed => HasPermission("user-follow-read");

    /// <summary>Permissions that Aura uses and this session does not have.</summary>
    internal string[] MissingPermissions =>
        Scopes.Split(' ').Except(_grantedScopes.Split(' ')).ToArray();

    private bool HasPermission(string scope) => _grantedScopes.Split(' ').Contains(scope);

    internal async Task<bool[]> AreSavedAsync(string[] ids)
    {
        var result = await SendAsync(
            "me/library/contains?uris=" + string.Join(",", ids.Select(Uri.EscapeDataString))
        );
        if (result is not JsonArray values || values.Count != ids.Length)
            throw new InvalidOperationException(Translate("Couldn't check Liked Songs."));
        return values.Select(v => v.GetValue<bool>()).ToArray();
    }

    internal Task SetSavedAsync(string id, bool save) =>
        SendAsync("me/library?uris=" + Uri.EscapeDataString(id), save ? "PUT" : "DELETE");

    internal string ClientId { get; private set; } = "";
    private DateTime _accessTokenExpiresAt;

    /// <summary>
    /// Spotify can refuse one kind of request for hours and still attend to the others, so each
    /// kind has its own time.
    /// </summary>
    private readonly ConcurrentDictionary<string, DateTime> _limitedUntil = new();
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);
    internal bool IsPlayerLimited => IsLimited("me/player");

    internal bool IsLimited(string path) => GetLimit(path) > DateTime.UtcNow;

    internal DateTime GetLimit(string path) =>
        _limitedUntil.GetValueOrDefault(GetRequestKind(path));

    /// <summary>The path without identifiers, for example "artists/*/albums".</summary>
    internal static string GetRequestKind(string path)
    {
        path = path.Split('?')[0];
        return path.StartsWith("me/player/") && path != "me/player/recently-played"
            ? "me/player"
            : Regex.Replace(path, "(?<=/)[A-Za-z0-9]{22}(?=/|$)", "*");
    }

    private readonly SemaphoreSlim _tokenGate = new(1);
    internal bool Connected => _refreshToken.Length > 0;
    internal int SessionEpoch { get; private set; }

    internal void Load()
    {
        if (!File.Exists(SessionFile))
            return;
        var session = JsonNode.Parse(
            ProtectedData.Unprotect(
                File.ReadAllBytes(SessionFile),
                null,
                DataProtectionScope.CurrentUser
            )
        );
        ClientId = GetText(session, "client");
        _refreshToken = GetText(session, "refresh");
        _grantedScopes = GetText(session, "scope");
        // Remember the limits, because asking again before their time does not help.
        foreach (var (kind, seconds) in session["limits"] as JsonObject ?? [])
            _limitedUntil[kind] = DateTimeOffset
                .FromUnixTimeSeconds(seconds.GetValue<long>())
                .UtcDateTime;
    }

    private void Save()
    {
        Directory.CreateDirectory(DataFolder);
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                client = ClientId,
                refresh = _refreshToken,
                scope = _grantedScopes,
                limits = _limitedUntil
                    .Where(limit => limit.Value > DateTime.UtcNow)
                    .ToDictionary(
                        limit => limit.Key,
                        limit => new DateTimeOffset(limit.Value).ToUnixTimeSeconds()
                    ),
            }
        );
        File.WriteAllBytes(
            SessionFile + ".tmp",
            ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)
        );
        File.Move(SessionFile + ".tmp", SessionFile, true);
    }

    internal void Forget()
    {
        SessionEpoch++;
        _accessToken = _refreshToken = ClientId = _grantedScopes = "";
        _accessTokenExpiresAt = default;
        _limitedUntil.Clear();
        File.Delete(SessionFile);
    }

    private static string ToBase64Url(byte[] b) =>
        Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static string ReadCallback(string line, string state)
    {
        if (
            line == null
            || !line.StartsWith("GET /callback?")
            || !Uri.TryCreate(
                "http://127.0.0.1:43821" + line.Split(' ')[1],
                UriKind.Absolute,
                out var uri
            )
            || uri.AbsolutePath != "/callback"
        )
            return null;
        var args = HttpUtility.ParseQueryString(uri.Query);
        if (args["state"] != state)
            return null;
        return args["code"] ?? "";
    }

    internal async Task LoginAsync(string client, CancellationToken cancellationToken)
    {
        if (!Regex.IsMatch(client, "^[a-zA-Z0-9]{32}$"))
            throw new InvalidOperationException(Translate("Check the 32-character Client ID."));
        string state = ToBase64Url(RandomNumberGenerator.GetBytes(24));
        string verifier = ToBase64Url(RandomNumberGenerator.GetBytes(64));
        string challenge = ToBase64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var listener = new TcpListener(IPAddress.Loopback, 43821);
        listener.ExclusiveAddressUse = true;
        listener.Start(4);
        OpenUrl(
            "https://accounts.spotify.com/authorize?response_type=code&client_id="
                + client
                + "&redirect_uri="
                + Uri.EscapeDataString(RedirectUri)
                + "&scope="
                + Uri.EscapeDataString(Scopes + " " + CoverScope)
                + "&code_challenge_method=S256&code_challenge="
                + challenge
                + "&state="
                + state
        );
        string code = null;
        while (code == null)
        {
            using var peer = await listener.AcceptTcpClientAsync(cancellationToken);
            using var stream = peer.GetStream();
            using var shortWait = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );
            shortWait.CancelAfter(3000);
            try
            {
                var buffer = new byte[8192];
                int used = 0;
                while (used < buffer.Length)
                {
                    int read = await stream.ReadAsync(buffer.AsMemory(used), shortWait.Token);
                    if (read == 0)
                        break;
                    used += read;
                    if (Encoding.ASCII.GetString(buffer, 0, used).Contains("\r\n\r\n"))
                        break;
                }
                var lines = Encoding.ASCII.GetString(buffer, 0, used).Split("\r\n");
                if (
                    lines.Any(line =>
                        line.Equals("Host: 127.0.0.1:43821", StringComparison.OrdinalIgnoreCase)
                    )
                )
                    code = ReadCallback(lines[0], state);
                string reply =
                    code == null ? Translate("Invalid request.")
                    : code == "" ? Translate("Access cancelled.")
                    : Translate("You can close this tab and go back to Aura to finish.");
                await stream.WriteAsync(
                    Encoding.UTF8.GetBytes(
                        "HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"
                            + reply
                    ),
                    shortWait.Token
                );
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
            catch (IOException) { }
        }
        if (code == "")
            throw new InvalidOperationException(Translate("Access cancelled."));
        await _tokenGate.WaitAsync(cancellationToken);
        try
        {
            await RequestTokenAsync(
                new()
                {
                    ["grant_type"] = "authorization_code",
                    ["code"] = code,
                    ["redirect_uri"] = RedirectUri,
                    ["client_id"] = client,
                    ["code_verifier"] = verifier,
                },
                cancellationToken
            );
        }
        finally
        {
            _tokenGate.Release();
        }
    }

    private async Task RequestTokenAsync(
        Dictionary<string, string> body,
        CancellationToken cancellationToken
    )
    {
        int sessionEpoch = SessionEpoch;
        using var response = await WatchAsync(
            _http.PostAsync(TokenEndpoint, new FormUrlEncodedContent(body), cancellationToken),
            cancellationToken
        );
        if (!response.IsSuccessStatusCode)
        {
            if (
                body.ContainsKey("refresh_token")
                && response.StatusCode == HttpStatusCode.BadRequest
                && sessionEpoch == SessionEpoch
            )
                Forget();
            if ((int)response.StatusCode >= 500)
                throw new SpotifyFaultException((int)response.StatusCode);
            throw new InvalidOperationException(
                Translate(
                    "Spotify didn't authorise the session. Check the Client ID and redirect URI."
                )
            );
        }
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        if (sessionEpoch != SessionEpoch)
            throw new OperationCanceledException();
        bool isNewLogin = body.ContainsKey("code");
        if (
            GetText(json, "access_token") == ""
            || isNewLogin && GetText(json, "refresh_token") == ""
        )
            throw new InvalidOperationException(Translate("Authorisation data is missing."));
        if (isNewLogin)
            SessionEpoch++;
        if (GetText(json, "scope") != "")
            _grantedScopes = GetText(json, "scope");
        else if (isNewLogin)
            _grantedScopes = Scopes;
        _accessToken = GetText(json, "access_token");
        ClientId = body["client_id"];
        var nextRefreshToken = GetText(json, "refresh_token");
        if (nextRefreshToken != "")
            _refreshToken = nextRefreshToken;
        _accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(
            GetNumber(json, "expires_in", 3600) - 90
        );
        if (_accessToken == "" || !Connected)
            throw new InvalidOperationException(Translate("Authorisation data is missing."));
        Save();
    }

    /// <summary>
    /// Waits when Spotify only asks for a short pause. Orders to the player are not held back,
    /// because a late one would surprise, and its state is read again soon anyway.
    /// </summary>
    /// <returns>False when the pause is too long to wait for it.</returns>
    private async Task<bool> WaitForLimitAsync(
        string path,
        string method,
        CancellationToken cancellationToken
    )
    {
        var pause = GetLimit(path) - DateTime.UtcNow;
        if (method != "GET" || GetRequestKind(path) == "me/player" || pause > LongestWait)
            return false;
        // Timers can end a little early.
        if (pause > TimeSpan.Zero)
            await Task.Delay(pause + TimeSpan.FromMilliseconds(100), cancellationToken);
        return true;
    }

    internal async Task<JsonNode> SendAsync(
        string path,
        string method = "GET",
        object body = null,
        bool retry = true,
        CancellationToken cancellationToken = default
    )
    {
        int sessionEpoch = SessionEpoch;
        if (!Connected)
            throw new InvalidOperationException(Translate("Connect Spotify in Settings."));
        if (IsLimited(path) && !await WaitForLimitAsync(path, method, cancellationToken))
            throw new RateLimitedException(path, GetLimit(path));
        await _tokenGate.WaitAsync(cancellationToken);
        try
        {
            if (sessionEpoch != SessionEpoch)
                throw new OperationCanceledException();
            if (DateTime.UtcNow >= _accessTokenExpiresAt)
                await RequestTokenAsync(
                    new()
                    {
                        ["grant_type"] = "refresh_token",
                        ["refresh_token"] = _refreshToken,
                        ["client_id"] = ClientId,
                    },
                    default
                );
        }
        finally
        {
            _tokenGate.Release();
        }
        cancellationToken.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            "https://api.spotify.com/v1/" + path
        );
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        // Spotify takes pictures as Base64 text.
        if (body is byte[] picture)
            request.Content = new StringContent(
                Convert.ToBase64String(picture),
                new MediaTypeHeaderValue("image/jpeg")
            );
        else if (body != null)
            request.Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json"
            );
        using var response = await WatchAsync(
            _http.SendAsync(request, cancellationToken),
            cancellationToken
        );
        cancellationToken.ThrowIfCancellationRequested();
        if (sessionEpoch != SessionEpoch)
            throw new OperationCanceledException();
        int status = (int)response.StatusCode;
        if (status == 401 && retry)
        {
            _accessTokenExpiresAt = default;
            return await SendAsync(path, method, body, false, cancellationToken);
        }
        if (status == 429)
        {
            var until = DateTime.UtcNow.AddSeconds(
                response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 30
            );
            _limitedUntil[GetRequestKind(path)] = until;
            Save();
            if (retry && await WaitForLimitAsync(path, method, cancellationToken))
                return await SendAsync(path, method, body, false, cancellationToken);
            throw new RateLimitedException(path, until);
        }
        if (status is 403 or 404 && path.StartsWith("playlists/") && method == "GET")
            throw new PlaylistAccessException();
        if (status == 403 && path == "me/player/devices")
            throw new InvalidOperationException(
                Translate(
                    "Spotify didn't show the outputs. Choose Aura PC in Spotify and check again."
                )
            );
        if (status == 403 && path.StartsWith("me/player") && method != "GET")
            throw new PlaybackDeniedException(
                path == "me/player"
                    ? Translate(
                        "Spotify couldn't change the output. Choose it in Spotify's Devices."
                    )
                    : Translate("Spotify doesn't allow that control now. Check the audio output.")
            );
        if (status == 404 && path.StartsWith("me/player") && method != "GET")
            throw new NoOutputException();
        if (status >= 500)
            throw new SpotifyFaultException(status);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(
                status switch
                {
                    401 => Translate("Session expired. Connect Spotify again."),
                    403 => Translate(
                        "Spotify denied this action. Check the permissions or the device."
                    ),

                    _ => Translate("Spotify couldn't complete the request (") + status + ").",
                }
            );
        // PUT and POST confirm through the HTTP status. The body can be "OK" or empty. Only a new
        // playlist brings something that Aura needs, which is its identifier.
        if (method != "GET" && path != "me/playlists")
            return null;
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        if (sessionEpoch != SessionEpoch)
            throw new OperationCanceledException();
        return string.IsNullOrWhiteSpace(raw) ? null : JsonNode.Parse(raw);
    }

    private int _failuresInARow;
    private int _failureCount;

    /// <summary>How many requests got no useful answer since Aura opened.</summary>
    internal int FailureCount => _failureCount;

    /// <summary>One failure alone is usual. Any answer that is not a fault of Spotify ends it.</summary>
    internal bool SeemsDown => Connected && _failuresInARow >= 2;

    /// <summary>Notes whether Spotify answers, and gives the answer as it came.</summary>
    private async Task<HttpResponseMessage> WatchAsync(
        Task<HttpResponseMessage> sending,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var response = await sending;
            if ((int)response.StatusCode >= 500)
                NoteFailure();
            else
                _failuresInARow = 0;
            return response;
        }
        catch (Exception ex)
            when (ex is HttpRequestException or OperationCanceledException
                && !cancellationToken.IsCancellationRequested
            )
        {
            NoteFailure();
            throw;
        }
    }

    private void NoteFailure()
    {
        Interlocked.Increment(ref _failuresInARow);
        Interlocked.Increment(ref _failureCount);
    }

    /// <summary>A small real request, because the servers can answer while the service fails.</summary>
    internal async Task<bool> IsStillDownAsync()
    {
        try
        {
            await TrySendAsync("me");
        }
        catch (OperationCanceledException)
        {
            // It took too long, which is also a failure.
        }
        return SeemsDown;
    }

    /// <summary>Returns null instead of failing, for what is only a complement.</summary>
    internal async Task<JsonNode> TrySendAsync(string path)
    {
        try
        {
            return await SendAsync(path);
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
        {
            return null;
        }
    }

    internal static IEnumerable<Song> ParseTracks(JsonNode page)
    {
        foreach (var node in page?["items"] as JsonArray ?? new())
        {
            if (node == null)
                continue;
            var song = Song.Parse(node["track"] ?? node["item"] ?? node);
            if (song != null)
                yield return song with
                {
                    Added = GetText(node, "added_at"),
                };
        }
    }

    /// <summary>
    /// Spotify sends it as it would go in a web page, and writes the word "null" in playlists that
    /// never had one.
    /// </summary>
    private static string ReadDescription(JsonNode playlist)
    {
        string text = WebUtility.HtmlDecode(GetText(playlist, "description")).Trim();
        return text == "null" ? "" : text;
    }

    internal async Task<(
        List<MediaItem> Items,
        int Count,
        int Total,
        bool More
    )> GetPlaylistPageAsync(int offset)
    {
        var result = await SendAsync("me/playlists?limit=50&offset=" + offset);
        var rows = result?["items"] as JsonArray ?? new();
        var all = new List<MediaItem>();
        foreach (var row in rows)
        {
            if (row == null || !Regex.IsMatch(GetText(row, "id"), "^[A-Za-z0-9]+$"))
                continue;
            all.Add(
                new(
                    GetText(row, "id"),
                    GetText(row, "name"),
                    GetImageUrl(row),
                    GetText(row["owner"], "display_name"),
                    GetNumber(row["items"] ?? row["tracks"], "total"),
                    GetText(row["owner"], "id"),
                    row["collaborative"]?.GetValue<bool>() == true,
                    ReadDescription(row),
                    row["public"]?.GetValue<bool>(),
                    GetText(row, "snapshot_id")
                )
            );
        }
        return (
            all,
            rows.Count,
            GetNumber(result, "total"),
            rows.Count > 0 && result["next"] != null
        );
    }

    /// <summary>
    /// Cover of a public playlist, through the oEmbed service that Spotify offers for this. It
    /// needs no account and sends none.
    /// </summary>
    internal static async Task<string> GetPlaylistCoverAsync(string id)
    {
        string json = await SharedHttp.GetStringAsync(
            "https://open.spotify.com/oembed?url=https://open.spotify.com/playlist/" + id
        );
        return GetText(JsonNode.Parse(json), "thumbnail_url");
    }

    internal static async Task<Bitmap> GetCoverAsync(string address)
    {
        if (
            !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.Scheme != "https"
            || !(
                uri.Host == "i.scdn.co"
                || uri.Host.EndsWith(".scdn.co")
                || uri.Host.EndsWith(".spotifycdn.com")
            )
        )
            return null;
        var cached = CoverCache.Read(CoverCache.Folder, address);
        if (cached != null)
            return cached;
        using var response = await SharedHttp.GetAsync(
            uri,
            HttpCompletionOption.ResponseHeadersRead
        );
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(3000000);
        var data = await response.Content.ReadAsByteArrayAsync();
        var image = CoverCache.Decode(data, CoverCache.GetMaxSide(address));
        if (response.Headers.CacheControl?.NoStore != true)
            CoverCache.Write(CoverCache.Folder, address, data);
        return image;
    }
}
