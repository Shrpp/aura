namespace Aura;

internal sealed partial class MainWindow
{
    internal const float TopBarHeight = 60;
    internal const float PlayerHeight = 74;

    internal bool IsMiniPlayer { get; set; }
    internal Rectangle RestoredBounds { get; set; }

    internal void ToggleMaximize()
    {
        if (!IsMiniPlayer)
            WindowState =
                WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal
                    : FormWindowState.Maximized;
    }
}
