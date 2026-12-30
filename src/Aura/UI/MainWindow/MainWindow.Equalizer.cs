using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>The equalizer inside Settings.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The steps are done in other windows, so look again when the user returns.</summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (
            IsTestMode
            || Page != Page.Settings
            || SettingsScreen.Section != SettingsScreen.SettingsSection.Equalizer
        )
            return;
        SettingsScreen.ApplyEqualizer();
        Invalidate();
    }
}
