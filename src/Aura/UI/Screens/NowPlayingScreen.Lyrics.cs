namespace Aura;

internal sealed partial class NowPlayingScreen
{
    internal System.Windows.Forms.Timer LyricsTimer { get; } = new();
    private long _nextLyricsFrameAt;
    internal long ResumeFollowAt { get; set; }
    internal int LastLyricLine { get; set; } = -1;
    internal long LyricLineChangedAt { get; set; }
    internal bool FollowLyrics { get; set; } = true;
    internal LyricsReader SongLyrics { get; } = new(LyricsClient.FindAsync);

    /// <summary>Aura only asks for the lyrics while there is a place that shows them.</summary>
    internal bool ShowsLyrics =>
        Window.IsMiniPlayer ? Settings.ShowsMiniLyrics : Window.Page == Page.NowPlaying;

    internal void InitializeLyrics()
    {
        SongLyrics.Changed += () =>
        {
            if (SongLyrics.State == LyricsState.Found)
                ResumeLyricsFollow();
            Invalidate();
        };
        LyricsTimer.Tick += (s, e) =>
        {
            LyricsTimer.Stop();
            _nextLyricsFrameAt = 0;
            if (IsDisposed || !ShowsLyrics)
                return;
            if (!FollowLyrics && NowMs >= ResumeFollowAt)
                ResumeLyricsFollow();
            if (Window.WindowState != FormWindowState.Minimized)
                Invalidate();
        };
    }

    internal void ResumeLyricsFollow()
    {
        FollowLyrics = true;
        ResumeFollowAt = 0;
        LastLyricLine = -1;
        LyricLineChangedAt = 0;
        LyricsTimer.Stop();
        _nextLyricsFrameAt = 0;
    }

    internal void PauseLyricsFollow()
    {
        if (Window.Page != Page.NowPlaying || SongLyrics.Current.Times.Length == 0)
            return;
        FollowLyrics = false;
        LyricLineChangedAt = 0;
        ResumeFollowAt = NowMs + 3000;
        ScheduleLyricsFrame(ResumeFollowAt);
    }

    private void ScheduleLyricsFrame(long due)
    {
        if (due == 0)
        {
            LyricsTimer.Stop();
            _nextLyricsFrameAt = 0;
            return;
        }
        if (LyricsTimer.Enabled && Math.Abs(_nextLyricsFrameAt - due) < 16)
            return;
        _nextLyricsFrameAt = due;
        LyricsTimer.Interval = (int)Math.Clamp(due - NowMs, 16L, 60000L);
        LyricsTimer.Start();
    }

    internal void ClearLyrics()
    {
        SongLyrics.Clear();
        LastLyricLine = -1;
        ResumeLyricsFollow();
        if (Window.Page == Page.NowPlaying)
            Window.ScrollTarget = 0;
    }

    internal void RefreshLyrics()
    {
        ClearLyrics();
        if (Window.PendingChange == null)
            UpdateLyricsPage();
    }

    internal void UpdateLyricsPage()
    {
        if (!ShowsLyrics)
        {
            ScheduleLyricsFrame(0);
            if (SongLyrics.IsLoading)
                ClearLyrics();
            return;
        }
        ResumeLyricsFollow();
        if (
            Window.CurrentTrack == null
            || IsTestMode
            || Window.PendingChange != null
            || SongLyrics.IsLoading
            || SongLyrics.TrackId == Window.CurrentTrack.Id
        )
            return;
        RunAndReport(LoadLyricsAsync);
    }

    private async Task LoadLyricsAsync()
    {
        if (
            Window.CurrentTrack == null
            || IsTestMode
            || !ShowsLyrics
            || Window.PendingChange != null
            || SongLyrics.IsLoading
        )
            return;
        ClearLyrics();
        await SongLyrics.LoadAsync(Window.CurrentTrack, Settings.AcceptsOtherLyricVersions);
    }

    private string DescribeMissingLyrics() =>
        SongLyrics.State switch
        {
            LyricsState.Instrumental => Translate("This song is instrumental."),
            LyricsState.Failed => Translate(
                "Couldn't get the lyrics. Check your Internet connection."
            ),
            _ => Translate("Nobody has shared the lyrics of this song."),
        };
}
