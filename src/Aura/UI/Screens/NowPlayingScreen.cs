namespace Aura;

/// <summary>The page of the song that plays, with its lyrics.</summary>
internal sealed partial class NowPlayingScreen(MainWindow window) : AppScreen(window)
{
    private const float LyricScrollSmoothingMs = 110;
    internal const int LyricFadeMs = 280;

    // A line starts to light up this much before it is sung, so that it is bright on time.
    internal const int LyricLeadMs = 200;
    private const int WordFrameMs = 33;
    private const int PauseMs = 320;
    private const float PausedCoverInset = .06f;
    private const float UsualLargestCover = 440;

    /// <summary>Height of the title and the artist below a cover of the usual size.</summary>
    private const float TrackTextHeight = 96;
    private bool _drawnAsPlaying;
    private long _playingChangedAt;
    private LyricRow[] _lyricRows = [];
    private (Lyrics Lyrics, float Width, float Size) _lyricLayout;
    internal float LyricOffset { get; set; }
    private long _lyricFrameAt;
    private bool _snapsLyrics = true;

    /// <summary>
    /// A piece of a lyric line, already placed. Times are zero without word timings.
    /// </summary>
    private readonly record struct LyricPiece(
        string Text,
        float X,
        float Y,
        float Width,
        int StartMs,
        int EndMs
    );

    private sealed record LyricRow(LyricPiece[] Pieces, float Top, float Height);

    /// <summary>
    /// Places every word once. It only changes with the lyrics or the window size.
    /// </summary>
    private void LayoutLyrics(float width, float size)
    {
        if (_lyricLayout == (SongLyrics.Current, width, size))
            return;
        _lyricLayout = (SongLyrics.Current, width, size);
        _snapsLyrics = true;
        float lineHeight = size * 1.24f;
        float top = 0;
        _lyricRows = new LyricRow[SongLyrics.Current.Lines.Length];
        for (int i = 0; i < _lyricRows.Length; i++)
        {
            var timed = i < SongLyrics.Current.Words.Length ? SongLyrics.Current.Words[i] : [];
            var words =
                timed.Length > 0
                    ? timed
                    : Regex
                        .Matches(SongLyrics.Current.Lines[i], @"\S+\s*")
                        .Select(match => new LyricWord(match.Value, 0, 0))
                        .ToArray();
            var pieces = new List<LyricPiece>();
            float x = 0;
            float y = 0;
            foreach (var word in words)
            {
                float visibleWidth = Canvas.MeasureText(word.Text.TrimEnd(), size, 1);
                if (x > 0 && x + visibleWidth > width)
                {
                    x = 0;
                    y += lineHeight;
                }
                pieces.Add(new(word.Text, x, y, visibleWidth, word.StartMs, word.EndMs));
                x += Canvas.MeasureText(word.Text, size, 1);
            }
            _lyricRows[i] = new(pieces.ToArray(), top, y + lineHeight);
            top += y + lineHeight + size * .62f;
        }
    }

    internal void Draw()
    {
        if (Player.CurrentTrack == null)
        {
            Window.DrawEmptyState(
                Player.IsWaitingForTrack
                    ? Translate("Switching…")
                    : Translate("Nothing is playing"),
                Translate("Choose a song to see its cover and lyrics."),
                Translate("View my collection"),
                () => Navigate(Spotify.Connected ? Page.Playlists : Page.Settings)
            );
            return;
        }
        float height = PlayerTop - MainWindow.TopBarHeight;
        // The title and the artist grow with a large cover, and need room below it.
        float tallest =
            height - 150 <= UsualLargestCover
                ? height - 150
                : (height - 54) / (1 + TrackTextHeight / UsualLargestCover);
        float coverSize = Math.Clamp(
            Math.Min(ContentWidth * .37f, tallest),
            220,
            Window.IsFullScreen ? 1200 : UsualLargestCover
        );
        float growth = Math.Max(1, coverSize / UsualLargestCover);
        float coverX = ContentLeft + 12;
        float coverY =
            MainWindow.TopBarHeight + (height - coverSize - TrackTextHeight * growth) / 2;
        DrawNowPlayingTrack(coverX, coverY, coverSize, growth);
        float x = coverX + coverSize + Math.Clamp(ContentWidth * .05f, 30, 70);
        float width = ContentRight - x;
        if (SongLyrics.Current.Lines.Length == 0)
            DrawMissingLyrics(x, MainWindow.TopBarHeight + height / 2 - 70, width);
        else
            DrawLyrics(x, width, height, coverY - MainWindow.TopBarHeight);
        if (!Window.IsFullScreen)
            Widgets.DrawIconButton(
                Icons.FullScreen,
                ContentRight - 8,
                MainWindow.TopBarHeight + 18,
                Window.ToggleFullScreen,
                16
            );
    }

    /// <summary>The cover steps back in pause and returns with the music.</summary>
    private float GetPausedAmount()
    {
        if (_drawnAsPlaying != Player.IsPlaying)
        {
            _drawnAsPlaying = Player.IsPlaying;
            _playingChangedAt = NowMs;
            Motion.Animate(PauseMs);
        }
        float progress = Motion.GetProgress(_playingChangedAt, PauseMs);
        return Player.IsPlaying ? 1 - progress : progress;
    }

    private void DrawNowPlayingTrack(float x, float y, float size, float growth)
    {
        string link = "https://open.spotify.com/track/" + Player.CurrentTrack.Id.Split(':').Last();
        if (Widgets.AddHitArea(x, y, size, size, () => OpenUrl(link)))
            Widgets.SetTooltip(Translate("Open in Spotify"), x + size / 2, y + size / 2);
        // It shrinks towards the title, so that both stay in line on the left.
        float inset = size * PausedCoverInset * GetPausedAmount();
        DrawCover(Player.CurrentTrack.Cover, x, y + inset, size - inset);
        Window.DrawSongTitle(
            MainWindow.MarqueeSlot.NowPlaying,
            Player.CurrentTrack,
            x,
            y + size + 16 * growth,
            size - 44 * growth,
            38 * growth,
            28 * growth,
            InkColor,
            2
        );
        string credits = Translate("Credits");
        float creditsWidth = Canvas.MeasureText(credits, 13, 1);
        float artistY = y + size + 55 * growth;
        float mixWidth = Player.IsMixing
            ? Window.MixLabel.Draw(x, artistY + 12 * growth, 16 * growth)
            : 0;
        Window.DrawArtistLink(
            Player.CurrentTrack,
            x + mixWidth,
            artistY,
            size - creditsWidth - 24 - mixWidth,
            24 * growth,
            16 * growth
        );
        var track = Player.CurrentTrack;
        Window.GuideScreen.DrawTextLink(
            credits,
            x + size - creditsWidth,
            artistY + 12 * (growth - 1),
            () => Window.CreditsPanel.Open(track)
        );
        Window.DrawHeart(Player.CurrentTrack, x + size - 12, y + size + 36 * growth);
    }

    private void DrawMissingLyrics(float x, float y, float width)
    {
        if (SongLyrics.IsLoading || Player.PendingChange != null)
        {
            for (int i = 0; i < 4; i++)
                Canvas.FillGlass(x, y + i * 46, width * (.62f - i % 3 * .13f), 18, .1f, 6);
            return;
        }
        float textHeight = Canvas.DrawParagraph(
            DescribeMissingLyrics(),
            x,
            y,
            width,
            26,
            InkColor,
            1
        );
        Widgets.DrawButton(
            Translate("Retry"),
            x,
            y + textHeight + 24,
            124,
            () => RunAndReport(LoadLyricsAsync),
            false
        );
        Widgets.DrawButton(
            Translate("Search Musixmatch"),
            x + 136,
            y + textHeight + 24,
            202,
            () =>
                OpenUrl(
                    "https://www.musixmatch.com/search/"
                        + Uri.EscapeDataString(
                            Player.CurrentTrack.Artist + " " + Player.CurrentTrack.Title
                        )
                ),
            false
        );
    }

    internal int LyricPositionMs => Player.ProgressMs - Settings.LyricsOffsetMs;

    /// <summary>Chooses the line. The words inside it follow the exact position.</summary>
    internal int LyricLinePositionMs => LyricPositionMs + (Motion.IsEnabled ? LyricLeadMs : 0);

    /// <param name="start">
    /// Where the first line waits, next to the top of the cover. The lyrics only move once the
    /// line that is sung comes down to its usual height.
    /// </param>
    private void DrawLyrics(float x, float width, float height, float start)
    {
        float size = Math.Clamp(width * .062f, 22, Window.IsFullScreen ? 80 : 40);
        LayoutLyrics(width, size);
        // The letters go above their line, so this brings them level with the edge of the cover.
        start += size * .4f;
        bool isTimed = SongLyrics.Current.Times.Length > 0;
        if (isTimed && !FollowLyrics && NowMs >= ResumeFollowAt)
            ResumeLyricsFollow();
        int current = SongLyrics.Current.FindLineAt(LyricLinePositionMs);
        if (isTimed)
            ScheduleNextLyric(current);
        Window.ScrollLimit = _lyricRows.Length - 1;
        float GetTarget(LyricRow row) =>
            Math.Max(isTimed ? row.Top + row.Height / 2 - height * .42f : row.Top - start, -start);
        // The first lines do not move the page, so the wheel starts to count after them.
        int still = 0;
        while (still < Window.ScrollLimit && GetTarget(_lyricRows[still + 1]) <= -start)
            still++;
        Window.ScrollTarget = Math.Clamp(
            isTimed && FollowLyrics ? current : Window.ScrollTarget,
            still,
            Window.ScrollLimit
        );
        if (current != LastLyricLine)
        {
            LyricLineChangedAt = LastLyricLine >= 0 ? NowMs : 0;
            LastLyricLine = current;
            Motion.Animate(LyricFadeMs + 260);
        }
        MoveLyrics(GetTarget(_lyricRows[Window.ScrollTarget]));
        Widgets.Viewport = new RectangleF(0, MainWindow.TopBarHeight, Window.WindowWidth, height);
        var state = Canvas.Graphics.Save();
        Canvas.Graphics.SetClip(Widgets.Viewport.Value, CombineMode.Intersect);
        for (int i = 0; i < _lyricRows.Length; i++)
        {
            float y = MainWindow.TopBarHeight + _lyricRows[i].Top - LyricOffset;
            if (Window.IsInViewport(y, _lyricRows[i].Height))
                DrawLyricRow(i, current, x, y, width, size, isTimed);
        }
        Canvas.Graphics.Restore(state);
        Widgets.Viewport = null;
    }

    internal void ScheduleNextLyric(int current)
    {
        int next = current + 1;
        while (
            next < SongLyrics.Current.Times.Length
            && SongLyrics.Current.Times[next] <= LyricLinePositionMs
        )
            next++;
        ScheduleLyricsFrame(
            !FollowLyrics ? ResumeFollowAt
            : Player.IsPlaying && next < SongLyrics.Current.Times.Length
                ? NowMs + SongLyrics.Current.Times[next] - LyricLinePositionMs
            : 0
        );
    }

    private void MoveLyrics(float target)
    {
        float elapsedMs = Math.Clamp(NowMs - _lyricFrameAt, 0, 60);
        _lyricFrameAt = NowMs;
        float remaining = target - LyricOffset;
        if (_snapsLyrics || !Motion.IsEnabled || Math.Abs(remaining) < .4f)
        {
            LyricOffset = target;
            _snapsLyrics = false;
            return;
        }
        LyricOffset += remaining * (1 - MathF.Exp(-elapsedMs / LyricScrollSmoothingMs));
        Motion.Animate(50);
    }

    private void DrawLyricRow(
        int index,
        int current,
        float x,
        float y,
        float width,
        float size,
        bool isTimed
    )
    {
        LyricRow row = _lyricRows[index];
        bool isHovered =
            isTimed
            && Widgets.AddHitArea(x - 10, y - 4, width + 10, row.Height + 8, () =>
                RunAndReport(() =>
                    Player.SeekAsync(SongLyrics.Current.Times[index] + Settings.LyricsOffsetMs)
                )
            );
        bool isCurrent = index == current;
        float idle =
            !isTimed ? .88f
            : isHovered ? .8f
            : index < current ? .3f
            : .45f;
        float change = Motion.GetProgress(LyricLineChangedAt, LyricFadeMs);
        bool hasWords = isCurrent && row.Pieces.Any(piece => piece.EndMs > 0);
        float opacity =
            isCurrent && !hasWords ? .45f + .55f * change
            : index == current - 1 ? 1 + (idle - 1) * change
            : idle;
        // Fades near the edges, so that lines never look cut.
        float middle = y + row.Height / 2;
        float edge = Math.Min(middle - MainWindow.TopBarHeight, PlayerTop - middle);
        opacity *= Math.Clamp(edge / 90, 0, 1);
        using var brush = new SolidBrush(ToOpacity(opacity));
        using var sung = new SolidBrush(ToOpacity(1));
        var font = Canvas.GetFont(size, 1);
        int positionMs = LyricPositionMs;
        bool isSinging = false;
        foreach (LyricPiece piece in row.Pieces)
        {
            float sungPart =
                !hasWords || positionMs <= piece.StartMs ? 0
                : positionMs >= piece.EndMs ? 1
                : (float)(positionMs - piece.StartMs) / (piece.EndMs - piece.StartMs);
            isSinging |= hasWords && positionMs < piece.EndMs;
            var point = new PointF(x + piece.X, y + piece.Y);
            if (sungPart < 1)
                DrawPiece(piece.Text, font, brush, point);
            if (sungPart <= 0)
                continue;
            if (sungPart >= 1)
            {
                DrawPiece(piece.Text, font, sung, point);
                continue;
            }
            var state = Canvas.Graphics.Save();
            Canvas.Graphics.SetClip(
                new RectangleF(point.X - 2, point.Y - 4, 2 + piece.Width * sungPart, size * 1.6f),
                CombineMode.Intersect
            );
            DrawPiece(piece.Text, font, sung, point);
            Canvas.Graphics.Restore(state);
        }
        if (isSinging && Player.IsPlaying && Motion.IsEnabled && !Window.Backdrop.AreCloudsMoving)
            Window.RequestRepaint(
                new RectangleF(x - 4, y - 6, width + 8, row.Height + 12),
                WordFrameMs
            );
    }

    private void DrawPiece(string text, Font font, SolidBrush brush, PointF point) =>
        Canvas.DrawText(text, font, brush, new(point, SizeF.Empty), Canvas.TypographicFormat);

    private static Color ToOpacity(float opacity) => GetClearInk(opacity);
}
