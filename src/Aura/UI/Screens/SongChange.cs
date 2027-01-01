namespace Aura;

/// <summary>
/// Shows the next song while the current one ends: its cover grows from a corner of the current
/// one and its colours arrive little by little. Spotify does not say when it mixes two songs, so
/// this follows the end of the song, which is also where the fade of Aura is.
/// </summary>
internal sealed class SongChange(MainWindow window) : AppScreen(window)
{
    /// <summary>As long as the longest fade.</summary>
    private const int LengthMs = 8000;
    private const int FinishMs = 420;

    /// <summary>Part of the cover that the next one takes before its song starts.</summary>
    private const float LargestPart = .46f;
    private const float LargestBlend = .6f;

    private string _trackId = "";
    private string _cover = "";
    private string _previousCover = "";
    private float _startPart;
    private long _finishAt;
    private string _paletteSource = "";
    private (int Main, int Second) _palette;

    /// <summary>The song that is about to start, or null.</summary>
    internal Song Next { get; private set; }

    /// <summary>From 0 to 1 at the end of the song.</summary>
    internal float Amount { get; private set; }

    /// <summary>The next song started, and its cover grows to its whole size.</summary>
    internal bool IsFinishing => _finishAt != 0 && Motion.IsEnabled && NowMs - _finishAt < FinishMs;

    /// <summary>Called once before each drawing, so that everything in it agrees.</summary>
    internal void Update()
    {
        var current = Player.CurrentTrack;
        // While the next one is not known yet, everything stays as it was.
        if (current == null)
            return;
        if (current.Id != _trackId)
        {
            // Another song means that the user chose it, and the usual change is enough.
            bool hasArrived = Amount > 0 && Next?.Id == current.Id;
            _previousCover = _cover;
            _startPart = Amount * LargestPart;
            _finishAt = hasArrived ? NowMs : 0;
            _trackId = current.Id;
            if (hasArrived)
                Motion.Animate(FinishMs);
        }
        _cover = current.Cover;
        Next = FindNext(current);
        Amount = Next == null ? 0 : GetAmount(Player.ProgressMs, current.Duration);
        if (Next != null && Amount > 0)
        {
            Window.CoverStore.Request(Next.Cover);
            Window.CoverStore.VisibleCovers.Add(Next.Cover);
        }
    }

    private Song FindNext(Song current) =>
        (Motion.IsEnabled || IsTestMode)
        && Player.Upcoming.Count > 0
        && Player.RepeatMode != 2
        && Player.SleepMinutes != Player.SleepAfterTrack
        && Player.Upcoming[0].Id != current.Id
            ? Player.Upcoming[0]
            : null;

    internal static float GetAmount(int positionMs, int durationMs)
    {
        // A very short song keeps most of its time for itself.
        float length = Math.Min(LengthMs, durationMs / 3f);
        return length <= 0
            ? 0
            : CoverLight.SmoothStep(Math.Clamp(1 - (durationMs - positionMs) / length, 0, 1));
    }

    /// <summary>Draws the cover of the song that plays, with the next one over it.</summary>
    internal void DrawCovers(float x, float y, float size)
    {
        float finish = _finishAt == 0 ? 1 : Motion.GetProgress(_finishAt, FinishMs);
        if (finish < 1)
        {
            DrawCover(_previousCover, x, y, size);
            DrawCard(_cover, x, y, size, _startPart + (1 - _startPart) * finish);
            return;
        }
        DrawCover(_cover, x, y, size);
        if (Amount > 0)
            DrawCard(Next.Cover, x, y, size, LargestPart * Amount);
    }

    private void DrawCard(string cover, float x, float y, float size, float part)
    {
        float side = size * part;
        // At first it is only some pixels, where a cover cannot be seen.
        if (side < 4)
            return;
        float left = x + size - side;
        float top = y + size - side;
        // The edge tells apart two covers of the same colour.
        float edge = part < 1 ? Math.Max(1, size * .008f) : 0;
        Canvas.FillShape(
            left - edge,
            top - edge,
            side + edge,
            side + edge,
            Color.FromArgb(150, Color.Black),
            GetCoverRadius(side)
        );
        DrawCover(cover, left, top, side);
    }

    /// <summary>"Up next", under the artist in Now playing.</summary>
    internal void DrawName(float x, float y, float width, float size)
    {
        if (Amount <= 0)
            return;
        float opacity = Math.Min(1, Amount * 6);
        Canvas.DrawLabel(
            Translate("Up next") + "   ·   " + Next.Title + "   ·   " + Next.PrimaryArtist,
            x,
            y,
            width,
            size * 1.5f,
            size,
            BlendRgb(BackgroundColor, MutedColor, opacity)
        );
    }

    /// <summary>The colours of the cover on their way to those of the next one.</summary>
    internal (int Main, int Second) Blend((int Main, int Second) colors)
    {
        if (
            Amount <= 0
            || string.IsNullOrEmpty(Next.Cover)
            || !Window.CoverStore.Pictures.TryGetValue(Next.Cover, out var cover)
        )
            return colors;
        if (_paletteSource != Next.Cover)
        {
            _paletteSource = Next.Cover;
            _palette = Backdrop.ReadCoverColors(cover);
        }
        return (
            BlendRgb(colors.Main, _palette.Main, Amount * LargestBlend),
            BlendRgb(colors.Second, _palette.Second, Amount * LargestBlend)
        );
    }
}
