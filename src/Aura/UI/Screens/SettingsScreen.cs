namespace Aura;

/// <summary>The settings, in sections.</summary>
internal sealed partial class SettingsScreen(MainWindow window) : AppScreen(window)
{
    private const float SettingRowHeight = 66;
    private const int LyricsOffsetStepMs = 100;
    private const int MaxLyricsOffsetMs = 3000;
    internal SettingsSection Section { get; set; }
    private bool _startsWithWindows;
    private string _coverCacheSize = "";
    internal float SettingY { get; set; }

    /// <summary>No section has more than one action that asks first.</summary>
    internal StepButton ConfirmButton { get; } = new(window, isPrimary: false);
    internal const float SettingCardPadding = 18;

    internal enum SettingsSection
    {
        Account,
        Playback,
        Equalizer,
        Appearance,
        Lyrics,
        Keyboard,
        Services,
        Language,
        Data,
    }

    internal static string GetSectionName(SettingsSection section) =>
        section switch
        {
            SettingsSection.Account => Translate("Account"),
            SettingsSection.Playback => Translate("Playback"),
            SettingsSection.Equalizer => Translate("Equalizer"),
            SettingsSection.Appearance => Translate("Appearance"),
            SettingsSection.Lyrics => Translate("Lyrics"),
            SettingsSection.Keyboard => Translate("Keyboard"),
            SettingsSection.Services => Translate("Keys and services"),
            SettingsSection.Language => Translate("Language"),
            _ => Translate("Data and version"),
        };

    internal void Open(SettingsSection section)
    {
        if (Section != section)
            Window.StartCrossfade();
        Section = section;
        ConfirmButton.Reset();
        Window.ScrollTarget = 0;
        Window.SnapScroll();
        if (!IsTestMode)
            ReadSettingsState();
        Invalidate();
    }

    /// <summary>
    /// Reads files and the registry here because painting must never wait for them.
    /// </summary>
    private void ReadSettingsState()
    {
        Window.SoloistScreen.ReadReceiverState();
        FindEqualizer();
        _startsWithWindows = WindowsStartup.IsEnabled;
        long bytes = Directory.Exists(CoverCache.Folder)
            ? new DirectoryInfo(CoverCache.Folder).EnumerateFiles().Sum(file => file.Length)
            : 0;
        _coverCacheSize = (bytes / 1e6).ToString("0.0", CurrentCulture) + " MB";
    }

    internal void Draw()
    {
        float navigationWidth = Math.Clamp(ContentWidth * .23f, 176, 250);
        float left = ContentLeft + navigationWidth + 24 + SettingCardPadding;
        float width = Math.Min(ContentRight - left - SettingCardPadding, 760);
        DrawSettingsNavigation(navigationWidth);
        // The height is known once the rows are drawn, so each frame uses the one before.
        float y = Window.BeginScroll(SettingY + 40);
        Canvas.DrawLabel(
            GetSectionName(Section),
            left - SettingCardPadding,
            y + 18,
            width,
            52,
            38,
            InkColor,
            2
        );
        SettingY = y + 90;
        DrawSettings(left, width);
        SettingY -= y;
        Window.EndScroll();
    }

    private void DrawSettingsNavigation(float width)
    {
        float y = MainWindow.TopBarHeight + 26;
        foreach (SettingsSection section in Enum.GetValues<SettingsSection>())
        {
            bool isSelected = section == Section;
            bool isHovered = Widgets.AddHitArea(ContentLeft - 12, y, width, 38, () =>
                Open(section)
            );
            float light = isSelected ? .12f : .06f * Widgets.GetHoverAmount(isHovered);
            Canvas.FillGlass(ContentLeft - 12, y, width, 38, light, ControlRadius);
            int color = isSelected
                ? InkColor
                : BlendRgb(Shade(0x8f8f8f), InkColor, Widgets.GetHoverAmount(isHovered));
            Canvas.DrawLabel(GetSectionName(section), ContentLeft, y, width, 38, 18, color, 1);
            y += 40;
        }
    }

    private void DrawSettings(float x, float width)
    {
        switch (Section)
        {
            case SettingsSection.Account:
                DrawAccountSettings(x, width);
                break;
            case SettingsSection.Playback:
                DrawPlaybackSettings(x, width);
                break;
            case SettingsSection.Equalizer:
                DrawEqualizerSettings(x, width);
                break;
            case SettingsSection.Appearance:
                DrawAppearanceSettings(x, width);
                break;
            case SettingsSection.Lyrics:
                DrawLyricsSettings(x, width);
                break;
            case SettingsSection.Keyboard:
                DrawKeyboardSettings(x, width);
                break;
            case SettingsSection.Services:
                DrawServiceSettings(x, width);
                break;
            case SettingsSection.Language:
                DrawLanguageSettings(x, width);
                break;
            case SettingsSection.Data:
                DrawDataSettings(x, width);
                break;
        }
    }

    private void DrawAccountSettings(float x, float width)
    {
        DrawActionSetting(
            x,
            width,
            "Spotify Premium",
            Spotify.Connected
                ? Translate("Connected in this Windows profile")
                : Translate("Not connected"),
            Spotify.Connected ? "" : Translate("Connect"),
            Window.GuideScreen.OpenWelcome
        );
        if (!Spotify.Connected)
            return;
        bool isComplete = Spotify.MissingPermissions.Length == 0;
        DrawActionSetting(
            x,
            width,
            Translate("Permissions"),
            isComplete
                ? Translate("Aura has all the ones it uses")
                : Translate("Some are missing for Home and your collection"),
            isComplete ? Translate("View") : Translate("Review"),
            Window.GuideScreen.OpenWelcome
        );
        DrawConfirmedSetting(
            x,
            width,
            Translate("Sign out"),
            Translate("Deletes the session, last position and what the DJ learned from this PC"),
            Translate("Sign out"),
            Window.SignOut
        );
    }

    private void DrawPlaybackSettings(float x, float width)
    {
        DrawActionSetting(
            x,
            width,
            Translate("Output"),
            Translate("Where the music plays"),
            Window.DevicesScreen.OutputLabel,
            () => Navigate(Page.Devices)
        );
        DrawActionSetting(
            x,
            width,
            Translate("Audio on this PC"),
            Output.ReceiverRunning
                ? Translate("Soloist is running")
                : Translate("Soloist is stopped"),
            Translate("Set up"),
            Window.SoloistScreen.Open
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Continue with recommendations"),
            Translate("After a song from Search or an artist, on Aura PC"),
            Settings.ContinuesWithRecommendations,
            value => Settings.ContinuesWithRecommendations = value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Keep playing when closed"),
            Translate("With music on Aura PC, the window goes next to the clock"),
            Settings.KeepsPlayingOnClose,
            value => Settings.KeepsPlayingOnClose = value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Pause without headphones"),
            Translate("When they are unplugged or turn off, on Aura PC"),
            Settings.PausesOnUnplug,
            value => Settings.PausesOnUnplug = value
        );
        if (Settings.PausesOnUnplug)
            DrawSwitchSetting(
                x,
                width,
                Translate("Continue when they return"),
                Translate("Only what Aura paused, in the next 30 minutes"),
                Settings.ResumesOnReconnect,
                value => Settings.ResumesOnReconnect = value
            );
        DrawChoiceSetting(
            x,
            width,
            Translate("Fade between songs"),
            [(Translate("Off"), 0), ("2 s", 2), ("4 s", 4), ("6 s", 6), ("8 s", 8)],
            Settings.FadeSeconds,
            value => Settings.FadeSeconds = value
        );
        if (Settings.FadeSeconds > 0)
            DrawSwitchSetting(
                x,
                width,
                Translate("Fade in albums too"),
                Translate("Turn it off to hear continuous albums without gaps"),
                Settings.FadesAlbums,
                value => Settings.FadesAlbums = value
            );
        DrawChoiceSetting(
            x,
            width,
            Translate("Turn music off after"),
            [
                (Translate("Never"), 0),
                ("15 min", 15),
                ("30 min", 30),
                ("60 min", 60),
                (Translate("End of song"), Player.SleepAfterTrack),
            ],
            Player.SleepMinutes,
            Player.SetSleepTimer
        );
    }

    private void DrawAppearanceSettings(float x, float width)
    {
        DrawChoiceSetting(
            x,
            width,
            Translate("Theme"),
            [
                (Translate("Dark"), (int)Theme.Dark),
                (Translate("Light"), (int)Theme.Light),
                (Translate("Same as Windows"), (int)Theme.System),
            ],
            (int)Settings.Theme,
            value => Settings.Theme = (Theme)value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Cover light"),
            Translate("The background takes the colours of what is playing"),
            Settings.UsesCoverLight,
            value => Settings.UsesCoverLight = value
        );
        DrawChoiceSetting(
            x,
            width,
            Translate("Light intensity"),
            [(Translate("Soft"), 60), (Translate("Medium"), 100), (Translate("Strong"), 135)],
            Settings.LightPercent,
            value => Settings.LightPercent = value
        );
        DrawChoiceSetting(
            x,
            width,
            Translate("DJ button"),
            [(Translate("Colours of the cover"), 0), (Translate("Photo of the cover"), 1)],
            Settings.ShowsCoverOnDj ? 1 : 0,
            value => Settings.ShowsCoverOnDj = value == 1
        );
        DrawChoiceSetting(
            x,
            width,
            Translate("Interface size"),
            [("90 %", 90), ("100 %", 100), ("110 %", 110), ("125 %", 125)],
            Settings.InterfacePercent,
            value => Settings.InterfacePercent = value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Animations"),
            Translate("Windows can also turn them off for every app"),
            Settings.UsesAnimations,
            value => Settings.UsesAnimations = value
        );
    }

    private void DrawLyricsSettings(float x, float width)
    {
        DrawSwitchSetting(
            x,
            width,
            Translate("Accept other editions"),
            Translate("Uses the lyrics of another edition of the same length"),
            Settings.AcceptsOtherLyricVersions,
            value => Settings.AcceptsOtherLyricVersions = value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Lyrics in the mini player"),
            Translate("Shows the line that is sung until the pointer comes in"),
            Settings.ShowsMiniLyrics,
            value => Settings.ShowsMiniLyrics = value
        );
        BeginSetting(
            x,
            width,
            Translate("Timing adjustment"),
            Translate("Press the time to return to normal"),
            250
        );
        float y = SettingY - SettingRowHeight / 2 - 17;
        float right = x + width;
        Widgets.DrawButton(
            "−",
            right - 236,
            y,
            38,
            () => ShiftLyrics(-LyricsOffsetStepMs),
            false,
            34
        );
        string offset = GetLyricsOffsetText();
        Widgets.AddHitArea(right - 198, y, 160, 34, () => ShiftLyrics(-Settings.LyricsOffsetMs));
        Canvas.DrawLabel(offset, right - 198, y, 160, 34, 14, InkColor, 1, 1);
        Widgets.DrawButton(
            "+",
            right - 38,
            y,
            38,
            () => ShiftLyrics(LyricsOffsetStepMs),
            false,
            34
        );
    }

    /// <summary>
    /// Says it in words, because a sign alone does not tell which way the lyrics move.
    /// </summary>
    internal string GetLyricsOffsetText()
    {
        int offset = Settings.LyricsOffsetMs;
        if (offset == 0)
            return Translate("On time");
        string seconds = (Math.Abs(offset) / 1000f).ToString("0.0", CurrentCulture);
        return string.Format(
            offset > 0 ? Translate("{0} s later") : Translate("{0} s earlier"),
            seconds
        );
    }

    internal void ShiftLyrics(int change)
    {
        int offset = Settings.LyricsOffsetMs + change;
        Window.ChangeSetting(() =>
            Settings.LyricsOffsetMs = Math.Clamp(offset, -MaxLyricsOffsetMs, MaxLyricsOffsetMs)
        );
    }

    private void DrawServiceSettings(float x, float width)
    {
        string clientId = Spotify.ClientId;
        DrawActionSetting(
            x,
            width,
            "Spotify · Client ID",
            clientId == ""
                ? Translate("The identifier of your personal app")
                : "••••••••" + clientId[^Math.Min(4, clientId.Length)..],
            Spotify.Connected ? Translate("Check") : Translate("Add"),
            Spotify.Connected
                ? () => RunAndReport(CheckSpotifyAsync)
                : Window.GuideScreen.OpenWelcome
        );
        DrawActionSetting(
            x,
            width,
            "Soloist · Aura PC",
            !Window.SoloistScreen.ReceiverInstalled ? Translate("Not installed")
                : Window.SoloistScreen.ReceiverConfigured
                    ? Translate("Key stored by Soloist on this PC")
                : Translate("Your personal key is missing"),
            Window.SoloistScreen.ReceiverConfigured ? Translate("Manage") : Translate("Add"),
            Window.SoloistScreen.Open
        );
        DrawActionSetting(
            x,
            width,
            "Spotontrack",
            Window.StreamCountsScreen.IsEnabled
                ? Translate("Key stored and encrypted on this PC")
                : Translate("Global play counts. Optional and paid"),
            Window.StreamCountsScreen.IsEnabled ? Translate("Manage") : Translate("Add"),
            () => Navigate(Page.StreamCounts)
        );
        DrawActionSetting(
            x,
            width,
            "LRCLIB",
            Translate("Lyrics. Free, no key needed"),
            Translate("Check"),
            () => RunAndReport(CheckLyricsServiceAsync)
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

    private void DrawLanguageSettings(float x, float width)
    {
        const float rowHeight = 54;
        (string Name, string Code)[] languages =
        [
            (Translate("Same as Windows"), AppSettings.SystemLanguage),
            .. Languages,
        ];
        foreach (var (name, code) in languages)
        {
            bool isSelected = Settings.Language == code;
            bool isHovered = Widgets.AddHitArea(x, SettingY, width, rowHeight, () =>
                Window.ChangeSetting(() => Settings.Language = code)
            );
            DrawSettingCard(x, width, rowHeight, Widgets.GetHoverAmount(isHovered));
            Canvas.DrawLabel(
                name,
                x,
                SettingY,
                width - 60,
                rowHeight,
                17,
                InkColor,
                isSelected ? 1 : 0
            );
            if (isSelected)
                Canvas.DrawIcon(Icons.CheckMark, x + width - 16, SettingY + rowHeight / 2, 15);
            SettingY += rowHeight;
        }
    }

    private void DrawDataSettings(float x, float width)
    {
        Window.Updates.DrawCard(x, width);
        DrawActionSetting(
            x,
            width,
            Translate("Saved covers"),
            Translate("Up to 24 MB for seven days") + "   ·   " + _coverCacheSize,
            Translate("Clear"),
            ClearCoverCache
        );
        if (Spotify.Connected)
            DrawConfirmedSetting(
                x,
                width,
                Translate("What the DJ learned"),
                Translate("Skips, plays and related artists, encrypted on this PC"),
                Translate("Forget"),
                () =>
                {
                    Dj.Forget();
                    ShowToast(Translate("The DJ starts from scratch."), 3);
                }
            );
        BeginSetting(
            x,
            width,
            Translate("Open with Windows"),
            Translate("Aura starts when you sign in"),
            60
        );
        DrawSwitch(
            x + width - 40,
            SettingY - SettingRowHeight / 2,
            _startsWithWindows,
            ChangeWindowsStartup
        );
        DrawActionSetting(
            x,
            width,
            Translate("Report a problem"),
            Translate("Tell the author of Aura what went wrong"),
            Translate("Report"),
            Window.ReportScreen.Open
        );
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

    /// <summary>Draws the texts of a row and moves on to the next one.</summary>
    private void BeginSetting(float x, float width, string title, string detail, float controlWidth)
    {
        DrawSettingCard(x, width, SettingRowHeight);
        float textWidth = width - controlWidth - 12;
        if (detail == "")
            Canvas.DrawLabel(title, x, SettingY, textWidth, SettingRowHeight, 16, InkColor, 1);
        else
        {
            Canvas.DrawLabel(title, x, SettingY + 11, textWidth, 23, 16, InkColor, 1);
            Canvas.DrawLabel(detail, x, SettingY + 35, textWidth, 20, 13, MutedColor);
        }
        SettingY += SettingRowHeight;
    }

    private void DrawActionSetting(
        float x,
        float width,
        string title,
        string detail,
        string action,
        Action run
    )
    {
        float buttonWidth = action == "" ? 0 : Canvas.MeasureText(action, 14, 1) + 32;
        BeginSetting(x, width, title, detail, buttonWidth);
        if (action != "")
            Widgets.DrawButton(
                action,
                x + width - buttonWidth,
                SettingY - SettingRowHeight / 2 - 18,
                buttonWidth,
                run,
                false,
                36
            );
    }

    /// <summary>Asks for a second press before doing something that cannot be undone.</summary>
    private void DrawConfirmedSetting(
        float x,
        float width,
        string title,
        string detail,
        string action,
        Action run
    )
    {
        const float padding = 32;
        BeginSetting(x, width, title, detail, ConfirmButton.GetWidth(action, padding));
        ConfirmButton.Draw(
            action,
            x + width,
            SettingY - SettingRowHeight / 2 - 18,
            36,
            padding,
            () => PressConfirmed(run)
        );
    }

    internal void PressConfirmed(Action run)
    {
        if (!ConfirmButton.Confirm())
            return;
        run();
        ConfirmButton.Change(StepLook.Done);
    }

    private void DrawSwitchSetting(
        float x,
        float width,
        string title,
        string detail,
        bool isOn,
        Action<bool> change
    )
    {
        BeginSetting(x, width, title, detail, 60);
        DrawSwitch(x + width - 40, SettingY - SettingRowHeight / 2, isOn, value =>
            Window.ChangeSetting(() => change(value))
        );
    }

    private void DrawSwitch(float x, float middle, bool isOn, Action<bool> change)
    {
        bool isHovered = Widgets.AddHitArea(x - 6, middle - 17, 52, 34, () => change(!isOn));
        Canvas.FillRoundedRect(x, middle - 11, 40, 22, isOn ? InkColor : Shade(0x7a7a7a), 11);
        if (!isOn)
        {
            int inside = BlendRgb(
                BackgroundColor,
                Shade(0x2a2a2a),
                Widgets.GetHoverAmount(isHovered)
            );
            Canvas.FillRoundedRect(x + 1.5f, middle - 9.5f, 37, 19, inside, 9.5f);
        }
        float knobX = isOn ? x + 21 : x + 4;
        Canvas.FillRoundedRect(
            knobX,
            middle - 7.5f,
            15,
            15,
            isOn ? BackgroundColor : Shade(0xc0c0c0),
            7.5f
        );
    }

    private void DrawChoiceSetting(
        float x,
        float width,
        string title,
        (string Name, int Value)[] choices,
        int selected,
        Action<int> change
    )
    {
        const float gap = 20;
        float total = choices.Sum(choice => Canvas.MeasureText(choice.Name, 14, 1) + gap) - gap;
        BeginSetting(x, width, title, "", total);
        float left = x + width - total;
        foreach (var (name, value) in choices)
            left = Widgets.DrawTab(
                name,
                left,
                SettingY - SettingRowHeight / 2 - 17,
                selected == value,
                () => Window.ChangeSetting(() => change(value)),
                14,
                gap
            );
    }

    /// <summary>One option of Settings, on a surface of its own.</summary>
    private void DrawSettingCard(float x, float width, float height, float hover = 0) =>
        Canvas.FillGlass(
            x - SettingCardPadding,
            SettingY + 3,
            width + 2 * SettingCardPadding,
            height - 6,
            .055f + .05f * hover,
            ControlRadius + 2
        );
}
