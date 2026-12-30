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
        ApplyGlobalShortcuts();
        Invalidate();
    }
}
