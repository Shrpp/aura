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
            AccessibleName = "Soloist key",
        };
    internal bool IsEditingReceiverKey { get; set; }
    internal bool IsConfiguringReceiver { get; set; }
    internal bool ReceiverFailed { get; set; }

    internal bool ReceiverInstalled { get; set; }

    internal bool ReceiverConfigured { get; set; }

    internal bool NeedsReceiverKey => !ReceiverConfigured || IsEditingReceiverKey;

    // Read this state outside OnPaint. Painting must never wait for a process.
    internal void ReadReceiverState()
    {
        ReceiverInstalled = Receiver.Installed;
        ReceiverConfigured = Receiver.Configured;
        Output.ReceiverRunning = Receiver.Running;
        ReceiverExpired = Receiver.HasExpired;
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
        Receiver.Exited += () =>
        {
            if (IsDisposed || !Window.IsHandleCreated)
                return;
            try
            {
                Window.BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (IsDisposed || Receiver.Running || !Output.PrefersLocalOutput)
                                return;
                            bool wasReplaced = Receiver.WasReplaced;
                            bool closedAfterWorking = Receiver.ClosedAfterWorking;
                            ReadReceiverState();
                            ReceiverFailed = true;
                            Output.IsReceiverLoggedIn = false;
                            Output.ReceiverDeviceId = "";
                            Output.ReceiverScanUntil = 0;
                            if (Output.Name == SoloistReceiver.DeviceName)
                            {
                                Output.Name = "";
                                Player.SuspendSession();
                            }
                            if (wasReplaced)
                            {
                                Window.ExecuteAndReport(StartReceiver);
                                return;
                            }
                            if (closedAfterWorking)
                            {
                                ShowToast(
                                    Translate("Soloist closed, and Aura is starting it again."),
                                    6
                                );
                                Window.ExecuteAndReport(StartReceiver);
                                return;
                            }
                            ShowToast(
                                Receiver.HasExpired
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
        if (Receiver.Running)
            Output.WatchForReceiver();
        if (ReceiverKeyBox.Visible)
            ReceiverKeyBox.Focus();
    }

    internal void StartReceiver()
    {
        if (!Spotify.Connected)
        {
            Window.GuideScreen.OpenWelcome();
            return;
        }
        Receiver.InitialVolume = Settings.ReceiverVolume;
        Player.ShowReceiverVolume();
        Receiver.Start();
        ReadReceiverState();
        Output.PrefersLocalOutput = true;
        Receiver.SetPreferred(true);
        ReceiverFailed = false;
        Output.WatchForReceiver();
        Invalidate();
    }

    internal void RestoreReceiver()
    {
        if (!IsTestMode && Spotify.Connected && Receiver.Configured && Receiver.Preferred)
            Window.ExecuteAndReport(StartReceiver);
    }

    internal void StopReceiver()
    {
        Output.PrefersLocalOutput = false;
        Output.IsReceiverLoggedIn = false;
        Output.ReceiverDeviceId = "";
        Output.ReceiverScanUntil = 0;
        ReceiverFailed = false;
        Receiver.Stop();
        ReadReceiverState();
        Receiver.SetPreferred(false);
        if (Output.Name == SoloistReceiver.DeviceName)
        {
            Output.Name = "";
            if (Player.Checkpoint != null)
                Player.SuspendSession();
        }
        Output.Devices.RemoveAll(item => item.Name == SoloistReceiver.DeviceName);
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
            Output.ReceiverDeviceId = "";
            Output.PrefersLocalOutput = false;
            ReceiverFailed = false;
            await Receiver.ConfigureAsync(value);
            if (IsDisposed)
                return;
            if (Spotify.SessionEpoch != sessionEpoch)
            {
                Receiver.SetPreferred(false);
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
        Receiver.WatchWorker();
        // Whoever has the guide open may still be looking for the phone.
        if (
            Window.GuideScreen.IsGuideAt(GuideScreen.GuideStep.Phone)
            && Receiver.Running
            && now > Output.ReceiverScanUntil
        )
            Output.WatchForReceiver();
        if (
            !Spotify.Connected
            || !Output.PrefersLocalOutput
            || !Receiver.Running
            || Output.IsScanning
            || Player.IsSendingCommand
            || now < Output.NextScanAt
            || now > Output.ReceiverScanUntil
        )
            return;
        // It usually appears within seconds. Later there is less hurry.
        Output.NextScanAt = now + (Output.ReceiverScanUntil - now > 90000 ? 5500 : 15000);
        RunAndReport(async () =>
        {
            try
            {
                await Output.RefreshAsync();
            }
            catch (Exception)
            {
                Output.NextScanAt = NowMs + 30000;
                if (Window.Page == Page.LocalAudio && !Output.IsReceiverLoggedIn)
                    throw;
            }
        });
    }

    internal void Draw()
    {
        Window.DrawPageTitle(Translate("Audio on this PC"));
        bool isReady = Output.IsReceiverReady;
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
            : Output.ReceiverRunning && SoundProblem != SoundProblem.None
                ? DescribeSoundProblem(SoundProblem)
            : isReady && Output.PrefersLocalOutput ? Translate("Linked and chosen as the output")
            : isReady ? Translate("Linked. Another output is chosen now")
            : Output.ReceiverRunning ? Translate("Waiting for Spotify to find Aura PC")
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
        Output.WatchForReceiver();
        RunAndReport(Output.RefreshAsync);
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
            label = Output.PrefersLocalOutput
                ? Translate("View collection")
                : Translate("Use this PC");
            action = Output.PrefersLocalOutput
                ? () => Navigate(Page.Playlists)
                : () => RunAndReport(SelectReceiverAsync);
        }
        else if (Output.ReceiverRunning)
        {
            Window.DrawHintText(
                Translate(
                    "Only the first time: open Spotify on your phone, on the same network, and choose Aura PC."
                ),
                212
            );
            label = Output.IsScanning ? Translate("Checking…") : Translate("Check now");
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
        if (Output.ReceiverRunning)
            x = DrawReceiverButton(Translate("Stop Soloist"), x, StopReceiver, false);
        DrawReceiverButton(Translate("Change key"), x, EditReceiverKey, false);
        Window.DrawHintText(
            Output.PrefersLocalOutput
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
            new MediaItem(Output.ReceiverDeviceId, SoloistReceiver.DeviceName)
        );
}
