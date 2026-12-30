namespace Aura;

/// <summary>
/// Lowers the end of a song and raises the start of the next one. Both never sound at once,
/// because Spotify does not let other programs overlap songs. The start is counted from the
/// expected end, so it does not wait until Aura learns that the song changed.
/// </summary>
internal sealed class TrackFade
{
    /// <summary>How far from its expected end a song can change and still count as finished.</summary>
    private const int EndToleranceMs = 700;

    /// <summary>A song that goes back this much has started again.</summary>
    private const int RestartMs = 1500;

    // Between two looks the volume moves this much at most, so a correction is never a jump.
    private const float LargestStep = .09f;

    private string _trackId = "";
    private long _positionMs;
    private long _endsAt = long.MaxValue;
    private long _startedAt = long.MinValue / 2;

    /// <summary>Volume to use now, from 0 to 1.</summary>
    internal float Level { get; private set; } = 1;

    /// <param name="positionMs">It can go past the end while the change is not known yet.</param>
    internal float Update(string trackId, long positionMs, int durationMs, int lengthMs, long now)
    {
        bool isNew = trackId != _trackId || positionMs < _positionMs - RestartMs;
        if (isNew)
        {
            bool hasFinished = now >= _endsAt - EndToleranceMs;
            _startedAt = hasFinished ? now - positionMs : long.MinValue / 2;
        }
        _trackId = trackId;
        _positionMs = positionMs;
        long remainingMs = durationMs - positionMs;
        _endsAt = now + remainingMs;
        // A very short song keeps a part at full volume.
        float length = Math.Min(lengthMs, durationMs / 3f);
        float target = 1;
        if (length > 0)
        {
            float rise = (now - _startedAt) / length;
            float fall = Math.Abs(remainingMs) / length;
            target = Math.Clamp(Math.Min(rise, fall), 0, 1);
        }
        Level += Math.Clamp(target - Level, -LargestStep, LargestStep);
        return Level;
    }

    /// <summary>The ear notices small volumes more, so they go down faster.</summary>
    internal float Gain => MathF.Pow(Level, 1.6f);
}
