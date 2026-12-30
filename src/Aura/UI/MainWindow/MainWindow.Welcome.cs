namespace Aura;

internal sealed partial class MainWindow
{
    private const string DocumentsAddress = "https://github.com/Shrpp/aura/blob/main/";

    private float _welcomeFieldX;
    private float _welcomeFieldY;
    private float _welcomeFieldWidth;

    /// <summary>In the smallest window, the rows give up room for the buttons.</summary>
    private float WelcomeRowHeight => _windowHeight < 660 ? 48 : 58;

    /// <summary>What Aura asks Spotify for, in plain words, with the scopes behind each one.</summary>
    private static (string Name, string Reason, string[] Scopes)[] Permissions =>
        [
            (
                Translate("Your library"),
                Translate("See and save Liked Songs, albums and playlists"),
                [
                    "playlist-read-private",
                    "playlist-read-collaborative",
                    "user-library-read",
                    "user-library-modify",
                    "playlist-modify-private",
                    "playlist-modify-public",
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

    private void OpenWelcome()
    {
        if (_overlay == Overlay.Welcome)
            return;
        ToggleOverlay(Overlay.Welcome);
        _isGuideOpen = !_spotify.Connected || _settings.IsGuidePending;
        ReadReceiverState();
        _guideStep = FindGuideStep();
        _inputBox.PlaceholderText = Translate("32-character Client ID");
        _inputBox.Text = _spotify.ClientId;
        LayoutInputs();
        FocusGuideField();
    }

    /// <summary>At startup, unless the user already declined these same permissions.</summary>
    private void OfferWelcome()
    {
        string missing = string.Join(' ', _spotify.MissingPermissions);
        bool isNewRequest = missing != "" && missing != _settings.DeclinedPermissions;
        if (!_spotify.Connected || _settings.IsGuidePending || isNewRequest)
            OpenWelcome();
    }

    private void DeclinePermissions()
    {
        if (_isGuideOpen)
        {
            LeaveGuide();
            return;
        }
        _loginRequest?.Cancel();
        ChangeSetting(() =>
            _settings.DeclinedPermissions = string.Join(' ', _spotify.MissingPermissions)
        );
        CloseOverlay();
    }

    /// <summary>
    /// Signs in, or signs in again with the same Client ID so that Spotify grants what is missing.
    /// </summary>
    private Task RequestSignInAsync()
    {
        if (_spotify.Connected)
            _inputBox.Text = _spotify.ClientId;
        return SignInAsync();
    }

    private void DrawWelcome()
    {
        _widgets.Clear();
        _menuTargets.Clear();
        _overlayBounds = new RectangleF(0, 0, _windowWidth, _windowHeight);
        _canvas.FillRoundedRect(0, 0, _windowWidth, _windowHeight, BackgroundColor);
        float pictureWidth = _windowWidth * .42f;
        float x = pictureWidth + Math.Clamp(_windowWidth * .05f, 40, 84);
        float width = Math.Min(_windowWidth - x - 44, 520);
        if (_isGuideOpen)
        {
            DrawGuide(pictureWidth, x, width);
            return;
        }
        DrawWelcomePicture(pictureWidth);
        DrawWindowButtons();
        float height = 238 + Permissions.Length * WelcomeRowHeight;
        float y = Math.Max(52, (_windowHeight - height) / 2);
        _canvas.DrawTitle(Translate("Spotify permissions"), x - 2, y, width + 16, 54, 42);
        _canvas.DrawLabel(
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
        _canvas.DrawRule(x, y, width);
        y += 18;
        DrawConsent(x, y);
        DrawWelcomeActions(x, y + 34);
    }

    /// <summary>Spotify asks for both documents to be in sight before signing in.</summary>
    private void DrawConsent(float x, float y)
    {
        string consent = Translate("By continuing you accept:");
        string terms = Translate("Terms of use");
        _canvas.DrawLabel(consent, x, y, 300, 24, 13, MutedColor);
        x += _canvas.MeasureText(consent, 13) + 10;
        DrawTextLink(terms, x, y, () => OpenUrl(DocumentsAddress + "TERMS.md"));
        x += _canvas.MeasureText(terms, 13, 1) + 18;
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
        _canvas.DrawRule(x, y, width);
        float top = y + (WelcomeRowHeight - 40) / 2;
        _canvas.DrawLabel(name, x, top, width - 90, 21, 15, InkColor, 1);
        _canvas.DrawLabel(reason, x, top + 21, width - 90, 19, 13, MutedColor);
        if (!_spotify.Connected)
            return;
        bool isGranted = !scopes.Intersect(_spotify.MissingPermissions).Any();
        _canvas.DrawLabel(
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
        string cover = _currentTrack?.Cover ?? "";
        var picture = cover == "" ? null : FindCover(GetLargeCover(cover)) ?? FindCover(cover);
        if (picture != null)
        {
            _canvas.DrawPicture(picture, 0, 0, width, _windowHeight);
            return;
        }
        // Without music yet, Aura shows its own mark.
        _canvas.FillRoundedRect(0, 0, width, _windowHeight, Shade(0x0d0d0d));
        float size = Math.Min(width * .46f, 230);
        DrawLogo(_canvas.Graphics, (width - size) / 2, (_windowHeight - size) / 2, size);
    }

    private void DrawTextLink(string text, float x, float y, Action action)
    {
        float width = _canvas.MeasureText(text, 13, 1);
        bool isHovered = _widgets.AddHitArea(x - 4, y - 4, width + 8, 32, action);
        _canvas.DrawLabel(text, x, y, width + 4, 24, 13, InkColor, 1);
        _canvas.FillGlass(x, y + 21, width, 1, isHovered ? 1 : .4f);
    }

    private void DrawWelcomeActions(float x, float y)
    {
        bool isWaiting = _loginRequest != null;
        bool isComplete = _spotify.MissingPermissions.Length == 0;
        string label =
            isComplete ? Translate("Done")
            : isWaiting ? Translate("Cancel")
            : Translate("Continue with Spotify");
        float width = _canvas.MeasureText(label, 14, 1) + 48;
        _widgets.DrawButton(
            label,
            x,
            y,
            width,
            isComplete ? CloseOverlay : () => RunAndReport(RequestSignInAsync),
            !isWaiting,
            44
        );
        if (isWaiting)
            _canvas.DrawLabel(
                Translate("Finish in your browser…"),
                x + width + 20,
                y,
                260,
                44,
                14,
                MutedColor
            );
        else if (!isComplete)
            _widgets.DrawTab(
                Translate("Not now"),
                x + width + 24,
                y + 5,
                false,
                DeclinePermissions,
                14
            );
    }
}
