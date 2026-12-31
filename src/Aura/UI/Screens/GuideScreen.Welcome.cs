namespace Aura;

internal sealed partial class GuideScreen
{
    private const string DocumentsAddress = "https://github.com/Shrpp/aura/blob/main/";
    internal float WelcomeFieldX { get; set; }

    internal float WelcomeFieldY { get; set; }

    internal float WelcomeFieldWidth { get; set; }

    private float PictureWidth => Window.WindowWidth * .42f;

    /// <summary>In the smallest window, the rows give up room for the buttons.</summary>
    private float WelcomeRowHeight => Window.WindowHeight < 660 ? 48 : 58;

    /// <summary>
    /// What Aura asks Spotify for, in plain words, with the scopes behind each one.
    /// </summary>
    private static (string Name, string Reason, string[] Scopes)[] Permissions =>
        [
            (
                Translate("Your library"),
                Translate("See and change Liked Songs, albums, playlists and covers"),
                [
                    "playlist-read-private",
                    "playlist-read-collaborative",
                    "user-library-read",
                    "user-library-modify",
                    "playlist-modify-private",
                    "playlist-modify-public",
                    "ugc-image-upload",
                ]
            ),
            (
                Translate("Playback"),
                Translate("Play, pause and change songs"),
                ["user-read-playback-state", "user-modify-playback-state"]
            ),
            (
                Translate("Your taste"),
                Translate("Top and recent songs, for Home and the DJ"),
                ["user-top-read", "user-read-recently-played"]
            ),
            (
                Translate("Artists you follow"),
                Translate("To show them, follow others and tell you what is new"),
                ["user-follow-read", "user-follow-modify"]
            ),
        ];

    internal void OpenWelcome()
    {
        if (Window.OpenOverlay == MainWindow.Overlay.Welcome)
            return;
        Window.ToggleOverlay(MainWindow.Overlay.Welcome);
        IsGuideOpen = !Spotify.Connected || Settings.IsGuidePending;
        Window.SoloistScreen.ReadReceiverState();
        FindSpotifyApp();
        Step = FindGuideStep();
        Window.InputBox.PlaceholderText = Translate("Your Client ID");
        Window.InputBox.Text = Spotify.ClientId;
        Window.LayoutInputs();
        FocusGuideField();
    }

    /// <summary>At startup, unless the user already declined these same permissions.</summary>
    internal void OfferWelcome()
    {
        string missing = string.Join(' ', Spotify.MissingPermissions);
        bool isNewRequest = missing != "" && missing != Settings.DeclinedPermissions;
        if (!Spotify.Connected || Settings.IsGuidePending || isNewRequest)
            OpenWelcome();
    }

    internal void DeclinePermissions()
    {
        if (IsGuideOpen)
        {
            LeaveGuide();
            return;
        }
        Window.LoginRequest?.Cancel();
        Window.ChangeSetting(() =>
            Settings.DeclinedPermissions = string.Join(' ', Spotify.MissingPermissions)
        );
        Window.CloseOverlay();
    }

    /// <summary>
    /// Signs in, or signs in again with the same Client ID so that Spotify grants what is missing.
    /// </summary>
    internal Task RequestSignInAsync()
    {
        if (Spotify.Connected)
            Window.InputBox.Text = Spotify.ClientId;
        return Window.SignInAsync();
    }

    internal void DrawWelcome()
    {
        Widgets.Clear();
        Window.MenuTargets.Clear();
        Window.OverlayBounds = new RectangleF(0, 0, Window.WindowWidth, Window.WindowHeight);
        Canvas.FillRoundedRect(0, 0, Window.WindowWidth, Window.WindowHeight, BackgroundColor);
        float pictureWidth = PictureWidth;
        float x = pictureWidth + Math.Clamp(Window.WindowWidth * .05f, 40, 84);
        float width = Math.Min(Window.WindowWidth - x - 44, 520);
        if (IsGuideOpen)
        {
            Draw(pictureWidth, x, width);
            return;
        }
        DrawWelcomePicture(pictureWidth);
        Window.TopBar.DrawWindowButtons();
        float height = 238 + Permissions.Length * WelcomeRowHeight;
        float y = Math.Max(52, (Window.WindowHeight - height) / 2);
        Canvas.DrawTitle(Translate("Spotify permissions"), x - 2, y, width + 16, 54, 42);
        Canvas.DrawLabel(
            Translate("Asked only once. The session is stored encrypted on your PC."),
            x,
            y + 58,
            width,
            26,
            15,
            MutedColor
        );
        y += 104;
        foreach (var (name, reason, scopes) in Permissions)
        {
            DrawPermission(name, reason, scopes, x, y, width);
            y += WelcomeRowHeight;
        }
        Canvas.DrawRule(x, y, width);
        y += 18;
        DrawConsent(x, y);
        DrawWelcomeActions(x, y + 34);
    }

    /// <summary>Spotify asks for both documents to be in sight before signing in.</summary>
    private void DrawConsent(float x, float y)
    {
        string consent = Translate("By continuing you accept:");
        string terms = Translate("Terms of use");
        Canvas.DrawLabel(consent, x, y, 300, 24, 13, MutedColor);
        x += Canvas.MeasureText(consent, 13) + 10;
        DrawTextLink(terms, x, y, () => OpenUrl(DocumentsAddress + "TERMS.md"));
        x += Canvas.MeasureText(terms, 13, 1) + 18;
        DrawTextLink(Translate("Privacy"), x, y, () => OpenUrl(DocumentsAddress + "PRIVACY.md"));
    }

    private void DrawPermission(
        string name,
        string reason,
        string[] scopes,
        float x,
        float y,
        float width
    )
    {
        Canvas.DrawRule(x, y, width);
        float top = y + (WelcomeRowHeight - 40) / 2;
        Canvas.DrawLabel(name, x, top, width - 90, 21, 15, InkColor, 1);
        Canvas.DrawLabel(reason, x, top + 21, width - 90, 19, 13, MutedColor);
        if (!Spotify.Connected)
            return;
        bool isGranted = !scopes.Intersect(Spotify.MissingPermissions).Any();
        Canvas.DrawLabel(
            isGranted ? Translate("Granted") : Translate("Missing"),
            x + width - 90,
            y,
            90,
            WelcomeRowHeight,
            13,
            isGranted ? ReadyColor : InkColor,
            1,
            2
        );
    }

    private void DrawWelcomePicture(float width)
    {
        string cover = Player.CurrentTrack?.Cover ?? "";
        var picture =
            cover == ""
                ? null
                : Window.CoverStore.Find(CoverStore.GetLargeCover(cover))
                    ?? Window.CoverStore.Find(cover);
        if (picture != null)
        {
            Canvas.DrawPicture(picture, 0, 0, width, Window.WindowHeight);
            return;
        }
        // Without music yet, Aura shows its own mark.
        Canvas.FillRoundedRect(0, 0, width, Window.WindowHeight, Shade(0x0d0d0d));
        float size = Math.Min(width * .46f, 230);
        DrawLogo(
            Canvas.Graphics,
            (width - size) / 2,
            (Window.WindowHeight - size) / 2,
            size,
            ToColor(InkColor)
        );
        if (!IsGuideOpen)
            return;
        DrawMovingBars(width / 2, (Window.WindowHeight + size) / 2 + 70, .7f);
        if (Motion.IsEnabled)
            KeepMoving();
    }

    internal void DrawTextLink(string text, float x, float y, Action action)
    {
        float width = Canvas.MeasureText(text, 13, 1);
        bool isHovered = Widgets.AddHitArea(x - 4, y - 4, width + 8, 32, action);
        Canvas.DrawLabel(text, x, y, width + 4, 24, 13, InkColor, 1);
        Canvas.FillGlass(x, y + 21, width, 1, isHovered ? 1 : .4f);
    }

    private void DrawWelcomeActions(float x, float y)
    {
        bool isWaiting = Window.LoginRequest != null;
        bool isComplete = Spotify.MissingPermissions.Length == 0;
        string label =
            isComplete ? Translate("Done")
            : isWaiting ? Translate("Cancel")
            : Translate("Continue with Spotify");
        float width = Canvas.MeasureText(label, 14, 1) + 48;
        Widgets.DrawButton(
            label,
            x,
            y,
            width,
            isComplete ? Window.CloseOverlay : () => RunAndReport(RequestSignInAsync),
            !isWaiting,
            44
        );
        if (isWaiting)
            Canvas.DrawLabel(
                Translate("Finish in your browser…"),
                x + width + 20,
                y,
                260,
                44,
                14,
                MutedColor
            );
        else if (!isComplete)
            Widgets.DrawTab(
                Translate("Not now"),
                x + width + 24,
                y + 5,
                false,
                DeclinePermissions,
                14
            );
    }
}
