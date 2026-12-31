namespace Aura;

// Spotify's official receiver. This copy of Aura owns its process and data.
internal sealed partial class SoloistReceiver : IDisposable
{
    private static readonly int[] RecommendationDelaysMs = [300, 400, 500, 600, 700, 800];
    internal const string DeviceName = "Aura PC";
    internal const string KeyUrl = "https://developer.spotify.com/dashboard/soloist";
    internal const string DownloadsUrl =
        "https://developer.spotify.com/personal/documentation/soloist/reference/downloads-and-updates";

    /// <summary>
    /// Each build of Soloist expires after 90 days, so Aura trusts whoever signed it and not one
    /// build in particular.
    /// </summary>
    private const string Signer = "Spotify AB";
    private const int ExpiredExitCode = 10;
    internal static string ExpiredText =>
        Translate("This version of Soloist has expired. Download the new one from Spotify's page.");

    private readonly string _executablePath;
    private readonly string _rootFolder;
    private string SessionFolder => Path.Combine(_rootFolder, "data");
    private string PortFile => Path.Combine(SessionFolder, "ws.port");
    private string ConfiguredMarker => Path.Combine(_rootFolder, "configured");
    private string PreferenceMarker => Path.Combine(_rootFolder, "prefer-local");
    private Process _process;
    private bool _disposed;
    internal bool Installed => File.Exists(_executablePath);

    /// <summary>Soloist does not remember its volume, so each start says it.</summary>
    internal int InitialVolume { get; set; } = 40;

    /// <summary>0 while Soloist is stopped.</summary>
    internal int ProcessId => Running ? _process.Id : 0;

    internal bool Running => _process != null && !_process.HasExited;

    /// <summary>The build that was running is too old, and Spotify asks for a new one.</summary>
    internal bool HasExpired =>
        _hasExpiredInSetup
        || !WasReplaced && _process is { HasExited: true } && _process.ExitCode == ExpiredExitCode;

    /// <summary>A newer build waits in its place while the earlier one keeps playing.</summary>
    internal bool WasReplaced { get; private set; }

    internal bool Configured => File.Exists(ConfiguredMarker);
    internal bool Preferred => File.Exists(PreferenceMarker);
    internal event Action Exited;

    /// <summary>Where the music comes out. Null follows the one chosen in Windows.</summary>
    internal string AudioDevice { get; set; }

    internal SoloistReceiver(string testDir = null, string testExe = null)
    {
        _rootFolder = testDir ?? Path.Combine(DataFolder, "Soloist");
        _executablePath = testExe
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "AuraSoloist",
                "soloist.exe"
            );
    }

    internal static bool IsValidKey(string value) =>
        value.Length is >= 1 and <= 4096 && value.All(c => c is >= '!' and <= '~');

    internal static string AppendDeviceId(string action, string deviceId)
    {
        if (string.IsNullOrEmpty(deviceId) || action == "")
            return action;
        return action
            + (action.Contains('?') ? "&" : "?")
            + "device_id="
            + Uri.EscapeDataString(deviceId);
    }

    internal static string FindDeviceId(IEnumerable<MediaItem> devices)
    {
        var ids = devices
            .Where(device => device.Name == DeviceName && device.Id != "")
            .Select(device => device.Id)
            .Distinct()
            .Take(2)
            .ToArray();
        return ids.Length == 1 ? ids[0] : "";
    }

    internal void SetPreferred(bool enabled)
    {
        if (enabled)
        {
            Directory.CreateDirectory(_rootFolder);
            File.WriteAllText(PreferenceMarker, "1");
        }
        else if (Preferred)
            File.Delete(PreferenceMarker);
    }

    internal ProcessStartInfo CreateStartInfo(bool setup)
    {
        var info = new ProcessStartInfo(_executablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(_executablePath),
            RedirectStandardInput = setup,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (setup)
        {
            info.ArgumentList.Add("setup-api-key");
            info.StandardInputEncoding = new UTF8Encoding(false);
        }
        else
        {
            foreach (
                var arg in new[]
                {
                    "--device-name",
                    DeviceName,
                    "--cache-dir",
                    Path.Combine(_rootFolder, "cache"),
                    "--cache-size",
                    "100",
                    // Loopback only, on a random free port. Soloist writes the port to PortFile.
                    "--ws",
                    "127.0.0.1:0",
                    "--initial-volume",
                    Math.Clamp(InitialVolume, 0, 100).ToString(),
                }
            )
                info.ArgumentList.Add(arg);
            if (AudioDevice != null)
            {
                info.ArgumentList.Add("--audio-device");
                info.ArgumentList.Add(AudioDevice);
            }
        }
        info.ArgumentList.Add("--data-dir");
        info.ArgumentList.Add(SessionFolder);
        return info;
    }

    private Process Launch(bool setup)
    {
        if (_disposed)
            throw new ObjectDisposedException("Soloist");
        if (!Installed)
            throw new InvalidOperationException(
                Translate("Install Soloist for Windows from Spotify's page.")
            );
        using var file = File.Open(_executablePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        // The open file cannot be replaced between this check and the start.
        if (!CodeSignature.IsSignedBy(_executablePath, Signer))
            throw new InvalidOperationException(
                Translate("Soloist is not signed by Spotify. Download it from its official page.")
            );
        Directory.CreateDirectory(SessionFolder);
        Directory.CreateDirectory(Path.Combine(_rootFolder, "cache"));
        var process = Process.Start(CreateStartInfo(setup));
        ProcessLeash.Attach(process);
        // Never store this output. It can include session details.
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    internal async Task ConfigureAsync(string value)
    {
        if (!IsValidKey(value))
            throw new InvalidOperationException(
                Translate("Copy the whole Soloist key, without spaces.")
            );
        Stop();
        StopLeftover();
        using var setup = Launch(true);
        try
        {
            using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await setup.StandardInput.WriteLineAsync(value.AsMemory(), timer.Token);
            setup.StandardInput.Close();
            await setup.WaitForExitAsync(timer.Token);
            _hasExpiredInSetup = setup.ExitCode == ExpiredExitCode;
            if (_hasExpiredInSetup)
                throw new InvalidOperationException(ExpiredText);
            if (setup.ExitCode != 0)
                throw new InvalidOperationException(
                    Translate("Soloist couldn't save the key. Copy it again.")
                );
            if (_disposed)
                return;
            File.WriteAllText(ConfiguredMarker, "1");
            SetPreferred(true);
        }
        finally
        {
            if (!setup.HasExited)
                setup.Kill();
        }
    }

    internal void Start()
    {
        if (Running)
            return;
        if (!Configured)
            throw new InvalidOperationException(Translate("Set up your Soloist key first."));
        Stop();
        StopLeftover();
        // A receiver that was killed leaves its old port behind.
        File.Delete(PortFile);
        var process = Launch(false);
        WasReplaced = false;
        _process = process;
        _startedAt = NowMs;
        process.Exited += (_, _) =>
        {
            if (!_disposed && process == _process)
                Exited?.Invoke();
        };
        process.EnableRaisingEvents = true;
    }

    /// <summary>
    /// Plays a track or a playlist. After a single track, Spotify continues with recommendations
    /// for this account. Returns false when the local connection is not available.
    /// </summary>
    internal async Task<bool> TryPlayAsync(string uri)
    {
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        if (connection == null)
            return false;
        await PlayAsync(connection, uri).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Plays a track and returns what Spotify recommends after it once it sounds, with its
    /// position. The list is empty when Soloist or Autoplay is unavailable, and the position is
    /// null when the track did not start.
    /// </summary>
    internal async Task<(List<Song> Recommended, int? PositionMs)> PlayAndRecommendAsync(
        string trackUri
    )
    {
        if (!await TryPlayAsync(trackUri).ConfigureAwait(false))
            return ([], null);
        List<Song> recommended = [];
        // Each read uses a new connection. The one that sent the order also receives earlier
        // status events, which could be mistaken for the answer.
        foreach (int delayMs in RecommendationDelaysMs)
        {
            await Task.Delay(delayMs).ConfigureAwait(false);
            if (await ReadPositionMsAsync(trackUri).ConfigureAwait(false) == null)
                continue;
            recommended = await GetRecommendedAsync().ConfigureAwait(false);
            if (recommended.Count > 0)
                break;
        }
        return (recommended, await ReadPositionMsAsync(trackUri).ConfigureAwait(false));
    }

    /// <summary>Returns null until the track sounds.</summary>
    private async Task<int?> ReadPositionMsAsync(string trackUri)
    {
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        if (connection == null)
            return null;
        var state = await connection
            .RequestAsync(new { type = "command", command = "get_state" }, reply =>
                GetText(reply, "type") == "playback_state"
            )
            .ConfigureAwait(false);
        return GetPositionMs(state, trackUri);
    }

    /// <summary>Soloist gives a position and when it was measured, so add the time since then.</summary>
    private static int? GetPositionMs(JsonNode state, string trackUri)
    {
        var position = state["position"];
        if (
            GetText(state["item"], "uri") != trackUri
            || GetText(state, "status") != "playing"
            || position == null
        )
            return null;
        long elapsedMs = long.TryParse(GetText(position, "timestamp_ms"), out long measuredAt)
            ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - measuredAt
            : 0;
        return GetNumber(position, "position_ms") + (int)Math.Clamp(elapsedMs, 0, 10000);
    }

    private static Task PlayAsync(SoloistConnection connection, string trackUri) =>
        connection.RequestAsync(
            new
            {
                type = "command",
                command = "play",
                uri = trackUri,
            },
            reply => IsResultOf(reply, "play")
        );

    private static bool IsResultOf(JsonNode reply, string command) =>
        GetText(reply, "type") == "command_result" && GetText(reply, "command") == command;

    private static Task<JsonNode> RequestQueueAsync(
        SoloistConnection connection,
        int limit = SavedPlayback.MaxQueuedTracks
    ) =>
        connection.RequestAsync(
            new
            {
                type = "command",
                command = "get_queue",
                limit,
            },
            reply => GetText(reply, "type") == "queue_changed"
        );

    internal static List<Song> GetUpcoming(JsonNode queue, string source) =>
        (queue["upcoming"] as JsonArray ?? new())
            .Where(entry => GetText(entry, "source") == source)
            .Select(entry => Song.ParseSoloist(entry["item"]))
            .Where(track => track != null)
            .ToList();

    /// <summary>Queued tracks that Spotify recommended, as opposed to those the user chose.</summary>
    internal async Task<List<Song>> GetRecommendedAsync()
    {
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        return connection == null
            ? []
            : GetUpcoming(await RequestQueueAsync(connection).ConfigureAwait(false), "autoplay");
    }

    /// <summary>What is left of the playlist or album that is playing.</summary>
    internal async Task<List<Song>> GetContextTracksAsync()
    {
        const int everything = 0;
        using var connection = await SoloistConnection.TryOpenAsync(PortFile).ConfigureAwait(false);
        return connection == null
            ? []
            : GetUpcoming(
                await RequestQueueAsync(connection, everything).ConfigureAwait(false),
                "context"
            );
    }

    internal void Stop()
    {
        var process = _process;
        _process = null;
        ForgetWorker();
        if (process == null)
            return;
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
                process.WaitForExit(1800);
            }
        }
        catch (InvalidOperationException) { }
        finally
        {
            process.Dispose();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }
}
