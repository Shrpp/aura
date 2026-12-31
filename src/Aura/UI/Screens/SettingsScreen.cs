namespace Aura;

/// <summary>The settings, in sections. Each file draws the ones of one kind.</summary>
internal sealed partial class SettingsScreen(MainWindow window) : AppScreen(window)
{
    internal const float CardPadding = 18;
    private const string DocumentsAddress = "https://github.com/Shrpp/aura/blob/main/";
    private const string RepositoryAddress = "https://github.com/Shrpp/aura";

    internal SettingsSection Section { get; set; }

    /// <summary>Where the next part goes. Between frames, the height of the whole section.</summary>
    private float _y;

    // The column of the texts, inside the cards.
    private float _left;
    private float _width;

    /// <summary>No section has more than one action that asks first.</summary>
    internal StepButton ConfirmButton { get; } = new(window, isPrimary: false);

    internal enum SettingsSection
    {
        Account,
        Services,
        Playback,
        Equalizer,
        Lyrics,
        Appearance,
        Language,
        Keyboard,
        Data,
        Contact,
        About,
    }

    private static (string Title, SettingsSection[] Sections)[] SectionGroups =>
        [
            (Translate("You"), [SettingsSection.Account, SettingsSection.Services]),
            (
                Translate("Music"),
                [SettingsSection.Playback, SettingsSection.Equalizer, SettingsSection.Lyrics]
            ),
            (
                Translate("App"),
                [
                    SettingsSection.Appearance,
                    SettingsSection.Language,
                    SettingsSection.Keyboard,
                    SettingsSection.Data,
                ]
            ),
            (Translate("Aura"), [SettingsSection.Contact, SettingsSection.About]),
        ];

    internal static string GetSectionName(SettingsSection section) =>
        section switch
        {
            SettingsSection.Account => Translate("Account"),
            SettingsSection.Services => Translate("Keys and services"),
            SettingsSection.Playback => Translate("Playback"),
            SettingsSection.Equalizer => Translate("Equalizer"),
            SettingsSection.Lyrics => Translate("Lyrics"),
            SettingsSection.Appearance => Translate("Appearance"),
            SettingsSection.Language => Translate("Language"),
            SettingsSection.Keyboard => Translate("Keyboard"),
            SettingsSection.Data => Translate("On this PC"),
            SettingsSection.Contact => Translate("Contact"),
            _ => Translate("About Aura"),
        };

    private static string GetSectionIcon(SettingsSection section) =>
        section switch
        {
            SettingsSection.Account => Icons.Person,
            SettingsSection.Services => Icons.Link,
            SettingsSection.Playback => Icons.Play,
            SettingsSection.Equalizer => Icons.Sliders,
            SettingsSection.Lyrics => Icons.Microphone,
            SettingsSection.Appearance => Icons.Contrast,
            SettingsSection.Language => Icons.Language,
            SettingsSection.Keyboard => Icons.Keyboard,
            SettingsSection.Data => Icons.Computer,
            SettingsSection.Contact => Icons.Mail,
            _ => Icons.Info,
        };

    internal void Open(SettingsSection section)
    {
        if (Section != section)
            Window.StartCrossfade();
        Section = section;
        ConfirmButton.Reset();
        Widgets.ForgetGlides();
        _y = 0;
        ForgetPreviews();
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
        CoverBytes = Directory.Exists(CoverCache.Folder)
            ? new DirectoryInfo(CoverCache.Folder).EnumerateFiles().Sum(file => file.Length)
            : 0;
    }

    internal void Draw()
    {
        float navigationWidth = Math.Clamp(ContentWidth * .24f, 186, 250);
        _left = ContentLeft + navigationWidth + 24 + CardPadding;
        _width = Math.Min(ContentRight - _left - CardPadding, 760);
        DrawNavigation(navigationWidth);
        // The height is known once the rows are drawn, so each frame uses the one before.
        float expected = _y;
        float y = Window.BeginScroll(expected + 40);
        Canvas.DrawTitle(
            GetSectionName(Section),
            _left - CardPadding,
            y + 18,
            _width + CardPadding,
            52,
            38
        );
        _y = y + 78;
        DrawSection();
        _y -= y;
        Window.EndScroll();
        if (Math.Abs(_y - expected) > 1)
            Invalidate();
    }

    /// <summary>In a low window the names of the groups leave their place to the sections.</summary>
    private void DrawNavigation(float width)
    {
        const float rowHeight = 34;
        const float titleHeight = 32;
        const float gap = 10;
        var groups = SectionGroups;
        float x = ContentLeft - 12;
        float y = MainWindow.TopBarHeight + 14;
        int sections = groups.Sum(group => group.Sections.Length);
        bool showsTitles =
            y + sections * rowHeight + groups.Length * (titleHeight + gap) < PlayerTop;
        foreach (var (title, names) in groups)
        {
            if (showsTitles)
            {
                Canvas.DrawLabel(title, ContentLeft, y, width, titleHeight, 13, FaintColor, 1);
                y += titleHeight;
            }
            foreach (var section in names)
            {
                DrawNavigationRow(section, x, y, width, rowHeight);
                y += rowHeight;
            }
            y += gap;
        }
    }

    private void DrawNavigationRow(
        SettingsSection section,
        float x,
        float y,
        float width,
        float height
    )
    {
        const float textLeft = 42;
        bool isSelected = section == Section;
        bool isHovered = Widgets.AddHitArea(x, y, width, height, () => Open(section));
        float hover = Widgets.GetHoverAmount(isHovered);
        float light = isSelected ? .12f : .06f * hover;
        Canvas.FillGlass(x, y + 1, width, height - 2, light, ControlRadius);
        int color = isSelected ? InkColor : BlendRgb(MutedColor, InkColor, hover);
        Canvas.DrawIcon(GetSectionIcon(section), x + 22, y + height / 2, 15, color);
        Canvas.DrawLabel(
            GetSectionName(section),
            x + textLeft,
            y,
            width - textLeft - 6,
            height,
            15,
            color,
            1
        );
    }

    private void DrawSection()
    {
        switch (Section)
        {
            case SettingsSection.Account:
                DrawAccountSettings();
                break;
            case SettingsSection.Services:
                DrawServiceSettings();
                break;
            case SettingsSection.Playback:
                DrawPlaybackSettings();
                break;
            case SettingsSection.Equalizer:
                DrawEqualizerSettings();
                break;
            case SettingsSection.Lyrics:
                DrawLyricsSettings();
                break;
            case SettingsSection.Appearance:
                DrawAppearanceSettings();
                break;
            case SettingsSection.Language:
                DrawLanguageSettings();
                break;
            case SettingsSection.Keyboard:
                DrawKeyboardSettings();
                break;
            case SettingsSection.Data:
                DrawDataSettings();
                break;
            case SettingsSection.Contact:
                DrawContactSettings();
                break;
            case SettingsSection.About:
                DrawAboutSettings();
                break;
        }
    }
}
