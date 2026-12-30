namespace Aura;

/// <summary>The guide of the first day, one step at a time.</summary>
internal sealed partial class GuideScreen(MainWindow window) : AppScreen(window)
{
    private const float GuideRowHeight = 54;
    private const float GuideNumberSize = 26;
    internal bool IsGuideOpen { get; set; }
    private bool _hasStartedGuide;
    internal GuideStep Step { get; set; }

    internal enum GuideStep
    {
        Welcome,
        Account,
        Player,
        Key,
        Phone,
        Done,
    }

    internal bool IsGuideAt(GuideStep step) =>
        Window.OpenOverlay == MainWindow.Overlay.Welcome && IsGuideOpen && Step == step;

    internal GuideStep FindGuideStep() =>
        !Spotify.Connected
            ? _hasStartedGuide
                ? GuideStep.Account
                : GuideStep.Welcome
            : Window.SoloistScreen.NeedsSoloist
                ? GuideStep.Player
                : Window.SoloistScreen.NeedsReceiverKey
                    ? GuideStep.Key
                    : !Window.SoloistScreen.IsReceiverReady
                        ? GuideStep.Phone
                        : GuideStep.Done;

    /// <summary>Moves to the step that is missing now. Painting must not decide it.</summary>
    internal void RefreshGuide()
    {
        if (Window.OpenOverlay != MainWindow.Overlay.Welcome || !IsGuideOpen)
            return;
        GuideStep step = FindGuideStep();
        if (step == Step)
            return;
        Window.StartCrossfade();
        Step = step;
        Widgets.FocusedArea = -1;
        if (step == GuideStep.Done && Settings.IsGuidePending)
            Window.ChangeSetting(() => Settings.IsGuidePending = false);
        Window.LayoutInputs();
        FocusGuideField();
        Invalidate();
    }

    private void FocusGuideField()
    {
        if (Window.InputBox.Visible)
            Window.InputBox.Focus();
        else if (Window.SoloistScreen.ReceiverKeyBox.Visible)
            Window.SoloistScreen.ReceiverKeyBox.Focus();
    }

    internal void StartGuide()
    {
        _hasStartedGuide = true;
        RefreshGuide();
    }

    /// <summary>Aura does not insist at every start. The same steps are in Settings.</summary>
    internal void LeaveGuide()
    {
        Window.LoginRequest?.Cancel();
        Window.SoloistScreen.ReceiverKeyBox.Clear();
        Window.SoloistScreen.ReceiverKeyBox.ClearUndo();
        Window.SoloistScreen.IsEditingReceiverKey = false;
        bool isUnfinished = Spotify.Connected && Step != GuideStep.Done;
        if (Settings.IsGuidePending)
            Window.ChangeSetting(() => Settings.IsGuidePending = false);
        Window.CloseOverlay();
        if (isUnfinished)
            ShowToast(
                new Toast(
                    Translate("You can finish in Audio on this PC."),
                    ActionLabel: Translate("Open"),
                    Action: Window.SoloistScreen.Open
                ),
                8
            );
    }

    private void Draw(float panelWidth, float x, float width)
    {
        if (Step is GuideStep.Welcome)
            DrawWelcomePicture(panelWidth);
        else
            DrawGuideSteps(panelWidth);
        Window.TopBar.DrawWindowButtons();
        float height = Step switch
        {
            GuideStep.Welcome => 186 + Permissions.Length * WelcomeRowHeight,
            GuideStep.Account => 420,
            GuideStep.Player => 292,
            GuideStep.Key => 310,
            GuideStep.Phone => 326,
            _ => 150,
        };
        float y = Math.Max(52, (Window.WindowHeight - height) / 2);
        var (title, hint) = GetGuideTexts();
        Canvas.DrawTitle(title, x - 1, y, width + 16, 44, 34);
        Canvas.DrawLabel(hint, x, y + 48, width, 24, 15, MutedColor);
        y += 92;
        switch (Step)
        {
            case GuideStep.Welcome:
                DrawGuideWelcome(x, y, width);
                break;
            case GuideStep.Account:
                DrawGuideAccount(x, y, width);
                break;
            case GuideStep.Player:
                Window.SoloistScreen.DrawSoloistInstallation(x, y, width);
                break;
            case GuideStep.Key:
                DrawGuideKey(x, y, width);
                break;
            case GuideStep.Phone:
                DrawGuidePhone(x, y, width);
                break;
            default:
                DrawGuideAction(Translate("Choose music"), x, y, Window.CloseOverlay);
                break;
        }
    }

    private (string Title, string Hint) GetGuideTexts() =>
        Step switch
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
        Canvas.FillRoundedRect(0, 0, width, Window.WindowHeight, Shade(0x0d0d0d));
        float x = Math.Clamp(width * .16f, 48, 90);
        DrawWordmark(Canvas.Graphics, x, 54, 20, ToColor(InkColor));
        (GuideStep Step, string Name)[] steps =
        [
            (GuideStep.Account, Translate("Your Spotify")),
            (GuideStep.Player, Translate("The player")),
            (GuideStep.Key, Translate("Your key")),
            (GuideStep.Phone, Translate("Your phone")),
        ];
        float y = (Window.WindowHeight - steps.Length * rowHeight) / 2;
        for (int i = 0; i < steps.Length; i++)
        {
            bool isDone = steps[i].Step < Step;
            bool isCurrent = steps[i].Step == Step;
            if (i < steps.Length - 1)
                Canvas.FillGlass(
                    x + circle / 2 - 1,
                    y + circle + 5,
                    2,
                    rowHeight - circle - 10,
                    isDone ? .5f : .12f,
                    1
                );
            DrawGuideNumber(i + 1, x, y, circle, isDone, isCurrent);
            Canvas.DrawLabel(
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
            Canvas.Graphics.FillPath(brush, circle);
            using var pen = new Pen(Color.White, 2.6f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            Canvas.Graphics.DrawLines(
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
            Canvas.FillRoundedRect(x, y, size, size, InkColor, size / 2);
        else
            Canvas.FillGlass(x, y, size, size, .1f, size / 2);
        int color = isCurrent ? BackgroundColor : MutedColor;
        Canvas.DrawLabel(number.ToString(), x, y, size, size, size * .45f, color, 1, 1);
    }

    private void DrawGuideWelcome(float x, float y, float width)
    {
        foreach (var (name, reason, scopes) in Permissions)
        {
            DrawPermission(name, reason, scopes, x, y, width);
            y += WelcomeRowHeight;
        }
        Canvas.DrawRule(x, y, width);
        DrawConsent(x, y + 16);
        float right = DrawGuideAction(Translate("Start"), x, y + 50, StartGuide);
        Widgets.DrawTab(Translate("Not now"), right, y + 55, false, LeaveGuide, 14);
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
        DrawGuideField(Window.InputBox, x, y, width);
        y += 66;
        bool isWaiting = Window.LoginRequest != null;
        float right = DrawGuideAction(
            isWaiting ? Translate("Cancel") : Translate("Continue with Spotify"),
            x,
            y,
            () => RunAndReport(RequestSignInAsync),
            !isWaiting
        );
        if (isWaiting)
            Canvas.DrawLabel(
                Translate("Finish in your browser…"),
                right,
                y,
                240,
                44,
                14,
                MutedColor
            );
        else
            Widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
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
        DrawGuideField(Window.SoloistScreen.ReceiverKeyBox, x, y, width);
        y += 66;
        float right = DrawGuideAction(
            Window.SoloistScreen.IsConfiguringReceiver
                ? Translate("Saving…")
                : Translate("Save and start"),
            x,
            y,
            () => RunAndReport(Window.SoloistScreen.ConfigureReceiverAsync),
            !Window.SoloistScreen.IsConfiguringReceiver
        );
        if (Window.SoloistScreen.IsEditingReceiverKey)
            Widgets.DrawTab(
                Translate("Cancel"),
                right,
                y + 5,
                false,
                Window.SoloistScreen.CancelKeyChange,
                14
            );
        else
            Widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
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
            Window.SoloistScreen.ReceiverFailed
                    ? Translate("Soloist closed. Check your key and start it again.")
                : Window.SoloistScreen.ReceiverRunning
                    ? Translate("Aura notices by itself. It can take a moment.")
                : Translate("Start Soloist first, so that it appears."),
            x,
            y + 2 * GuideRowHeight,
            width
        );
        y += 3 * GuideRowHeight + 14;
        float right = DrawGuideAction(
            !Window.SoloistScreen.ReceiverRunning ? Translate("Start Soloist")
                : Window.DevicesScreen.IsScanningDevices ? Translate("Checking…")
                : Translate("Check now"),
            x,
            y,
            Window.SoloistScreen.ReceiverRunning
                ? Window.SoloistScreen.CheckReceiver
                : () => Window.ExecuteAndReport(Window.SoloistScreen.StartReceiver),
            !Window.SoloistScreen.ReceiverRunning
        );
        Widgets.DrawTab(
            Translate("Change key"),
            right,
            y + 5,
            false,
            Window.SoloistScreen.EditReceiverKey,
            14
        );
        right += Canvas.MeasureText(Translate("Change key"), 14, 1) + 28;
        Widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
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
        Canvas.FillGlass(x, y + 6, GuideNumberSize, GuideNumberSize, .1f, GuideNumberSize / 2);
        Canvas.DrawLabel(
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
        float linkWidth = link == null ? 0 : Canvas.MeasureText(link, 13, 1);
        float textWidth = width - indent - (link == null ? 0 : linkWidth + 14);
        Canvas.DrawLabel(title, x + indent, y, textWidth, 21, 15, InkColor, 1);
        Canvas.DrawLabel(hint, x + indent, y + 21, width - indent, 19, 13, MutedColor);
        if (link != null)
            DrawTextLink(link, x + width - linkWidth, y - 2, action);
    }

    private void DrawGuideField(TextBox field, float x, float y, float width)
    {
        Window.DrawField(field, x, y, width, 44);
        if (WelcomeFieldX == x && WelcomeFieldY == y && WelcomeFieldWidth == width)
            return;
        (WelcomeFieldX, WelcomeFieldY, WelcomeFieldWidth) = (x, y, width);
        // The text box is a Windows control and cannot move while the window paints.
        if (Window.IsHandleCreated)
            Window.BeginInvoke(Window.LayoutInputs);
    }

    /// <returns>Where the next control goes.</returns>
    internal float DrawGuideAction(
        string label,
        float x,
        float y,
        Action action,
        bool isPrimary = true
    )
    {
        float width = Canvas.MeasureText(label, 14, 1) + 48;
        Widgets.DrawButton(label, x, y, width, action, isPrimary, 44);
        return x + width + 24;
    }
}
