namespace Aura;

internal sealed partial class MainWindow
{
    private CancellationTokenSource _lyricsRequest;
    private bool _isLoadingLyrics;
    private readonly System.Windows.Forms.Timer _lyricsTimer = new();
    private long _nextLyricsFrameAt;
    private long _resumeFollowAt;
    private int _lastLyricLine = -1;
    private long _lyricLineChangedAt;
    private string _lyricsTrackId = "";
    private string _lyricsMessage = "";
    private Lyrics _lyrics = new();
    private bool _followLyrics = true;

    /// <summary>Aura only asks for the lyrics while there is a place that shows them.</summary>
    private bool ShowsLyrics =>
        _isMiniPlayer ? _settings.ShowsMiniLyrics : _page == Page.NowPlaying;

    private void InitializeLyrics()
    {
        _lyricsTimer.Tick += (s, e) =>
        {
            _lyricsTimer.Stop();
            _nextLyricsFrameAt = 0;
            if (IsDisposed || !ShowsLyrics)
                return;
            if (!_followLyrics && NowMs >= _resumeFollowAt)
                ResumeLyricsFollow();
            if (WindowState != FormWindowState.Minimized)
                Invalidate();
        };
    }

    private void ResumeLyricsFollow()
    {
        _followLyrics = true;
        _resumeFollowAt = 0;
        _lastLyricLine = -1;
        _lyricLineChangedAt = 0;
        _lyricsTimer.Stop();
        _nextLyricsFrameAt = 0;
    }

    private void PauseLyricsFollow()
    {
        if (_page != Page.NowPlaying || _lyrics.Times.Length == 0)
            return;
        _followLyrics = false;
        _lyricLineChangedAt = 0;
        _resumeFollowAt = NowMs + 3000;
        ScheduleLyricsFrame(_resumeFollowAt);
    }

    private void ScheduleLyricsFrame(long due)
    {
        if (due == 0)
        {
            _lyricsTimer.Stop();
            _nextLyricsFrameAt = 0;
            return;
        }
        if (_lyricsTimer.Enabled && Math.Abs(_nextLyricsFrameAt - due) < 16)
            return;
        _nextLyricsFrameAt = due;
        _lyricsTimer.Interval = (int)Math.Clamp(due - NowMs, 16L, 60000L);
        _lyricsTimer.Start();
    }

    private void ClearLyrics()
    {
        _lyricsRequest?.Cancel();
        _lyricsRequest?.Dispose();
        _lyricsRequest = null;
        _lyrics = new();
        _lyricsTrackId = _lyricsMessage = "";
        _lastLyricLine = -1;
        _isLoadingLyrics = false;
        ResumeLyricsFollow();
        if (_page == Page.NowPlaying)
            _scroll = 0;
    }

    private void RefreshLyrics()
    {
        ClearLyrics();
        if (_pendingChange == null)
            UpdateLyricsPage();
    }

    private void UpdateLyricsPage()
    {
        if (!ShowsLyrics)
        {
            ScheduleLyricsFrame(0);
            if (_isLoadingLyrics)
                ClearLyrics();
            return;
        }
        ResumeLyricsFollow();
        if (
            _currentTrack == null
            || _isTestMode
            || _pendingChange != null
            || _isLoadingLyrics
            || _lyricsTrackId == _currentTrack.Id
        )
            return;
        RunAndReport(LoadLyricsAsync);
    }

    private async Task LoadLyricsAsync()
    {
        if (
            _currentTrack == null
            || _isTestMode
            || !ShowsLyrics
            || _pendingChange != null
            || _isLoadingLyrics
        )
            return;
        ClearLyrics();
        var track = _currentTrack;
        _lyricsTrackId = track.Id;
        _lyricsRequest = new();
        var cancellationToken = _lyricsRequest.Token;
        _isLoadingLyrics = true;
        Invalidate();
        try
        {
            var found = await LyricsClient.FindAsync(
                track,
                _settings.AcceptsOtherLyricVersions,
                cancellationToken
            );
            if (cancellationToken.IsCancellationRequested || _currentTrack?.Id != track.Id)
                return;
            _lyrics = found.Lyrics;
            ResumeLyricsFollow();
            _lyricsMessage =
                _lyrics.Lines.Length > 0 ? ""
                : found.IsInstrumental ? Translate("This song is instrumental.")
                : Translate("Nobody has shared the lyrics of this song.");
        }
        catch (Exception)
        {
            if (!cancellationToken.IsCancellationRequested)
                _lyricsMessage = Translate(
                    "Couldn't get the lyrics. Check your Internet connection."
                );
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
                _isLoadingLyrics = false;
        }
    }
}
