namespace Aura;

internal sealed partial class MainWindow
{
    private readonly SoloistReceiver _receiver;
    private readonly TextBox _receiverKeyBox = new()
    {
        BackColor = ToColor(FieldColor),
        ForeColor = ToColor(InkColor),
        BorderStyle = BorderStyle.None,
        MaxLength = 4097,
        UseSystemPasswordChar = true,
        Visible = false,
        AccessibleName = "Clave personal de Spotify Soloist",
    };
    private string _receiverDeviceId = "";
    private bool _isEditingReceiverKey;
    private bool _isConfiguringReceiver;
    private bool _prefersLocalOutput;
    private bool _receiverFailed;
    private long _nextReceiverScanAt;
    private long _receiverScanUntil;
    private bool _receiverInstalled;
    private bool _receiverConfigured;
    private bool _receiverRunning;
    private bool _isReceiverLoggedIn;
    private bool _hasTriedActivation;

    /// <summary>Soloist knows whether it is linked, even when Spotify does not list it.</summary>
    private bool IsReceiverReady =>
        _receiverRunning
        && !_isReceiverRestricted
        && (_receiverDeviceId != "" || _isReceiverLoggedIn);

    private bool NeedsReceiverKey => !_receiverConfigured || _isEditingReceiverKey;

    // Read this state outside OnPaint. Painting must never wait for a process.
    private void ReadReceiverState()
    {
        _receiverInstalled = _receiver.Installed;
        _receiverConfigured = _receiver.Configured;
        _receiverRunning = _receiver.Running;
        _receiverExpired = _receiver.HasExpired;
    }

    private void InitializeReceiver()
    {
        ReadReceiverState();
        Controls.Add(_receiverKeyBox);
        _receiverKeyBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunAndReport(ConfigureReceiverAsync);
            }
        };
        _receiver.Exited += () =>
        {
            if (IsDisposed || !IsHandleCreated)
                return;
            try
            {
                BeginInvoke(
                    (Action)(
                        () =>
                        {
                            if (IsDisposed || _receiver.Running || !_prefersLocalOutput)
                                return;
                            bool wasReplaced = _receiver.WasReplaced;
                            ReadReceiverState();
                            _receiverFailed = true;
                            _isReceiverLoggedIn = false;
                            _receiverDeviceId = "";
                            _receiverScanUntil = 0;
                            if (_outputName == SoloistReceiver.DeviceName)
                            {
                                _outputName = "";
                                SuspendSession();
                            }
                            if (wasReplaced)
                            {
                                ExecuteAndReport(StartReceiver);
                                return;
                            }
                            ShowToast(
                                _receiver.HasExpired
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

    private void LayoutReceiverKey()
    {
        bool isGuide = IsGuideAt(GuideStep.Key);
        bool show =
            (isGuide || _overlay == Overlay.None && _page == Page.LocalAudio)
            && !_isMiniPlayer
            && NeedsReceiverKey
            && !NeedsSoloist;
        _receiverKeyBox.Visible = show;
        if (!show)
            return;
        _receiverKeyBox.ReadOnly = _isConfiguringReceiver;
        if (isGuide)
            PlaceField(
                _receiverKeyBox,
                _welcomeFieldX + 14,
                _welcomeFieldY,
                Math.Max(1, _welcomeFieldWidth - 28),
                43,
                16
            );
        else
            PlaceField(_receiverKeyBox, PageMargin + 14, 256, ReceiverFieldWidth - 28, 43, 16);
    }

    private float ReceiverFieldWidth =>
        Math.Min(ClientSize.Width / _canvas.Scale - 2 * PageMargin - 330, 480);

    private void OpenLocalAudio()
    {
        if (_page != Page.LocalAudio)
            Navigate(Page.LocalAudio);
        if (_receiver.Running)
            WatchForReceiver();
        if (_receiverKeyBox.Visible)
            _receiverKeyBox.Focus();
    }

    private void WatchForReceiver()
    {
        _receiverScanUntil = NowMs + 120000;
        _hasTriedActivation = false;
        _nextReceiverScanAt = 0;
    }

    private void StartReceiver()
    {
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        _receiver.Start();
        ReadReceiverState();
        _prefersLocalOutput = true;
        _receiver.SetPreferred(true);
        _receiverFailed = false;
        WatchForReceiver();
        Invalidate();
    }

    private void RestoreReceiver()
    {
        if (!_isTestMode && _spotify.Connected && _receiver.Configured && _receiver.Preferred)
            ExecuteAndReport(StartReceiver);
    }

    private void StopReceiver()
    {
        _prefersLocalOutput = false;
        _isReceiverLoggedIn = false;
        _receiverDeviceId = "";
        _receiverScanUntil = 0;
        _receiverFailed = false;
        _receiver.Stop();
        ReadReceiverState();
        _receiver.SetPreferred(false);
        if (_outputName == SoloistReceiver.DeviceName)
        {
            _outputName = "";
            if (_checkpoint != null)
                SuspendSession();
        }
        _devices.RemoveAll(item => item.Name == SoloistReceiver.DeviceName);
        Invalidate();
    }

    private async Task ConfigureReceiverAsync()
    {
        if (_isConfiguringReceiver || _isTestMode)
            return;
        if (!_spotify.Connected)
        {
            OpenWelcome();
            return;
        }
        string value = _receiverKeyBox.Text.Trim();
        _receiverKeyBox.Clear();
        _receiverKeyBox.ClearUndo();
        if (!SoloistReceiver.IsValidKey(value) || value == _spotify.ClientId)
        {
            ShowToast(Translate("Paste the Soloist key. It isn't Aura's Client ID."));
            return;
        }
        _isConfiguringReceiver = true;
        LayoutReceiverKey();
        Invalidate();
        int sessionEpoch = _spotify.SessionEpoch;
        try
        {
            _receiverDeviceId = "";
            _prefersLocalOutput = false;
            _receiverFailed = false;
            await _receiver.ConfigureAsync(value);
            if (IsDisposed)
                return;
            if (_spotify.SessionEpoch != sessionEpoch)
            {
                _receiver.SetPreferred(false);
                return;
            }
            _isEditingReceiverKey = false;
            StartReceiver();
        }
        finally
        {
            _isConfiguringReceiver = false;
            if (!IsDisposed)
            {
                ReadReceiverState();
                LayoutReceiverKey();
                Invalidate();
            }
        }
    }

    private void PollReceiver(long now)
    {
        // Whoever has the guide open may still be looking for the phone.
        if (IsGuideAt(GuideStep.Phone) && _receiver.Running && now > _receiverScanUntil)
            WatchForReceiver();
        if (
            !_spotify.Connected
            || !_prefersLocalOutput
            || !_receiver.Running
            || _isScanningDevices
            || _isSendingCommand
            || now < _nextReceiverScanAt
            || now > _receiverScanUntil
        )
            return;
        // It usually appears within seconds. Later there is less hurry.
        _nextReceiverScanAt = now + (_receiverScanUntil - now > 90000 ? 5500 : 15000);
        RunAndReport(async () =>
        {
            try
            {
                await RefreshDevicesAsync();
            }
            catch (Exception)
            {
                _nextReceiverScanAt = NowMs + 30000;
                if (_page == Page.LocalAudio && !_isReceiverLoggedIn)
                    throw;
            }
        });
    }

    private async Task<string> ResolveOutputAsync(string action, bool refresh = false)
    {
        if (!_prefersLocalOutput || action == "")
            return "";
        if (!IsReceiverRunning)
        {
            OpenLocalAudio();
            throw new InvalidOperationException(
                Translate("Press Start Soloist to listen here again.")
            );
        }
        if (refresh || _receiverDeviceId == "")
            await RefreshDevicesAsync();
        if (
            _receiverDeviceId == ""
            && !_isTestMode
            && !refresh
            && _receiverScanUntil > NowMs
            && !_isReceiverRestricted
        )
        {
            for (int i = 0; i < 3 && _receiverDeviceId == "" && _receiver.Running; i++)
            {
                await Task.Delay(650);
                if (IsDisposed || !_spotify.Connected || !_prefersLocalOutput)
                    throw new OperationCanceledException();
                await RefreshDevicesAsync();
            }
        }
        if (_receiverDeviceId == "" && _isReceiverLoggedIn && !_isReceiverRestricted)
            throw new ReceiverNotListedException();
        if (_receiverDeviceId == "")
        {
            OpenLocalAudio();
            throw new InvalidOperationException(
                Translate(
                    "In Spotify on your phone, choose Aura PC and check the connection again."
                )
            );
        }
        return _receiverDeviceId;
    }

    private void DrawLocalAudioPage()
    {
        DrawPageTitle(Translate("Audio on this PC"));
        bool isReady = IsReceiverReady;
        DrawReceiverState(isReady);
        if (NeedsSoloist)
        {
            DrawStep(
                Translate("Install it with one click"),
                Translate(
                    "Aura takes Soloist from Spotify and checks its signature. It's about 10 MB."
                ),
                _contentLeft,
                188,
                _contentWidth
            );
            DrawSoloistInstallation(_contentLeft, 258, _contentWidth);
        }
        else if (NeedsReceiverKey)
            DrawReceiverKeyStep();
        else
            DrawReceiverActions(isReady);
    }

    private void DrawReceiverState(bool isReady)
    {
        string state =
            !_receiverInstalled ? Translate("The Spotify player is missing")
            : _receiverExpired ? Translate("Soloist has expired. A new version is needed")
            : _receiverFailed ? Translate("Soloist closed. Check your key and start it again.")
            : _receiverRunning && _soundProblem != SoundProblem.None
                ? DescribeSoundProblem(_soundProblem)
            : isReady && _prefersLocalOutput ? Translate("Linked and chosen as the output")
            : isReady ? Translate("Linked. Another output is chosen now")
            : _receiverRunning ? Translate("Waiting for Spotify to find Aura PC")
            : _receiverConfigured ? Translate("Soloist is stopped")
            : Translate("Soloist is installed. Your personal key is missing");
        _canvas.FillRoundedRect(_contentLeft, 149, 8, 8, isReady ? ReadyColor : FaintColor, 4);
        _canvas.DrawLabel(state, _contentLeft + 20, 138, _contentWidth - 20, 30, 17, InkColor, 1);
    }

    private void DrawReceiverKeyStep()
    {
        string first = Translate("1. Create your Soloist key and paste it here");
        _canvas.DrawLabel(first, _contentLeft, 208, _contentWidth, 30, 17, InkColor, 1);
        float field = ReceiverFieldWidth;
        DrawField(_receiverKeyBox, _contentLeft, 256, field, 44);
        _widgets.DrawButton(
            _isConfiguringReceiver ? Translate("Saving…") : Translate("Save and start"),
            _contentLeft + field + 10,
            256,
            168,
            () => RunAndReport(ConfigureReceiverAsync),
            height: 44
        );
        _widgets.DrawButton(
            Translate("Get a key"),
            _contentLeft + field + 188,
            256,
            142,
            () => OpenUrl(SoloistReceiver.KeyUrl),
            false,
            44
        );
        DrawHintText(Translate("It's private. Soloist stores it in your Windows profile."), 306);
        string second = Translate("2. Link your phone, just once");
        _canvas.DrawLabel(second, _contentLeft, 362, _contentWidth, 30, 17, InkColor, 1);
        DrawHintText(
            Translate(
                "On the same network, open Spotify on your phone and choose Devices, Aura PC."
            ),
            394
        );
        if (_isEditingReceiverKey)
            _widgets.DrawButton(
                Translate("Cancel"),
                _contentLeft,
                446,
                112,
                CancelKeyChange,
                false
            );
    }

    private void CheckReceiver()
    {
        WatchForReceiver();
        RunAndReport(RefreshDevicesAsync);
    }

    private void EditReceiverKey()
    {
        _isEditingReceiverKey = true;
        RefreshGuide();
        LayoutReceiverKey();
        _receiverKeyBox.Focus();
    }

    private void CancelKeyChange()
    {
        _isEditingReceiverKey = false;
        _receiverKeyBox.Clear();
        _receiverKeyBox.ClearUndo();
        RefreshGuide();
        LayoutReceiverKey();
    }

    private void DrawReceiverActions(bool isReady)
    {
        string label;
        Action action;
        if (isReady)
        {
            DrawHintText(
                Translate("You can close Spotify on your phone and choose a song in Aura."),
                212
            );
            label = _prefersLocalOutput ? Translate("View collection") : Translate("Use this PC");
            action = _prefersLocalOutput
                ? () => Navigate(Page.Playlists)
                : () => RunAndReport(SelectReceiverAsync);
        }
        else if (_receiverRunning)
        {
            DrawHintText(
                Translate(
                    "Only the first time: open Spotify on your phone, on the same network, and choose Aura PC."
                ),
                212
            );
            label = _isScanningDevices ? Translate("Checking…") : Translate("Check now");
            action = CheckReceiver;
        }
        else
        {
            DrawHintText(
                Translate("Once started, Aura uses this PC and remembers your choice."),
                212
            );
            label = Translate("Start Soloist");
            action = StartReceiver;
        }
        float x = DrawReceiverButton(label, _contentLeft, action, true);
        if (_receiverRunning)
            x = DrawReceiverButton(Translate("Stop Soloist"), x, StopReceiver, false);
        DrawReceiverButton(Translate("Change key"), x, EditReceiverKey, false);
        DrawHintText(
            _prefersLocalOutput
                ? Translate("Soloist starts with Aura and closes when you exit.")
                : Translate("You can choose this PC again in Devices."),
            326
        );
        DrawRenewal(356);
    }

    private float DrawReceiverButton(string label, float x, Action action, bool isPrimary)
    {
        float width = _canvas.MeasureText(label, 14, 1) + 40;
        _widgets.DrawButton(label, x, 262, width, action, isPrimary);
        return x + width + 10;
    }

    private Task SelectReceiverAsync() =>
        SelectOutputAsync(new MediaItem(_receiverDeviceId, SoloistReceiver.DeviceName));
}
