namespace Aura;

internal sealed partial class MainWindow
{
    private const float LyricScrollSmoothingMs = 110;
    private const int LyricFadeMs = 280;

    // A line starts to light up this much before it is sung, so that it is bright on time.
    private const int LyricLeadMs = 200;
    private const int WordFrameMs = 33;
    private const int PauseMs = 320;
    private const float PausedCoverInset = .06f;

    private const float UsualLargestCover = 440;

    /// <summary>Height of the title and the artist below a cover of the usual size.</summary>
    private const float TrackTextHeight = 96;

    private bool _drawnAsPlaying;
    private long _playingChangedAt;

    /// <summary>A piece of a lyric line, already placed. Times are zero without word timings.</summary>
    private readonly record struct LyricPiece(
        string Text,
        float X,
        float Y,
        float Width,
        int StartMs,
        int EndMs
    );

    private sealed record LyricRow(LyricPiece[] Pieces, float Top, float Height);

    private LyricRow[] _lyricRows = [];
    private (Lyrics Lyrics, float Width, float Size) _lyricLayout;
    private float _lyricOffset;
    private long _lyricFrameAt;
    private bool _snapsLyrics = true;

    /// <summary>Places every word once. It only changes with the lyrics or the window size.</summary>
    private void LayoutLyrics(float width, float size)
    {
        if (_lyricLayout == (_songLyrics.Current, width, size))
            return;
        _lyricLayout = (_songLyrics.Current, width, size);
        _snapsLyrics = true;
        float lineHeight = size * 1.24f;
        float top = 0;
        _lyricRows = new LyricRow[_songLyrics.Current.Lines.Length];
        for (int i = 0; i < _lyricRows.Length; i++)
        {
            var timed = i < _songLyrics.Current.Words.Length ? _songLyrics.Current.Words[i] : [];
            var words =
                timed.Length > 0
                    ? timed
                    : Regex
                        .Matches(_songLyrics.Current.Lines[i], @"\S+\s*")
                        .Select(match => new LyricWord(match.Value, 0, 0))
                        .ToArray();
            var pieces = new List<LyricPiece>();
            float x = 0;
            float y = 0;
            foreach (var word in words)
            {
                float visibleWidth = _canvas.MeasureText(word.Text.TrimEnd(), size, 1);
                if (x > 0 && x + visibleWidth > width)
                {
                    x = 0;
                    y += lineHeight;
                }
                pieces.Add(new(word.Text, x, y, visibleWidth, word.StartMs, word.EndMs));
                x += _canvas.MeasureText(word.Text, size, 1);
            }
            _lyricRows[i] = new(pieces.ToArray(), top, y + lineHeight);
            top += y + lineHeight + size * .62f;
        }
    }

    private void DrawNowPlayingPage()
    {
        if (_currentTrack == null)
        {
            DrawEmptyState(
                IsWaitingForTrack ? Translate("Switching…") : Translate("Nothing is playing"),
                Translate("Choose a song to see its cover and lyrics."),
                Translate("View my collection"),
                () => Navigate(_spotify.Connected ? Page.Playlists : Page.Settings)
            );
            return;
        }
        float height = _playerTop - TopBarHeight;
        // The title and the artist grow with a large cover, and need room below it.
        float tallest =
            height - 150 <= UsualLargestCover
                ? height - 150
                : (height - 54) / (1 + TrackTextHeight / UsualLargestCover);
        float coverSize = Math.Clamp(
            Math.Min(_contentWidth * .37f, tallest),
            220,
            _isFullScreen ? 1200 : UsualLargestCover
        );
        float growth = Math.Max(1, coverSize / UsualLargestCover);
        float coverX = _contentLeft + 12;
        float coverY = TopBarHeight + (height - coverSize - TrackTextHeight * growth) / 2;
        DrawNowPlayingTrack(coverX, coverY, coverSize, growth);
        float x = coverX + coverSize + Math.Clamp(_contentWidth * .05f, 30, 70);
        float width = _contentRight - x;
        if (_songLyrics.Current.Lines.Length == 0)
            DrawMissingLyrics(x, TopBarHeight + height / 2 - 70, width);
        else
            DrawLyrics(x, width, height, coverY - TopBarHeight);
        if (!_isFullScreen)
            _widgets.DrawIconButton(
                Icons.FullScreen,
                _contentRight - 8,
                TopBarHeight + 18,
                ToggleFullScreen,
                16
            );
    }

    /// <summary>The cover steps back in pause and returns with the music.</summary>
    private float GetPausedAmount()
    {
        if (_drawnAsPlaying != _isPlaying)
        {
            _drawnAsPlaying = _isPlaying;
            _playingChangedAt = NowMs;
            _motion.Animate(PauseMs);
        }
        float progress = _motion.GetProgress(_playingChangedAt, PauseMs);
        return _isPlaying ? 1 - progress : progress;
    }

    private void DrawNowPlayingTrack(float x, float y, float size, float growth)
    {
        string link = "https://open.spotify.com/track/" + _currentTrack.Id.Split(':').Last();
        if (_widgets.AddHitArea(x, y, size, size, () => OpenUrl(link)))
            _widgets.SetTooltip(Translate("Open in Spotify"), x + size / 2, y + size / 2);
        // It shrinks towards the title, so that both stay in line on the left.
        float inset = size * PausedCoverInset * GetPausedAmount();
        DrawCover(_currentTrack.Cover, x, y + inset, size - inset);
        DrawSongTitle(
            MarqueeSlot.NowPlaying,
            _currentTrack,
            x,
            y + size + 16 * growth,
            size - 44 * growth,
            38 * growth,
            28 * growth,
            InkColor,
            2
        );
        string credits = Translate("Credits");
        float creditsWidth = _canvas.MeasureText(credits, 13, 1);
        float artistY = y + size + 55 * growth;
        DrawArtistLink(
            _currentTrack,
            x,
            artistY,
            size - creditsWidth - 24,
            24 * growth,
            16 * growth
        );
        var track = _currentTrack;
        DrawTextLink(credits, x + size - creditsWidth, artistY + 12 * (growth - 1), () =>
            OpenCredits(track)
        );
        DrawHeart(_currentTrack, x + size - 12, y + size + 36 * growth);
    }

    private void DrawMissingLyrics(float x, float y, float width)
    {
        if (_songLyrics.IsLoading || _pendingChange != null)
        {
            for (int i = 0; i < 4; i++)
                _canvas.FillGlass(x, y + i * 46, width * (.62f - i % 3 * .13f), 18, .1f, 6);
            return;
        }
        float textHeight = _canvas.DrawParagraph(
            DescribeMissingLyrics(),
            x,
            y,
            width,
            26,
            InkColor,
            1
        );
        _widgets.DrawButton(
            Translate("Retry"),
            x,
            y + textHeight + 24,
            124,
            () => RunAndReport(LoadLyricsAsync),
            false
        );
        _widgets.DrawButton(
            Translate("Search Musixmatch"),
            x + 136,
            y + textHeight + 24,
            202,
            () =>
                OpenUrl(
                    "https://www.musixmatch.com/search/"
                        + Uri.EscapeDataString(_currentTrack.Artist + " " + _currentTrack.Title)
                ),
            false
        );
    }

    private int LyricPositionMs => ProgressMs - _settings.LyricsOffsetMs;

    /// <summary>Chooses the line. The words inside it follow the exact position.</summary>
    private int LyricLinePositionMs => LyricPositionMs + (_motion.IsEnabled ? LyricLeadMs : 0);

    /// <param name="start">
    /// Where the first line waits, next to the top of the cover. The lyrics only move once the
    /// line that is sung comes down to its usual height.
    /// </param>
    private void DrawLyrics(float x, float width, float height, float start)
    {
        float size = Math.Clamp(width * .062f, 22, _isFullScreen ? 80 : 40);
        LayoutLyrics(width, size);
        // The letters go above their line, so this brings them level with the edge of the cover.
        start += size * .4f;
        bool isTimed = _songLyrics.Current.Times.Length > 0;
        if (isTimed && !_followLyrics && NowMs >= _resumeFollowAt)
            ResumeLyricsFollow();
        int current = _songLyrics.Current.FindLineAt(LyricLinePositionMs);
        if (isTimed)
            ScheduleNextLyric(current);
        _scrollLimit = _lyricRows.Length - 1;
        float GetTarget(LyricRow row) =>
            Math.Max(isTimed ? row.Top + row.Height / 2 - height * .42f : row.Top - start, -start);
        // The first lines do not move the page, so the wheel starts to count after them.
        int still = 0;
        while (still < _scrollLimit && GetTarget(_lyricRows[still + 1]) <= -start)
            still++;
        _scroll = Math.Clamp(isTimed && _followLyrics ? current : _scroll, still, _scrollLimit);
        if (current != _lastLyricLine)
        {
            _lyricLineChangedAt = _lastLyricLine >= 0 ? NowMs : 0;
            _lastLyricLine = current;
            _motion.Animate(LyricFadeMs + 260);
        }
        MoveLyrics(GetTarget(_lyricRows[_scroll]));
        _widgets.Viewport = new RectangleF(0, TopBarHeight, _windowWidth, height);
        var state = _canvas.Graphics.Save();
        _canvas.Graphics.SetClip(_widgets.Viewport.Value, CombineMode.Intersect);
        for (int i = 0; i < _lyricRows.Length; i++)
        {
            float y = TopBarHeight + _lyricRows[i].Top - _lyricOffset;
            if (IsInViewport(y, _lyricRows[i].Height))
                DrawLyricRow(i, current, x, y, width, size, isTimed);
        }
        _canvas.Graphics.Restore(state);
        _widgets.Viewport = null;
    }

    private void ScheduleNextLyric(int current)
    {
        int next = current + 1;
        while (
            next < _songLyrics.Current.Times.Length
            && _songLyrics.Current.Times[next] <= LyricLinePositionMs
        )
            next++;
        ScheduleLyricsFrame(
            !_followLyrics ? _resumeFollowAt
            : _isPlaying && next < _songLyrics.Current.Times.Length
                ? NowMs + _songLyrics.Current.Times[next] - LyricLinePositionMs
            : 0
        );
    }

    private void MoveLyrics(float target)
    {
        float elapsedMs = Math.Clamp(NowMs - _lyricFrameAt, 0, 60);
        _lyricFrameAt = NowMs;
        float remaining = target - _lyricOffset;
        if (_snapsLyrics || !_motion.IsEnabled || Math.Abs(remaining) < .4f)
        {
            _lyricOffset = target;
            _snapsLyrics = false;
            return;
        }
        _lyricOffset += remaining * (1 - MathF.Exp(-elapsedMs / LyricScrollSmoothingMs));
        _motion.Animate(50);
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
        var row = _lyricRows[index];
        bool isHovered =
            isTimed
            && _widgets.AddHitArea(x - 10, y - 4, width + 10, row.Height + 8, () =>
                RunAndReport(() =>
                    SeekAsync(_songLyrics.Current.Times[index] + _settings.LyricsOffsetMs)
                )
            );
        bool isCurrent = index == current;
        float idle =
            !isTimed ? .88f
            : isHovered ? .8f
            : index < current ? .3f
            : .45f;
        float change = _motion.GetProgress(_lyricLineChangedAt, LyricFadeMs);
        bool hasWords = isCurrent && row.Pieces.Any(piece => piece.EndMs > 0);
        float opacity =
            isCurrent && !hasWords ? .45f + .55f * change
            : index == current - 1 ? 1 + (idle - 1) * change
            : idle;
        // Fades near the edges, so that lines never look cut.
        float middle = y + row.Height / 2;
        float edge = Math.Min(middle - TopBarHeight, _playerTop - middle);
        opacity *= Math.Clamp(edge / 90, 0, 1);
        using var brush = new SolidBrush(ToOpacity(opacity));
        using var sung = new SolidBrush(ToOpacity(1));
        var font = _canvas.GetFont(size, 1);
        int positionMs = LyricPositionMs;
        bool isSinging = false;
        foreach (var piece in row.Pieces)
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
            var state = _canvas.Graphics.Save();
            _canvas.Graphics.SetClip(
                new RectangleF(point.X - 2, point.Y - 4, 2 + piece.Width * sungPart, size * 1.6f),
                CombineMode.Intersect
            );
            DrawPiece(piece.Text, font, sung, point);
            _canvas.Graphics.Restore(state);
        }
        if (isSinging && _isPlaying && _motion.IsEnabled)
            RequestRepaint(new RectangleF(x - 4, y - 6, width + 8, row.Height + 12), WordFrameMs);
    }

    private void DrawPiece(string text, Font font, SolidBrush brush, PointF point) =>
        _canvas.DrawText(text, font, brush, new(point, SizeF.Empty), Canvas.TypographicFormat);

    private static Color ToOpacity(float opacity) => GetClearInk(opacity);
}
