namespace Aura;

/// <summary>A form that prepares an email about a problem for the maintainer.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The keys that control the music or move the page belong to the text meanwhile.</summary>
    private bool IsTyping =>
        InputBox.Focused
        || SoloistScreen.ReceiverKeyBox.Focused
        || StreamCountsScreen.KeyBox.Focused
        || ReportScreen.Box.Focused;
}
