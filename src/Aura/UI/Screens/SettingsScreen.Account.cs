namespace Aura;

/// <summary>The account, the services that Aura uses and what it keeps on this PC.</summary>
internal sealed partial class SettingsScreen
{
    /// <summary>The limit of <see cref="CoverCache"/>.</summary>
    private const float MaxCoverMegabytes = 24;
    private bool _startsWithWindows;
    internal long CoverBytes { get; set; }

    private void DrawAccountSettings()
    {
        DrawGroup("", CreateAccountRow());
        if (!Spotify.Connected)
            return;
        bool isComplete = Spotify.MissingPermissions.Length == 0;
        DrawGroup(
            Translate("Your session"),
            CreateActionRow(
                Translate("Permissions"),
                isComplete
                    ? Translate("Aura has all the ones it uses")
                    : Translate("Some are missing for Home and your collection"),
                isComplete ? Translate("View") : Translate("Review"),
                Window.GuideScreen.OpenWelcome
            ),
            CreateConfirmedRow(
                Translate("Sign out"),
                Translate(
                    "Deletes the session, last position and what the DJ learned from this PC"
                ),
                Translate("Sign out"),
                Window.SignOut
            )
        );
    }

    private Row CreateAccountRow()
    {
        const float height = 104;
        const float photoSize = 64;
        return new(height, y =>
        {
            float middle = y + height / 2;
            bool isConnected = Spotify.Connected;
            Window.DrawAccountPhoto(
                _left,
                middle,
                isConnected ? ReadyColor : WaitingColor,
                photoSize
            );
            string action = Translate("Connect");
            float buttonWidth = isConnected ? 0 : MeasureButton(action);
            float left = _left + photoSize + 20;
            float room = _left + _width - buttonWidth - 16 - left;
            string name = Window.AccountName.Trim();
            Canvas.DrawLabel(
                isConnected && name != "" ? name : "Spotify Premium",
                left,
                middle - 31,
                room,
                34,
                24,
                InkColor,
                2
            );
            Canvas.DrawLabel(
                isConnected
                    ? Translate("Connected in this Windows profile")
                    : Translate("Not connected"),
                left,
                middle + 5,
                room,
                22,
                14,
                MutedColor
            );
            if (!isConnected)
                Widgets.DrawButton(
                    action,
                    _left + _width - buttonWidth,
                    middle - 20,
                    buttonWidth,
                    Window.GuideScreen.OpenWelcome
                );
        });
    }

    private sealed record Service(
        string Name,
        string Purpose,
        string State,
        int StateColor,
        string Action,
        Action Run
    );

    private void DrawServiceSettings()
    {
        var soloist = Window.SoloistScreen;
        bool countsStreams = Window.StreamCountsScreen.IsEnabled;
        string clientId = Spotify.ClientId;
        DrawServices(
            Translate("What makes Aura work"),
            new(
                "Spotify",
                Translate("Your music, your playlists and the controls"),
                Spotify.Connected ? Translate("Connected") + "  ·  " + HideClientId(clientId)
                    : clientId == "" ? Translate("Your Client ID is missing")
                    : Translate("Not connected"),
                Spotify.Connected ? ReadyColor : WaitingColor,
                Spotify.Connected ? Translate("Check") : Translate("Add"),
                Spotify.Connected
                    ? () => RunAndReport(CheckSpotifyAsync)
                    : Window.GuideScreen.OpenWelcome
            ),
            new(
                "Soloist",
                Translate("Spotify's player, which sounds on this PC"),
                !soloist.ReceiverInstalled ? Translate("Not installed")
                    : soloist.ReceiverConfigured ? Translate("Ready")
                    : Translate("Your personal key is missing"),
                soloist.ReceiverConfigured ? ReadyColor : WaitingColor,
                soloist.ReceiverConfigured ? Translate("Manage") : Translate("Add"),
                soloist.Open
            )
        );
        DrawServices(
            Translate("Extras"),
            new(
                "LRCLIB",
                Translate("The lyrics of the songs"),
                Translate("Free, no key needed"),
                ReadyColor,
                Translate("Check"),
                () => RunAndReport(CheckLyricsServiceAsync)
            ),
            new(
                "Spotontrack",
                Translate("How many times each song was played in the world"),
                countsStreams ? Translate("Ready") : Translate("Optional and paid"),
                countsStreams ? ReadyColor : FaintColor,
                countsStreams ? Translate("Manage") : Translate("Add"),
                () => Navigate(Page.StreamCounts)
            )
        );
    }

    /// <summary>Its last letters are enough to recognise it.</summary>
    private static string HideClientId(string clientId) =>
        "••••" + clientId[^Math.Min(4, clientId.Length)..];

    private void DrawServices(string title, params Service[] services)
    {
        const float gap = 10;
        const float height = 158;
        DrawGroupTitle(title);
        float left = _left - CardPadding;
        float width = (_width + 2 * CardPadding - gap) / 2;
        for (int i = 0; i < services.Length; i++)
            DrawService(services[i], new(left + i * (width + gap), _y, width, height));
        _y += height + 14;
    }

    private void DrawService(Service service, RectangleF area)
    {
        const float dot = 8;
        Canvas.FillGlass(area.X, area.Y, area.Width, area.Height, .055f, ControlRadius + 4);
        float x = area.X + CardPadding;
        float width = area.Width - 2 * CardPadding;
        Canvas.DrawLabel(service.Name, x, area.Y + 14, width, 28, 20, InkColor, 2);
        Canvas.DrawParagraph(service.Purpose, x, area.Y + 46, width, 13);
        float buttonWidth = MeasureButton(service.Action);
        float middle = area.Bottom - 16 - ButtonHeight / 2;
        Widgets.DrawButton(
            service.Action,
            x + width - buttonWidth,
            middle - ButtonHeight / 2,
            buttonWidth,
            service.Run,
            false,
            ButtonHeight
        );
        Canvas.FillRoundedRect(x, middle - dot / 2, dot, dot, service.StateColor, dot / 2);
        float room = width - buttonWidth - dot - 20;
        float textHeight = Canvas.MeasureParagraph(service.State, room, 13);
        Canvas.DrawParagraph(
            service.State,
            x + dot + 8,
            middle - textHeight / 2,
            room,
            13,
            InkColor
        );
    }

    private async Task CheckSpotifyAsync()
    {
        await Spotify.SendAsync("me");
        ShowToast(Translate("Spotify is responding."), 3);
    }

    private async Task CheckLyricsServiceAsync()
    {
        try
        {
            await LrclibProvider.CheckAsync();
            ShowToast(Translate("LRCLIB is responding."), 3);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            ShowToast(new Toast(Translate("LRCLIB isn't responding right now."), IsError: true));
        }
    }

    private void DrawDataSettings()
    {
        DrawGroup(
            Translate("With Windows"),
            CreateSwitchRow(
                Translate("Open with Windows"),
                Translate("Aura starts when you sign in"),
                _startsWithWindows,
                ChangeWindowsStartup
            ),
            CreateSwitchRow(
                Translate("Keep playing when closed"),
                Translate("With music on Aura PC, the window goes next to the clock"),
                Settings.KeepsPlayingOnClose,
                value => Settings.KeepsPlayingOnClose = value
            )
        );
        DrawGroup(
            Translate("What Aura keeps"),
            CreateCoversRow(),
            !Spotify.Connected
                ? null
                : CreateConfirmedRow(
                    Translate("What the DJ learned"),
                    Translate("Skips, plays and related artists, encrypted on this PC"),
                    Translate("Forget"),
                    () =>
                    {
                        Dj.Forget();
                        ShowToast(Translate("The DJ starts from scratch."), 3);
                    }
                ),
            CreateLinkRow(
                Translate("Everything that Aura keeps"),
                Translate("And what it sends, to whom and why"),
                DocumentsAddress + "PRIVACY.md"
            )
        );
    }

    private Row CreateCoversRow()
    {
        const float barHeight = 6;
        const float height = 104;
        string action = Translate("Clear");
        float buttonWidth = MeasureButton(action);
        float megabytes = CoverBytes / 1e6f;
        string used = string.Format(
            Translate("{0} of {1} MB. They are renewed every seven days."),
            megabytes.ToString("0.0", CurrentCulture),
            MaxCoverMegabytes
        );
        return new(height, y =>
        {
            float room = _width - buttonWidth - CardPadding;
            Canvas.DrawLabel(Translate("Saved covers"), _left, y + 12, room, 23, 16, InkColor, 1);
            Canvas.DrawLabel(used, _left, y + 36, room, 20, 13, MutedColor);
            Widgets.DrawButton(
                action,
                _left + _width - buttonWidth,
                y + 17,
                buttonWidth,
                ClearCoverCache,
                false,
                ButtonHeight
            );
            float part = Math.Clamp(megabytes / MaxCoverMegabytes, 0, 1);
            float filled = _width * Widgets.GlideTo("covers", part);
            float top = y + 74;
            Canvas.FillGlass(_left, top, _width, barHeight, .14f, barHeight / 2);
            if (filled < barHeight)
                return;
            using var brush = CreateHaloBrush(new(_left, top, _width, barHeight));
            using var bar = CreateRoundedRect(_left, top, filled, barHeight, barHeight / 2);
            Canvas.Graphics.FillPath(brush, bar);
        });
    }

    private void ChangeWindowsStartup(bool enabled)
    {
        if (IsTestMode)
            return;
        WindowsStartup.Set(enabled);
        _startsWithWindows = WindowsStartup.IsEnabled;
    }

    private void ClearCoverCache()
    {
        if (IsTestMode)
            return;
        CoverCache.Clear();
        ReadSettingsState();
        ShowToast(Translate("Covers cleared. They download again when you see them."), 3);
    }
}
