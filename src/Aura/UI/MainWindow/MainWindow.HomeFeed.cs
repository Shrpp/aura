namespace Aura;

internal sealed partial class MainWindow
{
    internal List<Song> DailyMix { get; set; } = [];
    internal DjMixer DailyMixer { get; set; }

    internal async Task PrepareDailyMixAsync(Func<bool> isCurrent)
    {
        // The DJ may already be building its own mix.
        if (IsBuildingDj)
            return;
        var mixer = await BuildDjMixerAsync(false, isCurrent);
        if (mixer == null || !isCurrent())
            return;
        DailyMixer = mixer;
        PlanDailyMix();
    }

    /// <summary>Uses the prepared mix once. The next press gets a different one.</summary>
    private List<Song> TakeDailyMix()
    {
        var mix = DailyMix.Where(track => track.Id != CurrentTrack?.Id).ToList();
        DailyMix = [];
        return mix;
    }

    private void PlanDailyMix()
    {
        if (DailyMixer == null)
            return;
        DailyMix = DailyMixer.Build(
            Taste.Level,
            Taste,
            DjMixer.SessionLength,
            DateTimeOffset.UtcNow,
            excluded: new[] { CurrentTrack }.OfType<Song>()
        );
        Invalidate();
    }

    internal void SetDjLevel(DjLevel level)
    {
        if (Taste.Level == level)
            return;
        _previousDjLevel = Taste.Level;
        _djLevelChangedAt = NowMs;
        Motion.Animate((int)DjLevelDurationMs + 20);
        Taste.Level = level;
        SaveTaste();
        PlanDailyMix();
    }
}
