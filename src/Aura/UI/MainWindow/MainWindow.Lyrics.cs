namespace Aura;

internal sealed partial class MainWindow
{
    private readonly System.Windows.Forms.Timer _lyricsTimer = new();
    private long _nextLyricsFrameAt;
    private long _resumeFollowAt;
    private int _lastLyricLine = -1;
    private long _lyricLineChangedAt;
    private bool _followLyrics = true;
    private readonly LyricsReader _songLyrics = new(LyricsClient.FindAsync);

    /// <summary>Aura only asks for the lyrics while there is a place that shows them.</summary>
    private bool ShowsLyrics =>
        _isMiniPlayer ? _settings.ShowsMiniLyrics : _page == Page.NowPlaying;

    private void InitializeLyrics()
    {
        _songLyrics.Changed += () =>
        {
            if (_songLyrics.State == LyricsState.Found)
                ResumeLyricsFollow();
            Invalidate();
        };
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
        if (_page != Page.NowPlaying || _songLyrics.Current.Times.Length == 0)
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
        _songLyrics.Clear();
        _lastLyricLine = -1;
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
            if (_songLyrics.IsLoading)
                ClearLyrics();
            return;
        }
        ResumeLyricsFollow();
        if (
            _currentTrack == null
            || _isTestMode
            || _pendingChange != null
            || _songLyrics.IsLoading
            || _songLyrics.TrackId == _currentTrack.Id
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
            || _songLyrics.IsLoading
        )
            return;
        ClearLyrics();
        await _songLyrics.LoadAsync(_currentTrack, _settings.AcceptsOtherLyricVersions);
    }

    private string DescribeMissingLyrics() =>
        _songLyrics.State switch
        {
            LyricsState.Instrumental => Translate("This song is instrumental."),
            LyricsState.Failed => Translate(
                "Couldn't get the lyrics. Check your Internet connection."
            ),
            _ => Translate("Nobody has shared the lyrics of this song."),
        };
}
