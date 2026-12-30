namespace Aura;

internal sealed partial class MainWindow
{
    // Spotify takes a moment to list the receiver.
    private const int ActivationDelayMs = 900;

    private readonly List<MediaItem> _devices = [];
    private string _outputName = "";
    private Task _deviceScanTask;
    private string _activeDeviceId = "";
    private bool _isSelectingOutput;
    private bool _isReceiverRestricted;
    private bool _isScanningDevices;

    private bool IsReceiverRunning => _isTestMode ? _receiverRunning : _receiver.Running;

    private Task RefreshDevicesAsync()
    {
        if (_deviceScanTask != null && !_deviceScanTask.IsCompleted)
            return _deviceScanTask;
        return _deviceScanTask = ScanOutputsAsync();
    }

    private async Task ScanOutputsAsync()
    {
        _isScanningDevices = true;
        _scanStartedAt = NowMs;
        _motion.Animate(480);
        Invalidate();
        try
        {
            if (IsReceiverRunning)
                _isReceiverLoggedIn = await _receiver.IsLoggedInAsync();
            var result = await _spotify.SendAsync("me/player/devices");
            if (IsDisposed)
                return;
            // Another device may be playing, and activating this one would silence it.
            bool isAnyActive = (result?["devices"] as JsonArray ?? []).Any(device =>
                device["is_active"]?.GetValue<bool>() == true
                || GetText(device, "name") == SoloistReceiver.DeviceName
            );
            if (_prefersLocalOutput && _isReceiverLoggedIn && !_hasTriedActivation && !isAnyActive)
            {
                _hasTriedActivation = true;
                if (await _receiver.TryActivateAsync())
                {
                    if (!_isTestMode)
                        await Task.Delay(ActivationDelayMs);
                    result = await _spotify.SendAsync("me/player/devices");
                }
            }
            if (IsDisposed)
                return;
            _devices.Clear();
            _activeDeviceId = "";
            _isReceiverRestricted = false;
            foreach (var device in result?["devices"] as JsonArray ?? new())
            {
                var id = GetText(device, "id");
                var name = GetText(device, "name");
                if (id == "")
                    continue;
                if (device["is_restricted"]?.GetValue<bool>() == true)
                {
                    if (name == SoloistReceiver.DeviceName)
                        _isReceiverRestricted = true;
                    continue;
                }
                bool active = device["is_active"]?.GetValue<bool>() == true;
                if (active)
                    _activeDeviceId = id;
                _devices.Add(
                    new(id, name, "", GetText(device, "type") + (active ? "    ·    Activo" : ""))
                );
            }
            _receiverDeviceId = IsReceiverRunning ? SoloistReceiver.FindDeviceId(_devices) : "";
            if (_receiverDeviceId != "")
            {
                _receiverScanUntil = 0;
                _isReceiverRestricted = false;
            }
            else if (_prefersLocalOutput && IsReceiverRunning && _receiverScanUntil == 0)
                WatchForReceiver();
            if (
                _activeDeviceId != ""
                && (!_prefersLocalOutput || _activeDeviceId == _receiverDeviceId)
            )
                _outputName = _devices.First(device => device.Id == _activeDeviceId).Name;
        }
        finally
        {
            _isScanningDevices = false;
            if (!IsDisposed)
                Invalidate();
        }
    }

    private async Task SelectOutputAsync(MediaItem item)
    {
        if (_isSelectingOutput || _isSendingCommand)
            return;
        _isSelectingOutput = true;
        int sessionEpoch = _spotify.SessionEpoch;
        bool local = item.Name == SoloistReceiver.DeviceName && IsReceiverRunning;
        try
        {
            await RefreshDevicesAsync();
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                return;
            var id = local ? _receiverDeviceId : item.Id;
            if (id == "" || !_devices.Any(d => d.Id == id))
            {
                if (local)
                    OpenLocalAudio();
                ShowToast(
                    _isReceiverRestricted && local
                        ? Translate(
                            "Spotify restricted Aura PC. Choose it from your phone to link it again."
                        )
                        : Translate("The output is no longer available. Choose a device again.")
                );
                return;
            }
            bool isAlreadyActive = id == _activeDeviceId;
            // An idle local receiver can still be the target of the next /play.
            // Do not transfer to the same output or transfer an empty session.
            bool deferTransfer =
                local
                && !isAlreadyActive
                && (_activeDeviceId == "" || _isSuspended || _currentTrack == null);
            if (!isAlreadyActive && !deferTransfer)
            {
                try
                {
                    await SendPlayerCommandAsync(
                        "",
                        "PUT",
                        new { device_ids = new[] { id }, play = false }
                    );
                }
                catch (Exception ex) when (ex is PlaybackDeniedException or NoOutputException)
                {
                    await RefreshDevicesAsync();
                    if (sessionEpoch != _spotify.SessionEpoch || IsDisposed)
                        return;
                    if (local && _receiverDeviceId != "")
                        id = _receiverDeviceId;
                    if (_activeDeviceId != id)
                    {
                        if (local && _receiverDeviceId != "" && !_isPlaying)
                            deferTransfer = true;
                        else
                            throw new InvalidOperationException(
                                local
                                    ? Translate(
                                        "Spotify didn't move the audio. Choose Aura PC in Spotify and try again."
                                    )
                                    : Translate(
                                        "Spotify couldn't change the output. Choose the device from Spotify."
                                    )
                            );
                    }
                }
            }
            if (sessionEpoch != _spotify.SessionEpoch || IsDisposed)
                return;
            if (!isAlreadyActive && !deferTransfer)
                _activeDeviceId = id;
            if (!_isTestMode && _prefersLocalOutput != local)
                _receiver.SetPreferred(local);
            _prefersLocalOutput = local;
            _outputName = item.Name;
            _receiverScanUntil = 0;
            if (deferTransfer)
                SuspendSession();
            else if (!isAlreadyActive)
            {
                InvalidatePlayback();
                _pendingChange = null;
            }
            ShowToast(
                deferTransfer ? Translate("Aura PC is ready. Press play to listen here.")
                    : isAlreadyActive
                        ? string.Format(Translate("You are already using {0}."), item.Name)
                    : string.Format(Translate("Output selected: {0}."), item.Name),
                3
            );
            if (!_isTestMode)
            {
                if (!isAlreadyActive && !deferTransfer)
                    await Task.Delay(700);
                if (!IsDisposed && sessionEpoch == _spotify.SessionEpoch)
                    await SyncPlaybackAsync(false);
            }
        }
        finally
        {
            _isSelectingOutput = false;
            if (!IsDisposed)
                Invalidate();
        }
    }

    private string OutputLabel =>
        !_spotify.Connected ? Translate("Not connected")
        : _prefersLocalOutput ? SoloistReceiver.DeviceName
        : _outputName != "" ? _outputName
        : Translate("Choose output");

    /// <summary>Name of the output with a dot for its state. Returns the width it used.</summary>
    private float DrawOutput(float right, float middle, float maxWidth)
    {
        if (maxWidth < 40)
            return 0;
        bool online = _spotify.Connected;
        bool pc = _prefersLocalOutput && online;
        bool ready = online && (pc ? IsReceiverReady : _outputName != "");
        bool linking =
            online
            && !ready
            && (_isScanningDevices || pc && _receiverRunning && _receiverScanUntil > NowMs);
        string label = OutputLabel;
        float picture = online ? AccountPhotoSize : 7;
        float textStart = picture + (online ? 10 : 8);
        float width = Math.Min(maxWidth, _canvas.MeasureText(label, 13, 1) + textStart + 3);
        float x = right - width;
        bool isHovered = _widgets.AddHitArea(x - 6, middle - 18, width + 12, 36, () =>
            Navigate(
                !online ? Page.Settings
                : _page == Page.Devices ? Page.Home
                : Page.Devices
            )
        );
        int stateColor =
            ready ? ReadyColor
            : linking ? WaitingColor
            : Shade(0x7a7a7a);
        if (online)
            DrawAccountPhoto(x, middle, stateColor);
        else
            _canvas.FillRoundedRect(x, middle - 3, 7, 7, stateColor, 3.5f);
        _canvas.DrawLabel(
            label,
            x + textStart,
            middle - 12,
            width - textStart + 2,
            24,
            13,
            BlendRgb(MutedColor, InkColor, _widgets.GetHoverAmount(isHovered)),
            1
        );
        if (isHovered)
            _widgets.SetTooltip(
                pc && !ready
                    ? _isReceiverRestricted
                        ? Translate("Link Aura PC again")
                        : linking
                            ? Translate("Connecting to Aura PC")
                            : Translate("Check Aura PC")
                    : online
                        ? Translate("Change output")
                        : Translate("Connect Spotify"),
                x + width / 2,
                middle
            );
        return width;
    }
}
