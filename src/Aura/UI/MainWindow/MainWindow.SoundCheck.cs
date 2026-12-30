namespace Aura;

/// <summary>Explains the silence when the music advances in Aura PC and nothing is heard.</summary>
internal sealed partial class MainWindow
{
    private const int SoundLookEveryMs = 5000;

    /// <summary>A sound card that fails can leave Windows without an answer.</summary>
    private const int SoundLookLimitMs = 12000;

    private long _nextSoundLookAt;
    private long _soundLookStartedAt;
    private SoundProblem _lastSoundLook;
    private SoundProblem _soundProblem;

    /// <summary>Called every second.</summary>
    private void CheckSound(long now)
    {
        if (
            _isTestMode
            || !_isPlaying
            || !_prefersLocalOutput
            || _volume == 0
            || _receiver.ProcessId == 0
        )
        {
            // The music needs a moment to sound after it starts.
            _nextSoundLookAt = now + SoundLookEveryMs;
            _lastSoundLook = _soundProblem = SoundProblem.None;
            return;
        }
        if (_soundLookStartedAt != 0)
        {
            if (now - _soundLookStartedAt > SoundLookLimitMs)
                ReportSound(SoundProblem.Broken);
            return;
        }
        if (now < _nextSoundLookAt)
            return;
        _soundLookStartedAt = now;
        RunAndReport(LookAtSoundAsync);
    }

    private async Task LookAtSoundAsync()
    {
        int processId = _receiver.ProcessId;
        try
        {
            var found = await Task.Run(() => SoundCheck.Look(processId));
            if (!IsDisposed)
                NoteSoundLook(found);
        }
        finally
        {
            _soundLookStartedAt = 0;
            _nextSoundLookAt = NowMs + SoundLookEveryMs;
        }
    }

    /// <summary>Changing headphones takes a moment, so a problem has to be seen twice.</summary>
    private void NoteSoundLook(SoundProblem found)
    {
        if (found == SoundProblem.None || found == _lastSoundLook)
            ReportSound(found);
        _lastSoundLook = found;
    }

    /// <summary>Tells each problem once, until the sound comes back.</summary>
    private void ReportSound(SoundProblem problem)
    {
        if (_soundProblem == problem)
            return;
        _soundProblem = problem;
        if (problem == SoundProblem.None)
        {
            Invalidate();
            return;
        }
        bool isMuted = problem == SoundProblem.Muted;
        string detail = problem switch
        {
            SoundProblem.Muted => Translate("The music plays, but the volume mixer silences it."),
            SoundProblem.NoOutput => Translate("Connect or turn on speakers or headphones."),
            _ => Translate("It isn't Aura or Spotify. Restart your PC to recover it."),
        };
        ShowToast(
            new Toast(
                DescribeSoundProblem(problem),
                detail,
                ActionLabel: isMuted ? Translate("Unmute") : Translate("Sound settings"),
                Action: isMuted ? UnmuteSoloist : () => OpenUrl("ms-settings:sound"),
                IsError: true
            ),
            20
        );
    }

    private static string DescribeSoundProblem(SoundProblem problem) =>
        problem switch
        {
            SoundProblem.Muted => Translate("Soloist is muted in Windows"),
            SoundProblem.NoOutput => Translate("Windows has no sound output"),
            _ => Translate("The sound of Windows isn't working"),
        };

    private void UnmuteSoloist()
    {
        int processId = _receiver.ProcessId;
        RunAndReport(() => Task.Run(() => ProcessVolume.SetMuted(processId, false)));
    }
}
