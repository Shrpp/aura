namespace Aura;

/// <summary>Where the music sounds: the page of devices and the button that opens it.</summary>
internal sealed partial class DevicesScreen(MainWindow window) : AppScreen(window)
{
    // Spotify takes a moment to list the receiver.
    private const int ActivationDelayMs = 900;
    internal List<MediaItem> Devices { get; } = [];
    private Task _deviceScanTask;
    internal string ActiveDeviceId { get; set; } = "";
    private bool _isSelectingOutput;
    internal bool IsReceiverRestricted { get; set; }
    internal bool IsScanningDevices { get; set; }

    internal void Draw()
    {
        if (!Spotify.Connected && !IsTestMode)
        {
            Window.DrawSignInPrompt();
            return;
        }
        const float top = 156;
        float y = Window.BeginScroll(top - MainWindow.TopBarHeight + Devices.Count * 64 + 120);
        Canvas.DrawLabel(Translate("Devices"), ContentLeft, y + 12, 500, 52, 38, InkColor, 2);
        Widgets.DrawIconButton(Icons.Refresh, ContentRight - 14, y + 40, () =>
            RunAndReport(RefreshAsync)
        );
        y += top - MainWindow.TopBarHeight;
        foreach (MediaItem device in Devices)
        {
            bool isActive = device.Id == ActiveDeviceId;
            bool isHovered = Widgets.AddHitArea(ContentLeft, y, ContentWidth, 64, () =>
                RunAndReport(() => SelectOutputAsync(device))
            );
            float hover = Widgets.GetHoverAmount(isHovered);
            Window.DrawRowHighlight(ContentLeft, y, ContentWidth, 64, .05f + .05f * hover);
            Canvas.DrawIcon(
                device.Name == SoloistReceiver.DeviceName ? Icons.Computer : Icons.Devices,
                ContentLeft + 22,
                y + 32,
                20,
                isActive ? ReadyColor : InkColor
            );
            Canvas.DrawLabel(
                device.Name,
                ContentLeft + 58,
                y + 10,
                ContentWidth - 130,
                24,
                17,
                InkColor,
                1
            );
            Canvas.DrawLabel(
                device.Info,
                ContentLeft + 58,
                y + 34,
                ContentWidth - 130,
                20,
                13,
                MutedColor
            );
            if (isActive)
                Canvas.DrawIcon(Icons.CheckMark, ContentRight - 22, y + 32, 15, ReadyColor);
            y += 64;
        }
        if (Devices.Count == 0 && IsScanningDevices)
            Window.DrawSkeletonRows(y, 3);
        else if (Devices.Count == 0)
            Canvas.DrawLabel(
                Translate("Link Aura PC to Spotify from your phone the first time."),
                ContentLeft,
                y,
                ContentWidth,
                40,
                15,
                MutedColor
            );
        if (Devices.Count > 0 || !IsScanningDevices)
            Widgets.DrawButton(
                Translate("Audio on this PC"),
                ContentLeft,
                y + (Devices.Count == 0 ? 56 : 26),
                178,
                Window.SoloistScreen.Open,
                false
            );
        Window.EndScroll();
    }

    internal string OutputName { get; set; } = "";

    internal bool IsReceiverRunning =>
        IsTestMode ? Window.SoloistScreen.ReceiverRunning : Window.Receiver.Running;

    internal Task RefreshAsync()
    {
        if (_deviceScanTask != null && !_deviceScanTask.IsCompleted)
            return _deviceScanTask;
        return _deviceScanTask = ScanOutputsAsync();
    }

    private async Task ScanOutputsAsync()
    {
        IsScanningDevices = true;
        Window.ScanStartedAt = NowMs;
        Motion.Animate(480);
        Invalidate();
        try
        {
            if (IsReceiverRunning)
                Window.SoloistScreen.IsReceiverLoggedIn = await Window.Receiver.IsLoggedInAsync();
            var result = await Spotify.SendAsync("me/player/devices");
            if (IsDisposed)
                return;
            // Another device may be playing, and activating this one would silence it.
            bool isAnyActive = (result?["devices"] as JsonArray ?? []).Any(device =>
                device["is_active"]?.GetValue<bool>() == true
                || GetText(device, "name") == SoloistReceiver.DeviceName
            );
            if (
                Window.SoloistScreen.PrefersLocalOutput
                && Window.SoloistScreen.IsReceiverLoggedIn
                && !Window.SoloistScreen.HasTriedActivation
                && !isAnyActive
            )
            {
                Window.SoloistScreen.HasTriedActivation = true;
                if (await Window.Receiver.TryActivateAsync())
                {
                    if (!IsTestMode)
                        await Task.Delay(ActivationDelayMs);
                    result = await Spotify.SendAsync("me/player/devices");
                }
            }
            if (IsDisposed)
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
                    new(id, name, "", GetText(device, "type") + (active ? "    ·    Activo" : ""))
                );
            }
            Window.SoloistScreen.ReceiverDeviceId = IsReceiverRunning
                ? SoloistReceiver.FindDeviceId(Devices)
                : "";
            if (Window.SoloistScreen.ReceiverDeviceId != "")
            {
                Window.SoloistScreen.ReceiverScanUntil = 0;
                IsReceiverRestricted = false;
            }
            else if (
                Window.SoloistScreen.PrefersLocalOutput
                && IsReceiverRunning
                && Window.SoloistScreen.ReceiverScanUntil == 0
            )
                Window.SoloistScreen.WatchForReceiver();
            if (
                ActiveDeviceId != ""
                && (
                    !Window.SoloistScreen.PrefersLocalOutput
                    || ActiveDeviceId == Window.SoloistScreen.ReceiverDeviceId
                )
            )
                OutputName = Devices.First(device => device.Id == ActiveDeviceId).Name;
        }
        finally
        {
            IsScanningDevices = false;
            if (!IsDisposed)
                Invalidate();
        }
    }

    internal async Task SelectOutputAsync(MediaItem item)
    {
        if (_isSelectingOutput || Window.IsSendingCommand)
            return;
        _isSelectingOutput = true;
        int sessionEpoch = Spotify.SessionEpoch;
        bool local = item.Name == SoloistReceiver.DeviceName && IsReceiverRunning;
        try
        {
            await RefreshAsync();
            if (IsDisposed || sessionEpoch != Spotify.SessionEpoch)
                return;
            var id = local ? Window.SoloistScreen.ReceiverDeviceId : item.Id;
            if (id == "" || !Devices.Any(d => d.Id == id))
            {
                if (local)
                    Window.SoloistScreen.Open();
                ShowToast(
                    IsReceiverRestricted && local
                        ? Translate(
                            "Spotify restricted Aura PC. Choose it from your phone to link it again."
                        )
                        : Translate("The output is no longer available. Choose a device again.")
                );
                return;
            }
            bool isAlreadyActive = id == ActiveDeviceId;
            // An idle local receiver can still be the target of the next /play.
            // Do not transfer to the same output or transfer an empty session.
            bool deferTransfer =
                local
                && !isAlreadyActive
                && (ActiveDeviceId == "" || Window.IsSuspended || Window.CurrentTrack == null);
            if (!isAlreadyActive && !deferTransfer)
            {
                try
                {
                    await Window.SendPlayerCommandAsync(
                        "",
                        "PUT",
                        new { device_ids = new[] { id }, play = false }
                    );
                }
                catch (Exception ex) when (ex is PlaybackDeniedException or NoOutputException)
                {
                    await RefreshAsync();
                    if (sessionEpoch != Spotify.SessionEpoch || IsDisposed)
                        return;
                    if (local && Window.SoloistScreen.ReceiverDeviceId != "")
                        id = Window.SoloistScreen.ReceiverDeviceId;
                    if (ActiveDeviceId != id)
                    {
                        if (
                            local
                            && Window.SoloistScreen.ReceiverDeviceId != ""
                            && !Window.IsPlaying
                        )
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
            if (sessionEpoch != Spotify.SessionEpoch || IsDisposed)
                return;
            if (!isAlreadyActive && !deferTransfer)
                ActiveDeviceId = id;
            if (!IsTestMode && Window.SoloistScreen.PrefersLocalOutput != local)
                Window.Receiver.SetPreferred(local);
            Window.SoloistScreen.PrefersLocalOutput = local;
            OutputName = item.Name;
            Window.SoloistScreen.ReceiverScanUntil = 0;
            if (deferTransfer)
                Window.SuspendSession();
            else if (!isAlreadyActive)
            {
                Window.InvalidatePlayback();
                Window.PendingChange = null;
            }
            ShowToast(
                deferTransfer ? Translate("Aura PC is ready. Press play to listen here.")
                    : isAlreadyActive
                        ? string.Format(Translate("You are already using {0}."), item.Name)
                    : string.Format(Translate("Output selected: {0}."), item.Name),
                3
            );
            if (!IsTestMode)
            {
                if (!isAlreadyActive && !deferTransfer)
                    await Task.Delay(700);
                if (!IsDisposed && sessionEpoch == Spotify.SessionEpoch)
                    await Window.SyncPlaybackAsync(false);
            }
        }
        finally
        {
            _isSelectingOutput = false;
            if (!IsDisposed)
                Invalidate();
        }
    }

    internal string OutputLabel =>
        !Spotify.Connected ? Translate("Not connected")
        : Window.SoloistScreen.PrefersLocalOutput ? SoloistReceiver.DeviceName
        : OutputName != "" ? OutputName
        : Translate("Choose output");

    /// <summary>Name of the output with a dot for its state. Returns the width it used.</summary>
    internal float DrawOutput(float right, float middle, float maxWidth)
    {
        if (maxWidth < 40)
            return 0;
        bool online = Spotify.Connected;
        bool pc = Window.SoloistScreen.PrefersLocalOutput && online;
        bool ready = online && (pc ? Window.SoloistScreen.IsReceiverReady : OutputName != "");
        bool linking =
            online
            && !ready
            && (
                IsScanningDevices
                || pc
                    && Window.SoloistScreen.ReceiverRunning
                    && Window.SoloistScreen.ReceiverScanUntil > NowMs
            );
        string label = OutputLabel;
        float picture = online ? MainWindow.AccountPhotoSize : 7;
        float textStart = picture + (online ? 10 : 8);
        float width = Math.Min(maxWidth, Canvas.MeasureText(label, 13, 1) + textStart + 3);
        float x = right - width;
        bool isHovered = Widgets.AddHitArea(x - 6, middle - 18, width + 12, 36, () =>
            Navigate(
                !online ? Page.Settings
                : Window.Page == Page.Devices ? Page.Home
                : Page.Devices
            )
        );
        int stateColor =
            ready ? ReadyColor
            : linking ? WaitingColor
            : Shade(0x7a7a7a);
        if (online)
            Window.DrawAccountPhoto(x, middle, stateColor);
        else
            Canvas.FillRoundedRect(x, middle - 3, 7, 7, stateColor, 3.5f);
        Canvas.DrawLabel(
            label,
            x + textStart,
            middle - 12,
            width - textStart + 2,
            24,
            13,
            BlendRgb(MutedColor, InkColor, Widgets.GetHoverAmount(isHovered)),
            1
        );
        if (isHovered)
            Widgets.SetTooltip(
                pc && !ready
                    ? IsReceiverRestricted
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
