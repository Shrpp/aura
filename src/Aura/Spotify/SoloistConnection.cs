using System.Net.WebSockets;

namespace Aura;

/// <summary>
/// One request over Soloist's local WebSocket. Unlike the Web API, Soloist treats a single track
/// as its own context, which lets Spotify continue with personal recommendations.
/// Reference: https://developer.spotify.com/documentation/soloist/reference/websocket-api
/// </summary>
internal sealed class SoloistConnection : IDisposable
{
    private const int MaxMessageBytes = 4_000_000;

    private readonly ClientWebSocket _socket = new();
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(6));

    private SoloistConnection() => _socket.Options.Proxy = null;

    /// <summary>Returns null when Soloist is not listening, so callers can use the Web API instead.</summary>
    internal static async Task<SoloistConnection> TryOpenAsync(string portFile)
    {
        var connection = new SoloistConnection();
        try
        {
            // Soloist can replace or delete this file while Aura reads it.
            using var file = new FileStream(
                portFile,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var reader = new StreamReader(file);
            var text = await reader.ReadToEndAsync().ConfigureAwait(false);
            int port = ushort.Parse(text.Trim(), CultureInfo.InvariantCulture);
            await connection
                ._socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), connection._timeout.Token)
                .ConfigureAwait(false);
            return connection;
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or FormatException
                        or OverflowException
                        or WebSocketException
                        or OperationCanceledException
            )
        {
            connection.Dispose();
            return null;
        }
    }

    /// <summary>Sends a command and waits for its reply, skipping unrelated status events.</summary>
    internal async Task<JsonNode> RequestAsync(object command, Func<JsonNode, bool> isReply)
    {
        try
        {
            await _socket
                .SendAsync(
                    JsonSerializer.SerializeToUtf8Bytes(command),
                    WebSocketMessageType.Text,
                    true,
                    _timeout.Token
                )
                .ConfigureAwait(false);
            while (true)
            {
                var message = JsonNode.Parse(await ReceiveAsync().ConfigureAwait(false));
                if (GetText(message, "type") == "error")
                    throw new InvalidOperationException(
                        Translate(
                            "Soloist couldn't complete the command. Check Aura PC and try again."
                        )
                    );
                if (isReply(message))
                    return message;
            }
        }
        catch (WebSocketException)
        {
            throw new InvalidOperationException(Translate("The connection to Soloist was lost."));
        }
    }

    private async Task<byte[]> ReceiveAsync()
    {
        using var message = new MemoryStream();
        var buffer = new byte[16384];
        while (true)
        {
            var part = await _socket.ReceiveAsync(buffer, _timeout.Token).ConfigureAwait(false);
            if (
                part.MessageType == WebSocketMessageType.Close
                || message.Length + part.Count > MaxMessageBytes
            )
                throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely);
            message.Write(buffer, 0, part.Count);
            if (part.EndOfMessage)
                return message.ToArray();
        }
    }

    public void Dispose()
    {
        _socket.Dispose();
        _timeout.Dispose();
    }
}
