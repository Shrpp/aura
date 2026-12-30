namespace Aura;

internal sealed partial class MainWindow
{
    private const float SettingRowHeight = 66;
    private const int ConfirmMs = 4000;
    private const int LyricsOffsetStepMs = 100;
    private const int MaxLyricsOffsetMs = 3000;
    private const string StreamCountsService = "spotontrack";

    private AppSettings _settings = new();
    private SettingsSection _settingsSection;
    private string _confirmingSetting = "";
    private long _confirmUntil;
    private bool _startsWithWindows;
    private string _coverCacheSize = "";
    private float _settingY;

    private enum SettingsSection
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

    private static string GetSectionName(SettingsSection section) =>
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

    private void LoadSettings()
    {
        _settings = _isTestMode
            ? new() { Language = "en" }
            : AppSettings.Load(AppSettings.DefaultFile);
        ApplySettings();
    }

    private void ChangeSetting(Action change)
    {
        change();
        ApplySettings();
        if (_isTestMode)
            return;
        try
        {
            _settings.Save(AppSettings.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast(Translate("Windows didn't allow saving the settings."));
        }
    }

    private void ApplySettings()
    {
        SetLanguage(_settings.Language);
        ApplyTheme();
        ReadMotionPreference();
        ApplyInterfaceSize();
        ApplyGlobalShortcuts();
        Invalidate();
    }

    private void OpenSettings(SettingsSection section)
    {
        if (_settingsSection != section)
            StartCrossfade();
        _settingsSection = section;
        _confirmingSetting = "";
        _scroll = 0;
        SnapScroll();
        if (!_isTestMode)
            ReadSettingsState();
        Invalidate();
    }

    /// <summary>Reads files and the registry here because painting must never wait for them.</summary>
    private void ReadSettingsState()
    {
        ReadReceiverState();
        FindEqualizer();
        _startsWithWindows = WindowsStartup.IsEnabled;
        long bytes = Directory.Exists(CoverCache.Folder)
            ? new DirectoryInfo(CoverCache.Folder).EnumerateFiles().Sum(file => file.Length)
            : 0;
        _coverCacheSize = (bytes / 1e6).ToString("0.0", CurrentCulture) + " MB";
    }

    private void DrawSettingsPage()
    {
        float navigationWidth = Math.Clamp(_contentWidth * .23f, 176, 250);
        float left = _contentLeft + navigationWidth + 24 + SettingCardPadding;
        float width = Math.Min(_contentRight - left - SettingCardPadding, 760);
        DrawSettingsNavigation(navigationWidth);
        // The height is known once the rows are drawn, so each frame uses the one before.
        float y = BeginScroll(_settingY + 40);
        DrawLabel(
            GetSectionName(_settingsSection),
            left - SettingCardPadding,
            y + 18,
            width,
            52,
            38,
            InkColor,
            2
        );
        _settingY = y + 90;
        DrawSettings(left, width);
        _settingY -= y;
        EndScroll();
    }

    private void DrawSettingsNavigation(float width)
    {
        float y = TopBarHeight + 26;
        foreach (var section in Enum.GetValues<SettingsSection>())
        {
            bool isSelected = section == _settingsSection;
            bool isHovered = AddHitArea(_contentLeft - 12, y, width, 38, () =>
                OpenSettings(section)
            );
            float light = isSelected ? .12f : .06f * GetHoverAmount(isHovered);
            FillGlass(_contentLeft - 12, y, width, 38, light, ControlRadius);
            int color = isSelected
                ? InkColor
                : BlendRgb(Shade(0x8f8f8f), InkColor, GetHoverAmount(isHovered));
            DrawLabel(GetSectionName(section), _contentLeft, y, width, 38, 18, color, 1);
            y += 40;
        }
    }

    private void DrawSettings(float x, float width)
    {
        switch (_settingsSection)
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
            _spotify.Connected
                ? Translate("Connected in this Windows profile")
                : Translate("Not connected"),
            _spotify.Connected ? "" : Translate("Connect"),
            OpenWelcome
        );
        if (!_spotify.Connected)
            return;
        bool isComplete = _spotify.MissingPermissions.Length == 0;
        DrawActionSetting(
            x,
            width,
            Translate("Permissions"),
            isComplete
                ? Translate("Aura has all the ones it uses")
                : Translate("Some are missing for Home and your collection"),
            isComplete ? Translate("View") : Translate("Review"),
            OpenWelcome
        );
        DrawConfirmedSetting(
            x,
            width,
            Translate("Sign out"),
            Translate("Deletes the session, last position and what the DJ learned from this PC"),
            Translate("Sign out"),
            SignOut
        );
    }

    private void DrawPlaybackSettings(float x, float width)
    {
        DrawActionSetting(
            x,
            width,
            Translate("Output"),
            Translate("Where the music plays"),
            OutputLabel,
            () => Navigate(Page.Devices)
        );
        DrawActionSetting(
            x,
            width,
            Translate("Audio on this PC"),
            _receiverRunning ? Translate("Soloist is running") : Translate("Soloist is stopped"),
            Translate("Set up"),
            OpenLocalAudio
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Continue with recommendations"),
            Translate("After a song from Search or an artist, on Aura PC"),
            _settings.ContinuesWithRecommendations,
            value => _settings.ContinuesWithRecommendations = value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Keep playing when closed"),
            Translate("With music on Aura PC, the window goes next to the clock"),
            _settings.KeepsPlayingOnClose,
            value => _settings.KeepsPlayingOnClose = value
        );
        DrawChoiceSetting(
            x,
            width,
            Translate("Fade between songs"),
            [(Translate("Off"), 0), ("2 s", 2), ("4 s", 4), ("6 s", 6), ("8 s", 8)],
            _settings.FadeSeconds,
            value => _settings.FadeSeconds = value
        );
        if (_settings.FadeSeconds > 0)
            DrawSwitchSetting(
                x,
                width,
                Translate("Fade in albums too"),
                Translate("Turn it off to hear continuous albums without gaps"),
                _settings.FadesAlbums,
                value => _settings.FadesAlbums = value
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
                (Translate("End of song"), SleepAfterTrack),
            ],
            _sleepMinutes,
            SetSleepTimer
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
            (int)_settings.Theme,
            value => _settings.Theme = (Theme)value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Cover light"),
            Translate("The background takes the colours of what is playing"),
            _settings.UsesCoverLight,
            value => _settings.UsesCoverLight = value
        );
        DrawChoiceSetting(
            x,
            width,
            Translate("Light intensity"),
            [(Translate("Soft"), 60), (Translate("Medium"), 100), (Translate("Strong"), 135)],
            _settings.LightPercent,
            value => _settings.LightPercent = value
        );
        DrawChoiceSetting(
            x,
            width,
            Translate("Interface size"),
            [("90 %", 90), ("100 %", 100), ("110 %", 110), ("125 %", 125)],
            _settings.InterfacePercent,
            value => _settings.InterfacePercent = value
        );
        DrawSwitchSetting(
            x,
            width,
            Translate("Animations"),
            Translate("Windows can also turn them off for every app"),
            _settings.UsesAnimations,
            value => _settings.UsesAnimations = value
        );
    }

    private void DrawLyricsSettings(float x, float width)
    {
        DrawSwitchSetting(
            x,
            width,
            Translate("Accept other editions"),
            Translate("Uses the lyrics of another edition of the same length"),
            _settings.AcceptsOtherLyricVersions,
            value => _settings.AcceptsOtherLyricVersions = value
        );
        BeginSetting(
            x,
            width,
            Translate("Timing adjustment"),
            Translate("Press the time to return to normal"),
            250
        );
        float y = _settingY - SettingRowHeight / 2 - 17;
        float right = x + width;
        DrawButton("−", right - 236, y, 38, () => ShiftLyrics(-LyricsOffsetStepMs), false, 34);
        string offset = GetLyricsOffsetText();
        AddHitArea(right - 198, y, 160, 34, () => ShiftLyrics(-_settings.LyricsOffsetMs));
        DrawLabel(offset, right - 198, y, 160, 34, 14, InkColor, 1, 1);
        DrawButton("+", right - 38, y, 38, () => ShiftLyrics(LyricsOffsetStepMs), false, 34);
    }

    /// <summary>Says it in words, because a sign alone does not tell which way the lyrics move.</summary>
    private string GetLyricsOffsetText()
    {
        int offset = _settings.LyricsOffsetMs;
        if (offset == 0)
            return Translate("On time");
        string seconds = (Math.Abs(offset) / 1000f).ToString("0.0", CurrentCulture);
        return string.Format(
            offset > 0 ? Translate("{0} s later") : Translate("{0} s earlier"),
            seconds
        );
    }

    private void ShiftLyrics(int change)
    {
        int offset = _settings.LyricsOffsetMs + change;
        ChangeSetting(() =>
            _settings.LyricsOffsetMs = Math.Clamp(offset, -MaxLyricsOffsetMs, MaxLyricsOffsetMs)
        );
    }

    private void DrawKeyboardSettings(float x, float width)
    {
        const float rowHeight = 44;
        const float keysWidth = 180;
        DrawSwitchSetting(
            x,
            width,
            Translate("Shortcuts across Windows"),
            Translate("Ctrl Alt A shows or hides Aura. Ctrl Alt L saves to Liked Songs"),
            _settings.UsesGlobalShortcuts,
            value => _settings.UsesGlobalShortcuts = value
        );
        (string Action, string Combination)[] shortcuts =
        [
            (Translate("Play or pause"), Translate("Space")),
            (Translate("Previous or next"), "Ctrl ←  /  Ctrl →"),
            (Translate("Search"), "Ctrl K"),
            (Translate("Queue"), "Ctrl Q"),
            (Translate("Lyrics"), "Ctrl L"),
            (Translate("Go to the current song"), "Ctrl J"),
            (Translate("Mini player"), "Ctrl M"),
            (Translate("Volume"), "Ctrl ↑  /  Ctrl ↓"),
            (Translate("Back or close"), "Esc  /  Alt ←"),
        ];
        foreach (var (action, combination) in shortcuts)
        {
            DrawSettingCard(x, width, rowHeight);
            DrawLabel(action, x, _settingY, width - keysWidth, rowHeight, 15, InkColor);
            DrawLabel(
                combination,
                x + width - keysWidth,
                _settingY,
                keysWidth,
                rowHeight,
                14,
                MutedColor,
                0,
                2
            );
            _settingY += rowHeight;
        }
    }

    private void DrawServiceSettings(float x, float width)
    {
        string clientId = _spotify.ClientId;
        DrawActionSetting(
            x,
            width,
            "Spotify · Client ID",
            clientId == ""
                ? Translate("The identifier of your personal app")
                : "••••••••" + clientId[^Math.Min(4, clientId.Length)..],
            _spotify.Connected ? Translate("Check") : Translate("Add"),
            _spotify.Connected ? () => RunAndReport(CheckSpotifyAsync) : OpenWelcome
        );
        DrawActionSetting(
            x,
            width,
            "Soloist · Aura PC",
            !_receiverInstalled ? Translate("Not installed")
                : _receiverConfigured ? Translate("Key stored by Soloist on this PC")
                : Translate("Your personal key is missing"),
            _receiverConfigured ? Translate("Manage") : Translate("Add"),
            OpenLocalAudio
        );
        DrawActionSetting(
            x,
            width,
            "Spotontrack",
            StreamCountsEnabled
                ? Translate("Key stored and encrypted on this PC")
                : Translate("Global play counts. Optional and paid"),
            StreamCountsEnabled ? Translate("Manage") : Translate("Add"),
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
        await _spotify.SendAsync("me");
        ShowToast(Translate("Spotify is responding."), 3);
    }

    private async Task CheckLyricsServiceAsync()
    {
        try
        {
            await LyricsClient.CheckAsync();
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
            bool isSelected = _settings.Language == code;
            bool isHovered = AddHitArea(x, _settingY, width, rowHeight, () =>
                ChangeSetting(() => _settings.Language = code)
            );
            DrawSettingCard(x, width, rowHeight, GetHoverAmount(isHovered));
            DrawLabel(name, x, _settingY, width - 60, rowHeight, 17, InkColor, isSelected ? 1 : 0);
            if (isSelected)
                DrawIcon(Icons.CheckMark, x + width - 16, _settingY + rowHeight / 2, 15);
            _settingY += rowHeight;
        }
    }

    private void DrawDataSettings(float x, float width)
    {
        DrawActionSetting(
            x,
            width,
            Translate("Saved covers"),
            Translate("Up to 24 MB for seven days") + "   ·   " + _coverCacheSize,
            Translate("Clear"),
            ClearCoverCache
        );
        if (_spotify.Connected)
            DrawConfirmedSetting(
                x,
                width,
                Translate("What the DJ learned"),
                Translate("Skips, plays and related artists, encrypted on this PC"),
                Translate("Forget"),
                () =>
                {
                    ForgetDj();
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
            _settingY - SettingRowHeight / 2,
            _startsWithWindows,
            ChangeWindowsStartup
        );
        DrawActionSetting(
            x,
            width,
            Translate("Report a problem"),
            Translate("Tell the author of Aura what went wrong"),
            Translate("Report"),
            OpenReport
        );
        DrawActionSetting(
            x,
            width,
            "Aura " + Application.ProductVersion.Split('+')[0],
            Translate("Windows x64, with a Blood engine"),
            "",
            null
        );
    }

    private void ChangeWindowsStartup(bool enabled)
    {
        if (_isTestMode)
            return;
        WindowsStartup.Set(enabled);
        _startsWithWindows = WindowsStartup.IsEnabled;
    }

    private void ClearCoverCache()
    {
        if (_isTestMode)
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
            DrawLabel(title, x, _settingY, textWidth, SettingRowHeight, 16, InkColor, 1);
        else
        {
            DrawLabel(title, x, _settingY + 11, textWidth, 23, 16, InkColor, 1);
            DrawLabel(detail, x, _settingY + 35, textWidth, 20, 13, MutedColor);
        }
        _settingY += SettingRowHeight;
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
        float buttonWidth = action == "" ? 0 : MeasureText(action, 14, 1) + 32;
        BeginSetting(x, width, title, detail, buttonWidth);
        if (action != "")
            DrawButton(
                action,
                x + width - buttonWidth,
                _settingY - SettingRowHeight / 2 - 18,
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
        bool isConfirming = _confirmingSetting == title && NowMs < _confirmUntil;
        DrawActionSetting(
            x,
            width,
            title,
            detail,
            isConfirming ? Translate("Press again") : action,
            () => ConfirmSetting(title, run)
        );
    }

    private void ConfirmSetting(string title, Action run)
    {
        if (_confirmingSetting == title && NowMs < _confirmUntil)
        {
            _confirmingSetting = "";
            run();
            return;
        }
        _confirmingSetting = title;
        _confirmUntil = NowMs + ConfirmMs;
        Invalidate();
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
        DrawSwitch(x + width - 40, _settingY - SettingRowHeight / 2, isOn, value =>
            ChangeSetting(() => change(value))
        );
    }

    private void DrawSwitch(float x, float middle, bool isOn, Action<bool> change)
    {
        bool isHovered = AddHitArea(x - 6, middle - 17, 52, 34, () => change(!isOn));
        FillRoundedRect(x, middle - 11, 40, 22, isOn ? InkColor : Shade(0x7a7a7a), 11);
        if (!isOn)
        {
            int inside = BlendRgb(BackgroundColor, Shade(0x2a2a2a), GetHoverAmount(isHovered));
            FillRoundedRect(x + 1.5f, middle - 9.5f, 37, 19, inside, 9.5f);
        }
        float knobX = isOn ? x + 21 : x + 4;
        FillRoundedRect(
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
        float total = choices.Sum(choice => MeasureText(choice.Name, 14, 1) + gap) - gap;
        BeginSetting(x, width, title, "", total);
        float left = x + width - total;
        foreach (var (name, value) in choices)
            left = DrawTab(
                name,
                left,
                _settingY - SettingRowHeight / 2 - 17,
                selected == value,
                () => ChangeSetting(() => change(value)),
                14,
                gap
            );
    }
}
