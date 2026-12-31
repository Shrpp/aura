namespace Aura;

/// <summary>Where the music sounds: the page of devices and the button that opens it.</summary>
internal sealed partial class DevicesScreen(MainWindow window) : AppScreen(window)
{
    private bool _isSelectingOutput;

    internal void Draw()
    {
        if (!Spotify.Connected && !IsTestMode)
        {
            Window.DrawSignInPrompt();
            return;
        }
        const float top = 156;
        float y = Window.BeginScroll(
            top - MainWindow.TopBarHeight + Output.Devices.Count * 64 + 120
        );
        Canvas.DrawLabel(Translate("Devices"), ContentLeft, y + 12, 500, 52, 38, InkColor, 2);
        Widgets.DrawIconButton(Icons.Refresh, ContentRight - 14, y + 40, () =>
            RunAndReport(Output.RefreshAsync)
        );
        y += top - MainWindow.TopBarHeight;
        foreach (MediaItem device in Output.Devices)
        {
            bool isActive = device.Id == Output.ActiveDeviceId;
            bool isHovered = Widgets.AddHitArea(ContentLeft, y, ContentWidth, 64, () =>
                RunAndReport(() => SelectOutputAsync(device))
            );
            float hover = Widgets.GetHoverAmount(isHovered);
            Window.DrawRowHighlight(ContentLeft, y, ContentWidth, 64, .05f + .05f * hover);
            Canvas.DrawIcon(
                device.Name == SoloistReceiver.DeviceName ? Icons.Computer
                    : device is OutputDevice { IsPhone: true } ? Icons.Phone
                    : Icons.Devices,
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
        if (Output.Devices.Count == 0 && Output.IsScanning)
            Window.DrawSkeletonRows(y, 3);
        else if (Output.Devices.Count == 0)
            Canvas.DrawLabel(
                Translate("The first time, choose Aura PC in the devices of Spotify."),
                ContentLeft,
                y,
                ContentWidth,
                40,
                15,
                MutedColor
            );
        if (Output.Devices.Count > 0 || !Output.IsScanning)
            Widgets.DrawButton(
                Translate("Audio on this PC"),
                ContentLeft,
                y + (Output.Devices.Count == 0 ? 56 : 26),
                178,
                Window.SoloistScreen.Open,
                false
            );
        Window.EndScroll();
    }

    internal async Task SelectOutputAsync(MediaItem item)
    {
        if (_isSelectingOutput || Player.IsSendingCommand)
            return;
        _isSelectingOutput = true;
        int sessionEpoch = Spotify.SessionEpoch;
        bool local = item.Name == SoloistReceiver.DeviceName && Output.IsReceiverRunning;
        try
        {
            await Output.RefreshAsync();
            if (IsDisposed || sessionEpoch != Spotify.SessionEpoch)
                return;
            var id = local ? Output.ReceiverDeviceId : item.Id;
            if (id == "" || !Output.Devices.Any(d => d.Id == id))
            {
                if (local)
                    Window.SoloistScreen.Open();
                ShowToast(
                    Output.IsReceiverRestricted && local
                        ? Translate(
                            "Spotify restricted Aura PC. Choose it again in the devices of Spotify."
                        )
                        : Translate("The output is no longer available. Choose a device again.")
                );
                return;
            }
            bool isAlreadyActive = id == Output.ActiveDeviceId;
            // An idle local receiver can still be the target of the next /play.
            // Do not transfer to the same output or transfer an empty session.
            bool deferTransfer =
                local
                && !isAlreadyActive
                && (
                    Output.ActiveDeviceId == "" || Player.IsSuspended || Player.CurrentTrack == null
                );
            if (!isAlreadyActive && !deferTransfer)
            {
                try
                {
                    await Player.SendCommandAsync(
                        "",
                        "PUT",
                        new { device_ids = new[] { id }, play = false }
                    );
                }
                catch (Exception ex) when (ex is PlaybackDeniedException or NoOutputException)
                {
                    await Output.RefreshAsync();
                    if (sessionEpoch != Spotify.SessionEpoch || IsDisposed)
                        return;
                    if (local && Output.ReceiverDeviceId != "")
                        id = Output.ReceiverDeviceId;
                    if (Output.ActiveDeviceId != id)
                    {
                        if (local && Output.ReceiverDeviceId != "" && !Player.IsPlaying)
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
                Output.ActiveDeviceId = id;
            if (!IsTestMode && Output.PrefersLocalOutput != local)
                Receiver.SetPreferred(local);
            Output.PrefersLocalOutput = local;
            Output.Name = item.Name;
            Output.ReceiverScanUntil = 0;
            if (deferTransfer)
                Player.SuspendSession();
            else if (!isAlreadyActive)
            {
                Player.InvalidatePlayback();
                Player.PendingChange = null;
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
                    await Player.SyncAsync(false);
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
        : Output.PrefersLocalOutput ? SoloistReceiver.DeviceName
        : Output.Name != "" ? Output.Name
        : Translate("Choose output");

    /// <summary>Name of the output with a dot for its state. Returns the width it used.</summary>
    internal float DrawOutput(float right, float middle, float maxWidth)
    {
        if (maxWidth < 40)
            return 0;
        bool online = Spotify.Connected;
        bool pc = Output.PrefersLocalOutput && online;
        bool ready = online && (pc ? Output.IsReceiverReady : Output.Name != "");
        bool linking =
            online
            && !ready
            && (
                Output.IsScanning
                || pc && Output.ReceiverRunning && Output.ReceiverScanUntil > NowMs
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
                    ? Output.IsReceiverRestricted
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
