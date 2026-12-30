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
        _inputBox.PlaceholderText = Translate("32-character Client ID");
        _inputBox.Text = _spotify.ClientId;
        LayoutInputs();
        if (_inputBox.Visible)
            _inputBox.Focus();
    }

    /// <summary>At startup, unless the user already declined these same permissions.</summary>
    private void OfferWelcome()
    {
        string missing = string.Join(' ', _spotify.MissingPermissions);
        bool isNewRequest = missing != "" && missing != _settings.DeclinedPermissions;
        if (!_spotify.Connected || isNewRequest)
            OpenWelcome();
    }

    private void DeclinePermissions()
    {
        _loginRequest?.Cancel();
        if (_spotify.Connected)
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
        _hitAreas.Clear();
        _menuTargets.Clear();
        _sliders.Clear();
        _overlayBounds = new RectangleF(0, 0, _windowWidth, _windowHeight);
        FillRoundedRect(0, 0, _windowWidth, _windowHeight, BackgroundColor);
        float pictureWidth = _windowWidth * .42f;
        DrawWelcomePicture(pictureWidth);
        DrawWindowButtons();
        float x = pictureWidth + Math.Clamp(_windowWidth * .05f, 40, 84);
        float width = Math.Min(_windowWidth - x - 44, 520);
        bool needsClientId = !_spotify.Connected;
        float height = 128 + Permissions.Length * WelcomeRowHeight + (needsClientId ? 224 : 110);
        float y = Math.Max(52, (_windowHeight - height) / 2);
        string title = needsClientId
            ? Translate("Connect your Spotify")
            : Translate("Spotify permissions");
        DrawLabel(title, x - 2, y, width + 20, 54, 42, InkColor, 2);
        DrawLabel(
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
        DrawRule(x, y, width);
        y += 18;
        if (needsClientId)
            y = DrawClientIdStep(x, y, width);
        DrawConsent(x, y);
        DrawWelcomeActions(x, y + 34, needsClientId);
    }

    /// <summary>Spotify asks for both documents to be in sight before signing in.</summary>
    private void DrawConsent(float x, float y)
    {
        string consent = Translate("By continuing you accept:");
        string terms = Translate("Terms of use");
        DrawLabel(consent, x, y, 300, 24, 13, MutedColor);
        x += MeasureText(consent, 13) + 10;
        DrawTextLink(terms, x, y, () => OpenUrl(DocumentsAddress + "TERMS.md"));
        x += MeasureText(terms, 13, 1) + 18;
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
        DrawRule(x, y, width);
        float top = y + (WelcomeRowHeight - 40) / 2;
        DrawLabel(name, x, top, width - 90, 21, 15, InkColor, 1);
        DrawLabel(reason, x, top + 21, width - 90, 19, 13, MutedColor);
        if (!_spotify.Connected)
            return;
        bool isGranted = !scopes.Intersect(_spotify.MissingPermissions).Any();
        DrawLabel(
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
            DrawPicture(picture, 0, 0, width, _windowHeight);
            return;
        }
        // Without music yet, Aura shows its own mark.
        FillRoundedRect(0, 0, width, _windowHeight, 0x0d0d0d);
        float size = Math.Min(width * .46f, 230);
        DrawLogo(_graphics, (width - size) / 2, (_windowHeight - size) / 2, size);
    }

    private float DrawClientIdStep(float x, float y, float width)
    {
        DrawLabel(Translate("Your personal Spotify app"), x, y, width, 24, 15, InkColor, 1);
        DrawLabel(
            Translate("Create it with Web API and this address. Paste its Client ID here:"),
            x,
            y + 24,
            width,
            20,
            13,
            MutedColor
        );
        string panel = Translate("Open dashboard");
        string copy = Translate("Copy address");
        float panelX = x + width - MeasureText(panel, 13, 1);
        float copyX = panelX - MeasureText(copy, 13, 1) - 22;
        DrawTextLink(panel, panelX, y, () => OpenUrl("https://developer.spotify.com/dashboard"));
        DrawTextLink(copy, copyX, y, () =>
        {
            Clipboard.SetText(SpotifyClient.RedirectUri);
            ShowToast(Translate("Address copied."), 3);
        });
        DrawLabel(SpotifyClient.RedirectUri, x, y + 44, width, 22, 13, InkColor, 1);
        float fieldY = y + 74;
        DrawField(_inputBox, x, fieldY, width, 44);
        if (_welcomeFieldX != x || _welcomeFieldY != fieldY || _welcomeFieldWidth != width)
        {
            (_welcomeFieldX, _welcomeFieldY, _welcomeFieldWidth) = (x, fieldY, width);
            // The text box is a Windows control and cannot move while the window paints.
            if (IsHandleCreated)
                BeginInvoke(LayoutInputs);
        }
        return y + 132;
    }

    private void DrawTextLink(string text, float x, float y, Action action)
    {
        float width = MeasureText(text, 13, 1);
        bool isHovered = AddHitArea(x - 4, y - 4, width + 8, 32, action);
        DrawLabel(text, x, y, width + 4, 24, 13, InkColor, 1);
        FillGlass(x, y + 21, width, 1, isHovered ? 1 : .4f);
    }

    private void DrawWelcomeActions(float x, float y, bool needsClientId)
    {
        bool isWaiting = _loginRequest != null;
        bool isComplete = !needsClientId && _spotify.MissingPermissions.Length == 0;
        string label =
            isComplete ? Translate("Done")
            : isWaiting ? Translate("Cancel")
            : Translate("Continue with Spotify");
        float width = MeasureText(label, 14, 1) + 48;
        DrawButton(
            label,
            x,
            y,
            width,
            isComplete ? CloseOverlay : () => RunAndReport(RequestSignInAsync),
            !isWaiting,
            44
        );
        if (isWaiting)
            DrawLabel(
                Translate("Finish in your browser…"),
                x + width + 20,
                y,
                260,
                44,
                14,
                MutedColor
            );
        else if (!isComplete)
            DrawTab(Translate("Not now"), x + width + 24, y + 5, false, DeclinePermissions, 14);
    }
}
