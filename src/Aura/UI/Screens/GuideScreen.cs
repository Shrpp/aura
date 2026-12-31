namespace Aura;

/// <summary>The guide of the first day, one step at a time.</summary>
internal sealed partial class GuideScreen(MainWindow window) : AppScreen(window)
{
    private const float GuideRowHeight = 54;
    private const float GuideNumberSize = 26;
    private const string DashboardAddress = "https://developer.spotify.com/dashboard";
    private const string SpotifyAppAddress = "spotify:";
    private const string SpotifyDownloadAddress = "https://www.spotify.com/download/windows/";
    internal bool IsGuideOpen { get; set; }

    /// <summary>Spotify on this PC links Aura PC as well as the phone does.</summary>
    internal bool IsLinkingFromPhone { get; set; }
    private bool _hasSpotifyApp;
    private bool _hasStartedGuide;
    internal GuideStep Step { get; set; }

    internal enum GuideStep
    {
        Welcome,
        Account,
        Player,
        Key,
        Connect,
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
                    : !Output.IsReceiverReady
                        ? GuideStep.Connect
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

    /// <summary>
    /// The number was copied in the browser, so nobody has to paste it. Only the shape of a Client
    /// ID is taken, and only while Aura asks for it.
    /// </summary>
    internal void ReadCopiedClientId()
    {
        if (!IsGuideAt(GuideStep.Account) || Window.InputBox.Text != "")
            return;
        try
        {
            FillClientId(Clipboard.GetText().Trim());
        }
        catch (ExternalException)
        {
            // Another program is using it. The user can still paste.
        }
    }

    internal void FillClientId(string copied)
    {
        if (!Regex.IsMatch(copied, "^[0-9a-f]{32}$"))
            return;
        Window.InputBox.Text = copied;
        ShowToast(Translate("Client ID added. Now press Continue."), 6);
    }

    private void FindSpotifyApp()
    {
        using var opener = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(
            @"spotify\shell\open\command"
        );
        _hasSpotifyApp = IsTestMode || opener != null;
        IsLinkingFromPhone = !_hasSpotifyApp;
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
            DrawGuidePicture(panelWidth);
        Window.TopBar.DrawWindowButtons();
        float height = Step switch
        {
            GuideStep.Welcome => 186 + Permissions.Length * WelcomeRowHeight,
            GuideStep.Account => 420,
            GuideStep.Player => 292,
            GuideStep.Key => 310,
            GuideStep.Connect => 372,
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
            case GuideStep.Connect:
                DrawGuideConnection(x, y, width);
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
                Translate("Aura will ask Spotify for these permissions:")
            ),
            GuideStep.Account => (
                Translate("Connect your Spotify"),
                Translate("You need a free Client ID from Spotify. Create it like this:")
            ),
            GuideStep.Player => (
                Translate("Install the player"),
                Translate("Aura plays music on this PC through Soloist, Spotify's own player.")
            ),
            GuideStep.Key => (
                Translate("Add your key"),
                Translate("Soloist uses it to play from your account. It's free.")
            ),
            GuideStep.Connect => (
                Translate("Choose Aura PC in Spotify"),
                Translate("This links the PC to your account. You only do it once.")
            ),
            _ => (Translate("Aura is ready"), Translate("Choose a song and it will sound here.")),
        };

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
            Translate("Press Create app on Spotify's page"),
            Translate("Sign in with your usual Spotify. Any name will do."),
            x,
            y,
            width,
            Translate("Open the page"),
            () =>
            {
                ChooseScene(0);
                OpenUrl(DashboardAddress);
            }
        );
        DrawGuideRow(
            2,
            Translate("Paste this in Redirect URIs"),
            SpotifyClient.RedirectUri,
            x,
            y + GuideRowHeight,
            width,
            Translate("Copy"),
            () =>
            {
                ChooseScene(1);
                Clipboard.SetText(SpotifyClient.RedirectUri);
                ShowToast(Translate("Address copied. Now paste it on Spotify's page."), 4);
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
            Translate("Copy the Client ID and come back"),
            Translate("Aura fills it in by itself. Never share the Client Secret."),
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
            Translate("Create your key"),
            Translate("On Spotify's page, with the same Premium account."),
            x,
            y,
            width,
            Translate("Get a key"),
            () => OpenUrl(SoloistReceiver.KeyUrl)
        );
        DrawGuideRow(
            2,
            Translate("Paste it here"),
            Translate("Treat it like a password. It's only stored on this PC."),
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

    private void DrawGuideConnection(float x, float y, float width)
    {
        Widgets.DrawSegments(
            "guide-device",
            x,
            y,
            [Translate("With this PC"), Translate("With my phone")],
            IsLinkingFromPhone ? 1 : 0,
            choice =>
            {
                IsLinkingFromPhone = choice == 1;
                ShowScenesInTurn();
                Invalidate();
            }
        );
        y += 54;
        if (IsLinkingFromPhone)
            DrawGuideRow(
                1,
                Translate("Play a song in Spotify, on your phone"),
                Translate("With the same Wi-Fi as this PC."),
                x,
                y,
                width
            );
        else
            DrawGuideRow(
                1,
                Translate("Play a song in Spotify, on this PC"),
                _hasSpotifyApp
                    ? Translate("If Windows asks about Soloist, allow it.")
                    : Translate("It has to be the Windows app, not the web page."),
                x,
                y,
                width,
                _hasSpotifyApp ? Translate("Open Spotify") : Translate("Download it"),
                () =>
                {
                    ChooseScene(0);
                    OpenUrl(_hasSpotifyApp ? SpotifyAppAddress : SpotifyDownloadAddress);
                }
            );
        DrawGuideRow(
            2,
            Translate("Press the devices icon"),
            IsLinkingFromPhone
                ? Translate("At the bottom, next to the song.")
                : Translate("At the bottom right, next to the volume."),
            x,
            y + GuideRowHeight,
            width
        );
        DrawGuideRow(
            3,
            Translate("Choose Aura PC"),
            Window.SoloistScreen.ReceiverFailed
                    ? Translate("Soloist closed. Check your key and start it again.")
                : Output.ReceiverRunning
                    ? Translate("Aura notices by itself. It can take a moment.")
                : Translate("Start Soloist first, so that it appears."),
            x,
            y + 2 * GuideRowHeight,
            width
        );
        y += 3 * GuideRowHeight + 10;
        float right = DrawGuideAction(
            !Output.ReceiverRunning ? Translate("Start Soloist")
                : Output.IsScanning ? Translate("Checking…")
                : Translate("Check now"),
            x,
            y,
            Output.ReceiverRunning
                ? Window.SoloistScreen.CheckReceiver
                : () => Window.ExecuteAndReport(Window.SoloistScreen.StartReceiver),
            !Output.ReceiverRunning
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

    /// <summary>One thing to do. Its number is lit while the picture shows it.</summary>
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
        // First, so that the link stays on top of it.
        Widgets.AddHitArea(x - 6, y - 4, width + 12, GuideRowHeight - 6, () =>
            ChooseScene(number - 1)
        );
        bool isShown = GetPicture(CountScenes()).Scene == number - 1;
        float light = Widgets.GlideTo("guide-row-" + number, isShown ? 1 : 0);
        Canvas.FillShape(
            x,
            y + 6,
            GuideNumberSize,
            GuideNumberSize,
            GetClearInk(.1f + .9f * light),
            GuideNumberSize / 2
        );
        Canvas.DrawLabel(
            number.ToString(),
            x,
            y + 6,
            GuideNumberSize,
            GuideNumberSize,
            12,
            BlendRgb(InkColor, BackgroundColor, light),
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
