namespace Aura;

/// <summary>
/// The device where the music sounds: the ones Spotify offers, and Soloist on this PC.
/// </summary>
internal sealed partial class AudioOutput(IAppHost host) : AppService(host)
{
    private Task _scan;

    // Spotify takes a moment to list the receiver.
    private const int ActivationDelayMs = 900;
    internal bool IsReceiverRunning => IsTestMode ? ReceiverRunning : Receiver.Running;

    internal event Action ScanStarted;

    /// <summary>The device that plays, or an empty text.</summary>
    internal string Name { get; set; } = "";

    internal bool IsScanning { get; set; }

    internal bool IsReceiverRestricted { get; set; }

    internal string ActiveDeviceId { get; set; } = "";

    internal List<MediaItem> Devices { get; } = [];

    /// <summary>Soloist knows whether it is linked, even when Spotify does not list it.</summary>
    internal bool IsReceiverReady =>
        ReceiverRunning && !IsReceiverRestricted && (ReceiverDeviceId != "" || IsReceiverLoggedIn);

    internal bool HasTriedActivation { get; set; }

    internal bool IsReceiverLoggedIn { get; set; }

    internal bool ReceiverRunning { get; set; }

    internal long ReceiverScanUntil { get; set; }

    internal bool PrefersLocalOutput { get; set; }

    internal string ReceiverDeviceId { get; set; } = "";

    internal long NextScanAt { get; set; }

    internal void WatchForReceiver()
    {
        ReceiverScanUntil = NowMs + 120000;
        HasTriedActivation = false;
        NextScanAt = 0;
    }

    internal async Task<string> ResolveAsync(string action, bool refresh = false)
    {
        if (!PrefersLocalOutput || action == "")
            return "";
        if (!IsReceiverRunning)
        {
            Host.AskForOutput();
            throw new InvalidOperationException(
                Translate("Press Start Soloist to listen here again.")
            );
        }
        if (refresh || ReceiverDeviceId == "")
            await RefreshAsync();
        if (
            ReceiverDeviceId == ""
            && !IsTestMode
            && !refresh
            && ReceiverScanUntil > NowMs
            && !IsReceiverRestricted
        )
        {
            for (int i = 0; i < 3 && ReceiverDeviceId == "" && Receiver.Running; i++)
            {
                await Task.Delay(650);
                if (IsClosed || !Spotify.Connected || !PrefersLocalOutput)
                    throw new OperationCanceledException();
                await RefreshAsync();
            }
        }
        if (ReceiverDeviceId == "" && IsReceiverLoggedIn && !IsReceiverRestricted)
            throw new ReceiverNotListedException();
        if (ReceiverDeviceId == "")
        {
            Host.AskForOutput();
            throw new InvalidOperationException(
                Translate(
                    "In Spotify, on this PC or your phone, choose Aura PC and check the connection again."
                )
            );
        }
        return ReceiverDeviceId;
    }

    private static string GetKindName(string type) =>
        type.ToLowerInvariant() switch
        {
            "computer" or "chromebook" => Translate("Computer"),
            "smartphone" => Translate("Phone"),
            "tablet" => Translate("Tablet"),
            "speaker" or "avr" or "audiodongle" or "castaudio" => Translate("Speaker"),
            "tv" or "stb" or "castvideo" => Translate("TV"),
            "gameconsole" => Translate("Game console"),
            "automobile" or "carthing" => Translate("Car"),
            "smartwatch" => Translate("Watch"),
            _ => Translate("Other device"),
        };

    internal Task RefreshAsync()
    {
        if (_scan != null && !_scan.IsCompleted)
            return _scan;
        return _scan = ScanAsync();
    }

    private async Task ScanAsync()
    {
        IsScanning = true;
        ScanStarted?.Invoke();
        Invalidate();
        try
        {
            if (IsReceiverRunning)
                IsReceiverLoggedIn = await Receiver.IsLoggedInAsync();
            var result = await Spotify.SendAsync("me/player/devices");
            if (IsClosed)
                return;
            // Another device may be playing, and activating this one would silence it.
            bool isAnyActive = (result?["devices"] as JsonArray ?? []).Any(device =>
                device["is_active"]?.GetValue<bool>() == true
                || GetText(device, "name") == SoloistReceiver.DeviceName
            );
            if (PrefersLocalOutput && IsReceiverLoggedIn && !HasTriedActivation && !isAnyActive)
            {
                HasTriedActivation = true;
                if (await Receiver.TryActivateAsync())
                {
                    if (!IsTestMode)
                        await Task.Delay(ActivationDelayMs);
                    result = await Spotify.SendAsync("me/player/devices");
                }
            }
            if (IsClosed)
                return;
            Devices.Clear();
            ActiveDeviceId = "";
            IsReceiverRestricted = false;
            foreach (var device in result?["devices"] as JsonArray ?? new())
            {
                var id = GetText(device, "id");
                var name = GetText(device, "name");
                if (id == "")
                    continue;
                if (device["is_restricted"]?.GetValue<bool>() == true)
                {
                    if (name == SoloistReceiver.DeviceName)
                        IsReceiverRestricted = true;
                    continue;
                }
                bool active = device["is_active"]?.GetValue<bool>() == true;
                if (active)
                    ActiveDeviceId = id;
                Devices.Add(
                    new OutputDevice(
                        id,
                        name,
                        GetKindName(GetText(device, "type"))
                            + (active ? "    ·    " + Translate("Active") : ""),
                        GetText(device, "type").ToLowerInvariant() == "smartphone"
                    )
                );
            }
            ReceiverDeviceId = IsReceiverRunning ? SoloistReceiver.FindDeviceId(Devices) : "";
            if (ReceiverDeviceId != "")
            {
                ReceiverScanUntil = 0;
                IsReceiverRestricted = false;
            }
            else if (PrefersLocalOutput && IsReceiverRunning && ReceiverScanUntil == 0)
                WatchForReceiver();
            if (ActiveDeviceId != "" && (!PrefersLocalOutput || ActiveDeviceId == ReceiverDeviceId))
                Name = Devices.First(device => device.Id == ActiveDeviceId).Name;
        }
        finally
        {
            IsScanning = false;
            if (!IsClosed)
                Invalidate();
        }
    }
}
