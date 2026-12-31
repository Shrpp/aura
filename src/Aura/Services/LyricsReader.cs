namespace Aura;

/// <summary>What is known about the lyrics of a song.</summary>
internal enum LyricsState
{
    Empty,
    Loading,
    Found,
    Instrumental,
    Missing,
    Failed,
}

/// <summary>
/// Holds the lyrics of one song and looks for them. Only the last search counts: another one, or
/// clearing, cancels it.
/// </summary>
/// <param name="find">Searches for the lyrics. The app uses <see cref="LyricsFinder"/>.</param>
internal sealed class LyricsReader(Func<Song, bool, CancellationToken, Task<LyricsResult>> find)
    : IDisposable
{
    private CancellationTokenSource _request;

    /// <summary>Never null. Without lyrics it has no lines.</summary>
    internal Lyrics Current { get; set; } = new();

    /// <summary>The song that was searched last, or an empty text.</summary>
    internal string TrackId { get; set; } = "";

    internal LyricsState State { get; set; }

    internal bool IsLoading => State == LyricsState.Loading;

    internal event Action Changed;

    internal void Clear()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        Current = new();
        TrackId = "";
        State = LyricsState.Empty;
    }

    internal async Task LoadAsync(Song track, bool acceptsOtherVersions)
    {
        Clear();
        TrackId = track.Id;
        _request = new();
        var cancellationToken = _request.Token;
        State = LyricsState.Loading;
        Changed?.Invoke();
        LyricsState state;
        try
        {
            var found = await find(track, acceptsOtherVersions, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return;
            Current = found.Lyrics;
            state =
                Current.Lines.Length > 0 ? LyricsState.Found
                : found.IsInstrumental ? LyricsState.Instrumental
                : LyricsState.Missing;
        }
        catch (Exception)
        {
            state = LyricsState.Failed;
        }
        if (cancellationToken.IsCancellationRequested)
            return;
        State = state;
        Changed?.Invoke();
    }

    public void Dispose() => Clear();
}
