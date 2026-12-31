namespace Aura;

internal sealed partial class MainWindow
{
    /// <summary>The covers keep their colours, and everything around them changes.</summary>
    private void ApplyTheme()
    {
        bool isLight = Settings.Theme switch
        {
            Theme.Light => true,
            Theme.System => IsWindowsLight(),
            _ => false,
        };
        if (isLight == IsLight && BackColor == ToColor(BackgroundColor))
            return;
        StartCrossfade();
        IsLight = isLight;
        BackColor = ToColor(BackgroundColor);
        foreach (
            var field in new[]
            {
                InputBox,
                SoloistScreen.ReceiverKeyBox,
                StreamCountsScreen.KeyBox,
                ReportScreen.Box,
                PlaylistDetails.Box,
            }
        )
        {
            field.BackColor = ToColor(FieldColor);
            field.ForeColor = ToColor(InkColor);
        }
        // Each saved picture has a thin edge of the ink.
        Canvas.ReleasePictures();
        Backdrop.AccentFrom = Backdrop.AccentTo = InkColor;
        Backdrop.AccentSource = "";
        Backdrop.ReplaceLight(null, "");
        Invalidate();
    }
}
