namespace Aura;

internal sealed partial class MainWindow
{
    private SpeakerWatcher _speakers;

    internal SmartPause SmartPause { get; }

    /// <summary>Windows only tells about the speakers while the user wants it.</summary>
    private void WatchSpeakers()
    {
        if (IsTestMode || !IsHandleCreated || Settings.PausesOnUnplug == (_speakers != null))
            return;
        if (!Settings.PausesOnUnplug)
        {
            _speakers.Dispose();
            _speakers = null;
            return;
        }
        try
        {
            _speakers = new(OnSpeakersChanged);
            SmartPause.Start(_speakers.ReadCurrent());
        }
        catch (COMException)
        {
            // Without the audio service of Windows there is nothing to pause.
        }
    }

    private void OnSpeakersChanged()
    {
        try
        {
            BeginInvoke(() =>
            {
                if (_speakers != null)
                    SmartPause.Look(_speakers.ReadCurrent(), _speakers.IsUnplugged);
            });
        }
        catch (InvalidOperationException)
        {
            // Aura is closing.
        }
    }
}
