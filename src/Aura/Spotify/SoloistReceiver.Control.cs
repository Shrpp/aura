using System.Web;

namespace Aura;

/// <summary>
/// Orders that Soloist accepts over its local connection. They keep working while Spotify limits
/// the requests of the Web API, and they do not need the phone once the receiver is linked.
/// </summary>
internal sealed partial class SoloistReceiver
{
    /// <summary>Soloist restores by itself the account that was linked once from the phone.</summary>
    internal async Task<bool> IsLoggedInAsync()
    {
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        if (connection == null)
            return false;
        var state = await connection
            .RequestAsync(new { type = "command", command = "get_auth_state" }, reply =>
                GetText(reply, "type") == "auth_state"
            )
            .ConfigureAwait(false);
        return state["logged_in"]?.GetValue<bool>() == true;
    }

    /// <summary>Does what choosing Aura PC on the phone does. It does not start the music.</summary>
    internal Task<bool> TryActivateAsync() =>
        TrySendAsync(new JsonObject { ["command"] = "activate" });

    /// <summary>Carries out an order written for the Web API.</summary>
    /// <returns>False when Soloist has no equivalent or is not listening.</returns>
    internal async Task<bool> TryTransmitAsync(string action, JsonNode data)
    {
        var commands = ToCommands(action, data);
        if (commands.Length == 0)
            return false;
        return await TryActivateAsync().ConfigureAwait(false)
            && await TrySendAsync(commands).ConfigureAwait(false);
    }

    /// <summary>
    /// Pause, skip, volume and the like, without asking Spotify. Only while Aura PC is the device
    /// in use, because Spotify must do the transfer from another one.
    /// </summary>
    /// <returns>False when the order has to go through the Web API.</returns>
    internal async Task<bool> TryControlActiveAsync(string action)
    {
        var commands = ToCommands(action, null);
        if (commands.Length == 0)
            return false;
        var state = await TryGetStateAsync().ConfigureAwait(false);
        return state?["is_active"]?.GetValue<bool>() == true
            && await TrySendAsync(commands).ConfigureAwait(false);
    }

    private static JsonObject[] ToCommands(string action, JsonNode data)
    {
        string[] parts = action.Split('?', 2);
        var values = HttpUtility.ParseQueryString(parts.Length > 1 ? parts[1] : "");
        string state = values["state"];
        return parts[0] switch
        {
            "/play" => ToPlayCommands(data),
            "/pause" => [new JsonObject { ["command"] = "pause" }],
            "/next" => [new JsonObject { ["command"] = "skip_next" }],
            "/previous" => [new JsonObject { ["command"] = "skip_prev" }],
            "/seek" =>
            [
                new JsonObject
                {
                    ["command"] = "seek",
                    ["position_ms"] = int.Parse(values["position_ms"]),
                },
            ],
            "/volume" =>
            [
                new JsonObject
                {
                    ["command"] = "set_volume",
                    ["volume"] = int.Parse(values["volume_percent"]),
                },
            ],
            "/shuffle" =>
            [
                new JsonObject { ["command"] = "set_shuffle", ["enabled"] = state == "true" },
            ],
            "/repeat" =>
            [
                new JsonObject { ["command"] = "set_repeat_track", ["enabled"] = state == "track" },
                new JsonObject
                {
                    ["command"] = "set_repeat_context",
                    ["enabled"] = state == "context",
                },
            ],
            "/queue" => [new JsonObject { ["command"] = "add_to_queue", ["uri"] = values["uri"] }],
            _ => [],
        };
    }

    /// <summary>
    /// Soloist plays one address at a time, so a list of tracks becomes its chosen track. Spotify
    /// adds recommendations after it.
    /// </summary>
    private static JsonObject[] ToPlayCommands(JsonNode data)
    {
        if (data == null)
            return [new JsonObject { ["command"] = "play" }];
        var offset = data["offset"];
        string uri = GetText(offset, "uri");
        if (uri == "")
            uri = GetText(data, "context_uri");
        int index = GetNumber(offset, "position");
        if (uri == "" && data["uris"] is JsonArray uris && index < uris.Count)
            uri = uris[index]?.GetValue<string>() ?? "";
        if (uri == "")
            return [];
        var play = new JsonObject { ["command"] = "play", ["uri"] = uri };
        int positionMs = GetNumber(data, "position_ms");
        return positionMs == 0
            ? [play]
            : [play, new JsonObject { ["command"] = "seek", ["position_ms"] = positionMs }];
    }

    private async Task<bool> TrySendAsync(params JsonObject[] commands)
    {
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        if (connection == null)
            return false;
        foreach (var command in commands)
        {
            command["type"] = "command";
            string name = GetText(command, "command");
            await connection
                .RequestAsync(command, reply => IsResultOf(reply, name))
                .ConfigureAwait(false);
        }
        return true;
    }

    /// <summary>What sounds now, in the same form as the Web API. Null without connection.</summary>
    internal async Task<JsonNode> TryReadPlaybackAsync(string deviceId)
    {
        var state = await TryGetStateAsync().ConfigureAwait(false);
        return state == null ? null : ToWebPlayback(state, deviceId);
    }

    private async Task<JsonNode> TryGetStateAsync()
    {
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        if (connection == null)
            return null;
        return await connection
            .RequestAsync(new { type = "command", command = "get_state" }, reply =>
                GetText(reply, "type") == "playback_state"
            )
            .ConfigureAwait(false);
    }

    internal static JsonNode ToWebPlayback(JsonNode state, string deviceId)
    {
        // When another device takes the music, Soloist still remembers its last track.
        bool isActive = state["is_active"]?.GetValue<bool>() != false;
        var track = isActive ? Song.ParseSoloist(state["item"]) : null;
        // Adds the time since it was measured, but only while the track advances.
        int positionMs = GetPositionMs(state, track?.Id)
            ?? GetNumber(state["position"], "position_ms");
        return JsonSerializer.SerializeToNode(
            new
            {
                device = new
                {
                    id = deviceId,
                    name = DeviceName,
                    volume_percent = GetNumber(state, "volume"),
                },
                is_playing = isActive && GetText(state, "status") is "playing" or "buffering",
                context = new { uri = GetText(state["context"], "uri") },
                progress_ms = positionMs,
                repeat_state = GetText(state["options"], "repeat"),
                shuffle_state = state["options"]?["shuffle"]?.GetValue<bool>() == true,
                // The Web API does not have it. Spotify changes it in the playlists that it mixes.
                speed = state["options"]?["playback_speed"]?.GetValue<double>() ?? 1,
                item = track == null
                    ? null
                    : new
                    {
                        uri = track.Id,
                        name = track.Title,
                        duration_ms = track.Duration,
                        artists = new[] { new { id = track.ArtistId, name = track.Artist } },
                        album = new
                        {
                            id = track.AlbumId,
                            name = track.Album,
                            images = new[] { new { url = track.Cover } },
                        },
                    },
            }
        );
    }
}
