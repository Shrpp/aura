namespace Aura;

/// <summary>
/// The first minutes with Aura: one task per screen until the music sounds on this PC. Each step
/// is read from what is already done, so it advances by itself and can be continued another day.
/// </summary>
internal sealed partial class MainWindow
{
    private const float GuideRowHeight = 54;
    private const float GuideNumberSize = 26;

    private enum GuideStep
    {
        Welcome,
        Account,
        Player,
        Key,
        Phone,
        Done,
    }

    private bool _isGuideOpen;
    private bool _hasStartedGuide;
    private GuideStep _guideStep;

    private bool IsGuideAt(GuideStep step) =>
        _overlay == Overlay.Welcome && _isGuideOpen && _guideStep == step;

    private GuideStep FindGuideStep() =>
        !_spotify.Connected
            ? _hasStartedGuide
                ? GuideStep.Account
                : GuideStep.Welcome
            : NeedsSoloist
                ? GuideStep.Player
                : NeedsReceiverKey
                    ? GuideStep.Key
                    : !IsReceiverReady
                        ? GuideStep.Phone
                        : GuideStep.Done;

    /// <summary>Moves to the step that is missing now. Painting must not decide it.</summary>
    private void RefreshGuide()
    {
        if (_overlay != Overlay.Welcome || !_isGuideOpen)
            return;
        var step = FindGuideStep();
        if (step == _guideStep)
            return;
        StartCrossfade();
        _guideStep = step;
        _widgets.FocusedArea = -1;
        if (step == GuideStep.Done && _settings.IsGuidePending)
            ChangeSetting(() => _settings.IsGuidePending = false);
        LayoutInputs();
        FocusGuideField();
        Invalidate();
    }

    private void FocusGuideField()
    {
        if (_inputBox.Visible)
            _inputBox.Focus();
        else if (_receiverKeyBox.Visible)
            _receiverKeyBox.Focus();
    }

    private void StartGuide()
    {
        _hasStartedGuide = true;
        RefreshGuide();
    }

    /// <summary>Aura does not insist at every start. The same steps are in Settings.</summary>
    private void LeaveGuide()
    {
        _loginRequest?.Cancel();
        _receiverKeyBox.Clear();
        _receiverKeyBox.ClearUndo();
        _isEditingReceiverKey = false;
        bool isUnfinished = _spotify.Connected && _guideStep != GuideStep.Done;
        if (_settings.IsGuidePending)
            ChangeSetting(() => _settings.IsGuidePending = false);
        CloseOverlay();
        if (isUnfinished)
            ShowToast(
                new Toast(
                    Translate("You can finish in Audio on this PC."),
                    ActionLabel: Translate("Open"),
                    Action: OpenLocalAudio
                ),
                8
            );
    }

    private void DrawGuide(float panelWidth, float x, float width)
    {
        if (_guideStep is GuideStep.Welcome)
            DrawWelcomePicture(panelWidth);
        else
            DrawGuideSteps(panelWidth);
        DrawWindowButtons();
        float height = _guideStep switch
        {
            GuideStep.Welcome => 186 + Permissions.Length * WelcomeRowHeight,
            GuideStep.Account => 420,
            GuideStep.Player => 292,
            GuideStep.Key => 310,
            GuideStep.Phone => 326,
            _ => 150,
        };
        float y = Math.Max(52, (_windowHeight - height) / 2);
        var (title, hint) = GetGuideTexts();
        _canvas.DrawTitle(title, x - 1, y, width + 16, 44, 34);
        _canvas.DrawLabel(hint, x, y + 48, width, 24, 15, MutedColor);
        y += 92;
        switch (_guideStep)
        {
            case GuideStep.Welcome:
                DrawGuideWelcome(x, y, width);
                break;
            case GuideStep.Account:
                DrawGuideAccount(x, y, width);
                break;
            case GuideStep.Player:
                DrawSoloistInstallation(x, y, width);
                break;
            case GuideStep.Key:
                DrawGuideKey(x, y, width);
                break;
            case GuideStep.Phone:
                DrawGuidePhone(x, y, width);
                break;
            default:
                DrawGuideAction(Translate("Choose music"), x, y, CloseOverlay);
                break;
        }
    }

    private (string Title, string Hint) GetGuideTexts() =>
        _guideStep switch
        {
            GuideStep.Welcome => (
                Translate("Welcome to Aura"),
                Translate("This is what it will ask Spotify for, and why.")
            ),
            GuideStep.Account => (
                Translate("Connect your Spotify"),
                Translate("Spotify asks each person for a free app of their own.")
            ),
            GuideStep.Player => (
                Translate("Install the player"),
                Translate("Soloist, by Spotify, plays the music on this PC.")
            ),
            GuideStep.Key => (
                Translate("Add your key"),
                Translate("It lets Soloist play with your account. It's free.")
            ),
            GuideStep.Phone => (
                Translate("Link your phone"),
                Translate("Only this once. Then you can close Spotify there.")
            ),
            _ => (Translate("Aura is ready"), Translate("Choose a song and it will sound here.")),
        };

    /// <summary>The whole path, with what is done and what is left.</summary>
    private void DrawGuideSteps(float width)
    {
        const float rowHeight = 62;
        const float circle = 32;
        _canvas.FillRoundedRect(0, 0, width, _windowHeight, Shade(0x0d0d0d));
        float x = Math.Clamp(width * .16f, 48, 90);
        DrawWordmark(_canvas.Graphics, x, 54, 20, ToColor(InkColor));
        (GuideStep Step, string Name)[] steps =
        [
            (GuideStep.Account, Translate("Your Spotify")),
            (GuideStep.Player, Translate("The player")),
            (GuideStep.Key, Translate("Your key")),
            (GuideStep.Phone, Translate("Your phone")),
        ];
        float y = (_windowHeight - steps.Length * rowHeight) / 2;
        for (int i = 0; i < steps.Length; i++)
        {
            bool isDone = steps[i].Step < _guideStep;
            bool isCurrent = steps[i].Step == _guideStep;
            if (i < steps.Length - 1)
                _canvas.FillGlass(
                    x + circle / 2 - 1,
                    y + circle + 5,
                    2,
                    rowHeight - circle - 10,
                    isDone ? .5f : .12f,
                    1
                );
            DrawGuideNumber(i + 1, x, y, circle, isDone, isCurrent);
            _canvas.DrawLabel(
                steps[i].Name,
                x + circle + 18,
                y,
                width - x - circle - 30,
                circle,
                18,
                isDone || isCurrent ? InkColor : FaintColor,
                isCurrent ? 2 : 1
            );
            y += rowHeight;
        }
    }

    private void DrawGuideNumber(
        int number,
        float x,
        float y,
        float size,
        bool isDone,
        bool isCurrent
    )
    {
        if (isDone)
        {
            using var circle = CreateRoundedRect(x, y, size, size, size / 2);
            using var brush = CreateHaloBrush(new(x, y, size, size));
            _canvas.Graphics.FillPath(brush, circle);
            using var pen = new Pen(Color.White, 2.6f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            _canvas.Graphics.DrawLines(
                pen,
                [
                    new PointF(x + size * .31f, y + size * .52f),
                    new PointF(x + size * .44f, y + size * .65f),
                    new PointF(x + size * .69f, y + size * .38f),
                ]
            );
            return;
        }
        if (isCurrent)
            _canvas.FillRoundedRect(x, y, size, size, InkColor, size / 2);
        else
            _canvas.FillGlass(x, y, size, size, .1f, size / 2);
        int color = isCurrent ? BackgroundColor : MutedColor;
        _canvas.DrawLabel(number.ToString(), x, y, size, size, size * .45f, color, 1, 1);
    }

    private void DrawGuideWelcome(float x, float y, float width)
    {
        foreach (var (name, reason, scopes) in Permissions)
        {
            DrawPermission(name, reason, scopes, x, y, width);
            y += WelcomeRowHeight;
        }
        _canvas.DrawRule(x, y, width);
        DrawConsent(x, y + 16);
        float right = DrawGuideAction(Translate("Start"), x, y + 50, StartGuide);
        _widgets.DrawTab(Translate("Not now"), right, y + 55, false, LeaveGuide, 14);
    }

    private void DrawGuideAccount(float x, float y, float width)
    {
        DrawGuideRow(
            1,
            Translate("Create an app"),
            Translate("Any name and description will do."),
            x,
            y,
            width,
            Translate("Open dashboard"),
            () => OpenUrl("https://developer.spotify.com/dashboard")
        );
        DrawGuideRow(
            2,
            Translate("Paste this in Redirect URIs"),
            SpotifyClient.RedirectUri,
            x,
            y + GuideRowHeight,
            width,
            Translate("Copy address"),
            () =>
            {
                Clipboard.SetText(SpotifyClient.RedirectUri);
                ShowToast(Translate("Address copied."), 3);
            }
        );
        DrawGuideRow(
            3,
            Translate("Press Add, tick Web API and save"),
            Translate("Leave everything else as it is."),
            x,
            y + 2 * GuideRowHeight,
            width
        );
        DrawGuideRow(
            4,
            Translate("Copy its Client ID and paste it here"),
            Translate("Not the Client Secret, which nobody should see."),
            x,
            y + 3 * GuideRowHeight,
            width
        );
        y += 4 * GuideRowHeight;
        DrawGuideField(_inputBox, x, y, width);
        y += 66;
        bool isWaiting = _loginRequest != null;
        float right = DrawGuideAction(
            isWaiting ? Translate("Cancel") : Translate("Continue with Spotify"),
            x,
            y,
            () => RunAndReport(RequestSignInAsync),
            !isWaiting
        );
        if (isWaiting)
            _canvas.DrawLabel(
                Translate("Finish in your browser…"),
                right,
                y,
                240,
                44,
                14,
                MutedColor
            );
        else
            _widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
    }

    private void DrawGuideKey(float x, float y, float width)
    {
        DrawGuideRow(
            1,
            Translate("Create a key"),
            Translate("Use the same Premium account."),
            x,
            y,
            width,
            Translate("Get a key"),
            () => OpenUrl(SoloistReceiver.KeyUrl)
        );
        DrawGuideRow(
            2,
            Translate("Paste it here"),
            Translate("It's private. Soloist stores it on this PC."),
            x,
            y + GuideRowHeight,
            width
        );
        y += 2 * GuideRowHeight;
        DrawGuideField(_receiverKeyBox, x, y, width);
        y += 66;
        float right = DrawGuideAction(
            _isConfiguringReceiver ? Translate("Saving…") : Translate("Save and start"),
            x,
            y,
            () => RunAndReport(ConfigureReceiverAsync),
            !_isConfiguringReceiver
        );
        if (_isEditingReceiverKey)
            _widgets.DrawTab(Translate("Cancel"), right, y + 5, false, CancelKeyChange, 14);
        else
            _widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
    }

    private void DrawGuidePhone(float x, float y, float width)
    {
        DrawGuideRow(
            1,
            Translate("Use the same Wi-Fi as this PC"),
            Translate("If Windows asks about Soloist, allow it."),
            x,
            y,
            width
        );
        DrawGuideRow(
            2,
            Translate("Open Spotify on your phone"),
            Translate("Play any song and tap the devices icon."),
            x,
            y + GuideRowHeight,
            width
        );
        DrawGuideRow(
            3,
            Translate("Choose Aura PC"),
            _receiverFailed ? Translate("Soloist closed. Check your key and start it again.")
                : _receiverRunning ? Translate("Aura notices by itself. It can take a moment.")
                : Translate("Start Soloist first, so that it appears."),
            x,
            y + 2 * GuideRowHeight,
            width
        );
        y += 3 * GuideRowHeight + 14;
        float right = DrawGuideAction(
            !_receiverRunning ? Translate("Start Soloist")
                : _isScanningDevices ? Translate("Checking…")
                : Translate("Check now"),
            x,
            y,
            _receiverRunning ? CheckReceiver : () => ExecuteAndReport(StartReceiver),
            !_receiverRunning
        );
        _widgets.DrawTab(Translate("Change key"), right, y + 5, false, EditReceiverKey, 14);
        right += _canvas.MeasureText(Translate("Change key"), 14, 1) + 28;
        _widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
    }

    private void DrawGuideRow(
        int number,
        string title,
        string hint,
        float x,
        float y,
        float width,
        string link = null,
        Action action = null
    )
    {
        const float indent = GuideNumberSize + 14;
        _canvas.FillGlass(x, y + 6, GuideNumberSize, GuideNumberSize, .1f, GuideNumberSize / 2);
        _canvas.DrawLabel(
            number.ToString(),
            x,
            y + 6,
            GuideNumberSize,
            GuideNumberSize,
            12,
            InkColor,
            1,
            1
        );
        float linkWidth = link == null ? 0 : _canvas.MeasureText(link, 13, 1);
        float textWidth = width - indent - (link == null ? 0 : linkWidth + 14);
        _canvas.DrawLabel(title, x + indent, y, textWidth, 21, 15, InkColor, 1);
        _canvas.DrawLabel(hint, x + indent, y + 21, width - indent, 19, 13, MutedColor);
        if (link != null)
            DrawTextLink(link, x + width - linkWidth, y - 2, action);
    }

    private void DrawGuideField(TextBox field, float x, float y, float width)
    {
        DrawField(field, x, y, width, 44);
        if (_welcomeFieldX == x && _welcomeFieldY == y && _welcomeFieldWidth == width)
            return;
        (_welcomeFieldX, _welcomeFieldY, _welcomeFieldWidth) = (x, y, width);
        // The text box is a Windows control and cannot move while the window paints.
        if (IsHandleCreated)
            BeginInvoke(LayoutInputs);
    }

    /// <returns>Where the next control goes.</returns>
    private float DrawGuideAction(
        string label,
        float x,
        float y,
        Action action,
        bool isPrimary = true
    )
    {
        float width = _canvas.MeasureText(label, 14, 1) + 48;
        _widgets.DrawButton(label, x, y, width, action, isPrimary, 44);
        return x + width + 24;
    }
}
