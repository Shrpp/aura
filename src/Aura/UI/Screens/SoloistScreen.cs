namespace Aura;

/// <summary>Aura PC: installs Soloist, links it and keeps it working.</summary>
internal sealed partial class SoloistScreen(MainWindow window) : AppScreen(window)
{
    internal TextBox ReceiverKeyBox { get; } =
        new()
        {
            BackColor = ToColor(FieldColor),
            ForeColor = ToColor(InkColor),
            BorderStyle = BorderStyle.None,
            MaxLength = 4097,
            UseSystemPasswordChar = true,
            Visible = false,
            AccessibleName = "Clave personal de Spotify Soloist",
        };
    internal bool IsEditingReceiverKey { get; set; }
    internal bool IsConfiguringReceiver { get; set; }
    private long _nextReceiverScanAt;
    internal string ReceiverDeviceId { get; set; } = "";

    internal bool PrefersLocalOutput { get; set; }

    internal bool ReceiverFailed { get; set; }

    internal long ReceiverScanUntil { get; set; }

    internal bool ReceiverInstalled { get; set; }

    internal bool ReceiverConfigured { get; set; }

    internal bool ReceiverRunning { get; set; }

    internal bool IsReceiverLoggedIn { get; set; }

    internal bool HasTriedActivation { get; set; }

    /// <summary>Soloist knows whether it is linked, even when Spotify does not list it.</summary>
    internal bool IsReceiverReady =>
        ReceiverRunning
        && !Window.DevicesScreen.IsReceiverRestricted
        && (ReceiverDeviceId != "" || IsReceiverLoggedIn);

    internal bool NeedsReceiverKey => !ReceiverConfigured || IsEditingReceiverKey;

    // Read this state outside OnPaint. Painting must never wait for a process.
    internal void ReadReceiverState()
    {
        ReceiverInstalled = Window.Receiver.Installed;
        ReceiverConfigured = Window.Receiver.Configured;
        ReceiverRunning = Window.Receiver.Running;
        ReceiverExpired = Window.Receiver.HasExpired;
    }

    internal void Initialize()
    {
        ReadReceiverState();
        Window.Controls.Add(ReceiverKeyBox);
        ReceiverKeyBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunAndReport(ConfigureReceiverAsync);
            }
        };
        Window.Receiver.Exited += () =>
        {
            if (IsDisposed || !Window.IsHandleCreated)
                return;
            try
            {
                Window.BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (IsDisposed || Window.Receiver.Running || !PrefersLocalOutput)
                                return;
                            bool wasReplaced = Window.Receiver.WasReplaced;
                            ReadReceiverState();
                            ReceiverFailed = true;
                            IsReceiverLoggedIn = false;
                            ReceiverDeviceId = "";
                            ReceiverScanUntil = 0;
                            if (Window.DevicesScreen.OutputName == SoloistReceiver.DeviceName)
                            {
                                Window.DevicesScreen.OutputName = "";
                                Window.SuspendSession();
                            }
                            if (wasReplaced)
                            {
                                Window.ExecuteAndReport(StartReceiver);
                                return;
                            }
                            ShowToast(
                                Window.Receiver.HasExpired
                                    ? SoloistReceiver.ExpiredText
                                    : Translate(
                                        "Soloist closed. Check your key and connection in Audio on this PC."
                                    ),
                                8
                            );
                        }
                    )
                );
            }
            catch (InvalidOperationException) { }
        };
    }

    internal void Layout()
    {
        bool isGuide = Window.GuideScreen.IsGuideAt(GuideScreen.GuideStep.Key);
        bool show =
            (
                isGuide
                || Window.OpenOverlay == MainWindow.Overlay.None && Window.Page == Page.LocalAudio
            )
            && !Window.IsMiniPlayer
            && NeedsReceiverKey
            && !NeedsSoloist;
        ReceiverKeyBox.Visible = show;
        if (!show)
            return;
        ReceiverKeyBox.ReadOnly = IsConfiguringReceiver;
        if (isGuide)
            Window.PlaceField(
                ReceiverKeyBox,
                Window.GuideScreen.WelcomeFieldX + 14,
                Window.GuideScreen.WelcomeFieldY,
                Math.Max(1, Window.GuideScreen.WelcomeFieldWidth - 28),
                43,
                16
            );
        else
            Window.PlaceField(
                ReceiverKeyBox,
                MainWindow.PageMargin + 14,
                256,
                ReceiverFieldWidth - 28,
                43,
                16
            );
    }

    private float ReceiverFieldWidth =>
        Math.Min(Window.ClientSize.Width / Canvas.Scale - 2 * MainWindow.PageMargin - 330, 480);

    internal void Open()
    {
        if (Window.Page != Page.LocalAudio)
            Navigate(Page.LocalAudio);
        if (Window.Receiver.Running)
            WatchForReceiver();
        if (ReceiverKeyBox.Visible)
            ReceiverKeyBox.Focus();
    }

    internal void WatchForReceiver()
    {
        ReceiverScanUntil = NowMs + 120000;
        HasTriedActivation = false;
        _nextReceiverScanAt = 0;
    }

    internal void StartReceiver()
    {
        if (!Spotify.Connected)
        {
            Window.GuideScreen.OpenWelcome();
            return;
        }
        Window.Receiver.Start();
        ReadReceiverState();
        PrefersLocalOutput = true;
        Window.Receiver.SetPreferred(true);
        ReceiverFailed = false;
        WatchForReceiver();
        Invalidate();
    }

    internal void RestoreReceiver()
    {
        if (
            !IsTestMode
            && Spotify.Connected
            && Window.Receiver.Configured
            && Window.Receiver.Preferred
        )
            Window.ExecuteAndReport(StartReceiver);
    }

    internal void StopReceiver()
    {
        PrefersLocalOutput = false;
        IsReceiverLoggedIn = false;
        ReceiverDeviceId = "";
        ReceiverScanUntil = 0;
        ReceiverFailed = false;
        Window.Receiver.Stop();
        ReadReceiverState();
        Window.Receiver.SetPreferred(false);
        if (Window.DevicesScreen.OutputName == SoloistReceiver.DeviceName)
        {
            Window.DevicesScreen.OutputName = "";
            if (Window.Checkpoint != null)
                Window.SuspendSession();
        }
        Window.DevicesScreen.Devices.RemoveAll(item => item.Name == SoloistReceiver.DeviceName);
        Invalidate();
    }

    internal async Task ConfigureReceiverAsync()
    {
        if (IsConfiguringReceiver || IsTestMode)
            return;
        if (!Spotify.Connected)
        {
            Window.GuideScreen.OpenWelcome();
            return;
        }
        string value = ReceiverKeyBox.Text.Trim();
        ReceiverKeyBox.Clear();
        ReceiverKeyBox.ClearUndo();
        if (!SoloistReceiver.IsValidKey(value) || value == Spotify.ClientId)
        {
            ShowToast(Translate("Paste the Soloist key. It isn't Aura's Client ID."));
            return;
        }
        IsConfiguringReceiver = true;
        Layout();
        Invalidate();
        int sessionEpoch = Spotify.SessionEpoch;
        try
        {
            ReceiverDeviceId = "";
            PrefersLocalOutput = false;
            ReceiverFailed = false;
            await Window.Receiver.ConfigureAsync(value);
            if (IsDisposed)
                return;
            if (Spotify.SessionEpoch != sessionEpoch)
            {
                Window.Receiver.SetPreferred(false);
                return;
            }
            IsEditingReceiverKey = false;
            StartReceiver();
        }
        finally
        {
            IsConfiguringReceiver = false;
            if (!IsDisposed)
            {
                ReadReceiverState();
                Layout();
                Invalidate();
            }
        }
    }

    internal void PollReceiver(long now)
    {
        // Whoever has the guide open may still be looking for the phone.
        if (
            Window.GuideScreen.IsGuideAt(GuideScreen.GuideStep.Phone)
            && Window.Receiver.Running
            && now > ReceiverScanUntil
        )
            WatchForReceiver();
        if (
            !Spotify.Connected
            || !PrefersLocalOutput
            || !Window.Receiver.Running
            || Window.DevicesScreen.IsScanningDevices
            || Window.IsSendingCommand
            || now < _nextReceiverScanAt
            || now > ReceiverScanUntil
        )
            return;
        // It usually appears within seconds. Later there is less hurry.
        _nextReceiverScanAt = now + (ReceiverScanUntil - now > 90000 ? 5500 : 15000);
        RunAndReport(async () =>
        {
            try
            {
                await Window.DevicesScreen.RefreshAsync();
            }
            catch (Exception)
            {
                _nextReceiverScanAt = NowMs + 30000;
                if (Window.Page == Page.LocalAudio && !IsReceiverLoggedIn)
                    throw;
            }
        });
    }

    internal async Task<string> ResolveOutputAsync(string action, bool refresh = false)
    {
        if (!PrefersLocalOutput || action == "")
            return "";
        if (!Window.DevicesScreen.IsReceiverRunning)
        {
            Open();
            throw new InvalidOperationException(
                Translate("Press Start Soloist to listen here again.")
            );
        }
        if (refresh || ReceiverDeviceId == "")
            await Window.DevicesScreen.RefreshAsync();
        if (
            ReceiverDeviceId == ""
            && !IsTestMode
            && !refresh
            && ReceiverScanUntil > NowMs
            && !Window.DevicesScreen.IsReceiverRestricted
        )
        {
            for (int i = 0; i < 3 && ReceiverDeviceId == "" && Window.Receiver.Running; i++)
            {
                await Task.Delay(650);
                if (IsDisposed || !Spotify.Connected || !PrefersLocalOutput)
                    throw new OperationCanceledException();
                await Window.DevicesScreen.RefreshAsync();
            }
        }
        if (
            ReceiverDeviceId == ""
            && IsReceiverLoggedIn
            && !Window.DevicesScreen.IsReceiverRestricted
        )
            throw new ReceiverNotListedException();
        if (ReceiverDeviceId == "")
        {
            Open();
            throw new InvalidOperationException(
                Translate(
                    "In Spotify on your phone, choose Aura PC and check the connection again."
                )
            );
        }
        return ReceiverDeviceId;
    }

    internal void Draw()
    {
        Window.DrawPageTitle(Translate("Audio on this PC"));
        bool isReady = IsReceiverReady;
        DrawReceiverState(isReady);
        if (NeedsSoloist)
        {
            DrawStep(
                Translate("Install it with one click"),
                Translate(
                    "Aura takes Soloist from Spotify and checks its signature. It's about 10 MB."
                ),
                ContentLeft,
                188,
                ContentWidth
            );
            DrawSoloistInstallation(ContentLeft, 258, ContentWidth);
        }
        else if (NeedsReceiverKey)
            DrawReceiverKeyStep();
        else
            DrawReceiverActions(isReady);
    }

    private void DrawReceiverState(bool isReady)
    {
        string state =
            !ReceiverInstalled ? Translate("The Spotify player is missing")
            : ReceiverExpired ? Translate("Soloist has expired. A new version is needed")
            : ReceiverFailed ? Translate("Soloist closed. Check your key and start it again.")
            : ReceiverRunning && SoundProblem != SoundProblem.None
                ? DescribeSoundProblem(SoundProblem)
            : isReady && PrefersLocalOutput ? Translate("Linked and chosen as the output")
            : isReady ? Translate("Linked. Another output is chosen now")
            : ReceiverRunning ? Translate("Waiting for Spotify to find Aura PC")
            : ReceiverConfigured ? Translate("Soloist is stopped")
            : Translate("Soloist is installed. Your personal key is missing");
        Canvas.FillRoundedRect(ContentLeft, 149, 8, 8, isReady ? ReadyColor : FaintColor, 4);
        Canvas.DrawLabel(state, ContentLeft + 20, 138, ContentWidth - 20, 30, 17, InkColor, 1);
    }

    private void DrawReceiverKeyStep()
    {
        string first = Translate("1. Create your Soloist key and paste it here");
        Canvas.DrawLabel(first, ContentLeft, 208, ContentWidth, 30, 17, InkColor, 1);
        float field = ReceiverFieldWidth;
        Window.DrawField(ReceiverKeyBox, ContentLeft, 256, field, 44);
        Widgets.DrawButton(
            IsConfiguringReceiver ? Translate("Saving…") : Translate("Save and start"),
            ContentLeft + field + 10,
            256,
            168,
            () => RunAndReport(ConfigureReceiverAsync),
            height: 44
        );
        Widgets.DrawButton(
            Translate("Get a key"),
            ContentLeft + field + 188,
            256,
            142,
            () => OpenUrl(SoloistReceiver.KeyUrl),
            false,
            44
        );
        Window.DrawHintText(
            Translate("It's private. Soloist stores it in your Windows profile."),
            306
        );
        string second = Translate("2. Link your phone, just once");
        Canvas.DrawLabel(second, ContentLeft, 362, ContentWidth, 30, 17, InkColor, 1);
        Window.DrawHintText(
            Translate(
                "On the same network, open Spotify on your phone and choose Devices, Aura PC."
            ),
            394
        );
        if (IsEditingReceiverKey)
            Widgets.DrawButton(Translate("Cancel"), ContentLeft, 446, 112, CancelKeyChange, false);
    }

    internal void CheckReceiver()
    {
        WatchForReceiver();
        RunAndReport(Window.DevicesScreen.RefreshAsync);
    }

    internal void EditReceiverKey()
    {
        IsEditingReceiverKey = true;
        Window.GuideScreen.RefreshGuide();
        Layout();
        ReceiverKeyBox.Focus();
    }

    internal void CancelKeyChange()
    {
        IsEditingReceiverKey = false;
        ReceiverKeyBox.Clear();
        ReceiverKeyBox.ClearUndo();
        Window.GuideScreen.RefreshGuide();
        Layout();
    }

    private void DrawReceiverActions(bool isReady)
    {
        string label;
        Action action;
        if (isReady)
        {
            Window.DrawHintText(
                Translate("You can close Spotify on your phone and choose a song in Aura."),
                212
            );
            label = PrefersLocalOutput ? Translate("View collection") : Translate("Use this PC");
            action = PrefersLocalOutput
                ? () => Navigate(Page.Playlists)
                : () => RunAndReport(SelectReceiverAsync);
        }
        else if (ReceiverRunning)
        {
            Window.DrawHintText(
                Translate(
                    "Only the first time: open Spotify on your phone, on the same network, and choose Aura PC."
                ),
                212
            );
            label = Window.DevicesScreen.IsScanningDevices
                ? Translate("Checking…")
                : Translate("Check now");
            action = CheckReceiver;
        }
        else
        {
            Window.DrawHintText(
                Translate("Once started, Aura uses this PC and remembers your choice."),
                212
            );
            label = Translate("Start Soloist");
            action = StartReceiver;
        }
        float x = DrawReceiverButton(label, ContentLeft, action, true);
        if (ReceiverRunning)
            x = DrawReceiverButton(Translate("Stop Soloist"), x, StopReceiver, false);
        DrawReceiverButton(Translate("Change key"), x, EditReceiverKey, false);
        Window.DrawHintText(
            PrefersLocalOutput
                ? Translate("Soloist starts with Aura and closes when you exit.")
                : Translate("You can choose this PC again in Devices."),
            326
        );
        DrawRenewal(356);
    }

    private float DrawReceiverButton(string label, float x, Action action, bool isPrimary)
    {
        float width = Canvas.MeasureText(label, 14, 1) + 40;
        Widgets.DrawButton(label, x, 262, width, action, isPrimary);
        return x + width + 10;
    }

    private Task SelectReceiverAsync() =>
        Window.DevicesScreen.SelectOutputAsync(
            new MediaItem(ReceiverDeviceId, SoloistReceiver.DeviceName)
        );
}
