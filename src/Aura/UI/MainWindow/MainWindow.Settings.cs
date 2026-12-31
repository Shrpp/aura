namespace Aura;

internal sealed partial class MainWindow
{
    internal AppSettings Settings { get; set; } = new();

    private void LoadSettings()
    {
        Settings = IsTestMode
            ? new() { Language = "en" }
            : AppSettings.Load(AppSettings.DefaultFile);
        ApplySettings();
    }

    internal void ChangeSetting(Action change)
    {
        change();
        ApplySettings();
        if (IsTestMode)
            return;
        try
        {
            Settings.Save(AppSettings.DefaultFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notices.Show(Translate("Windows didn't allow saving the settings."));
        }
    }

    private void ApplySettings()
    {
        SetLanguage(Settings.Language);
        ShowPlaybackInTitle();
        ApplyTheme();
        ReadMotionPreference();
        ApplyInterfaceSize();
        WatchSpeakers();
        ApplyGlobalShortcuts();
        Invalidate();
    }

    /// <summary>The steps are done in other windows, so look again when the user returns.</summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (IsTestMode)
            return;
        GuideScreen.ReadCopiedClientId();
        Updates.CheckOnReturn(NowMs);
        if (
            Page != Page.Settings
            || SettingsScreen.Section != SettingsScreen.SettingsSection.Equalizer
        )
            return;
        SettingsScreen.ApplyEqualizer();
        Invalidate();
    }
}
