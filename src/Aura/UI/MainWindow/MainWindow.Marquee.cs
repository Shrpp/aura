namespace Aura;

internal sealed partial class MainWindow
{
    private readonly TitleMarquee[] _titleMarquees = Enum.GetValues<MarqueeSlot>()
        .Select(_ => new TitleMarquee())
        .ToArray();
    private readonly System.Windows.Forms.Timer _titleTimer = new() { Interval = 32 };
    private readonly List<RectangleF> _repaintAreas = [];
    private int _nextTitleFrameMs;
    private long _titleFrameAt;

    private enum MarqueeSlot
    {
        Player,
        Mini,
        NowPlaying,
        Overlay,
        HoveredRow,
    }

    private sealed class TitleMarquee
    {
        public string TrackId;
        public string Text;
        public float FontSize;
        public float TextWidth;
        public int Weight;
        public long StartedAt;
        public RectangleF Bounds;
        public bool IsVisible;
        public bool IsScrolling;
    }

    private void InitializeTitles()
    {
        _titleTimer.Tick += (s, e) =>
        {
            _titleTimer.Stop();
            if (!_animationsEnabled || IsDisposed || WindowState == FormWindowState.Minimized)
                return;
            foreach (var b in _repaintAreas)
                Invalidate(
                    new Rectangle(
                        _canvas.ToPixels(b.X) - 1,
                        _canvas.ToPixels(b.Y) - 1,
                        _canvas.ToPixels(b.Width) + 3,
                        _canvas.ToPixels(b.Height) + 3
                    )
                );
        };
    }

    /// <summary>Repaints only one area after a while, for small movements that never end.</summary>
    private void RequestRepaint(RectangleF area, int delayMs)
    {
        _repaintAreas.Add(area);
        _nextTitleFrameMs = Math.Min(_nextTitleFrameMs, Math.Max(16, delayMs));
    }

    private void BeginTitleFrame()
    {
        _titleFrameAt = NowMs;
        _nextTitleFrameMs = int.MaxValue;
        _repaintAreas.Clear();
        foreach (TitleMarquee marquee in _titleMarquees)
            marquee.IsVisible = false;
    }

    private void EndTitleFrame()
    {
        foreach (TitleMarquee marquee in _titleMarquees)
            if (!marquee.IsVisible)
            {
                marquee.StartedAt = 0;
                marquee.IsScrolling = false;
            }
        if (
            _nextTitleFrameMs == int.MaxValue
            || _isTestMode
            || !_animationsEnabled
            || WindowState == FormWindowState.Minimized
        )
        {
            _titleTimer.Stop();
            return;
        }
        if (!_titleTimer.Enabled || _titleTimer.Interval > _nextTitleFrameMs)
        {
            _titleTimer.Interval = _nextTitleFrameMs;
            _titleTimer.Start();
        }
    }

    private static (float shift, int wait) GetMarqueeOffset(
        long elapsed,
        float length,
        float width,
        float size
    )
    {
        if (length <= width)
            return (0, int.MaxValue);
        // Pause briefly at both ends. The second copy of the title
        // enters from the right before the first one leaves.
        float speed = Math.Clamp(size * 2.15f, 32, 58) / 1000f;
        int travel = (int)Math.Ceiling((length - width) / speed);
        int loop = (int)Math.Ceiling((width + GetMarqueeGap(size)) / speed);
        int time = (int)(Math.Max(0, elapsed) % (1100 + travel + 900 + loop));
        if (time < 1100)
            return (0, 1100 - time);
        time -= 1100;
        if (time < travel)
            return (time * speed, 32);
        time -= travel;
        if (time < 900)
            return (length - width, 900 - time);
        return (length - width + (time - 900) * speed, 32);
    }

    private static float GetMarqueeGap(float size) => Math.Max(34, size * 2.1f);

    private void DrawSongTitle(
        MarqueeSlot spot,
        Song track,
        float x,
        float y,
        float width,
        float height,
        float size,
        int color,
        int weight = 1,
        bool reveal = true
    )
    {
        if (track == null || width <= 0)
            return;
        string text = track.Title;
        if (
            !_animationsEnabled
            || !reveal
            || (
                _overlay != Overlay.None
                && spot != MarqueeSlot.Overlay
                && spot != MarqueeSlot.Player
            )
        )
        {
            _canvas.DrawLabel(text, x, y, width, height, size, color, weight);
            return;
        }
        TitleMarquee marquee = _titleMarquees[(int)spot];
        marquee.IsVisible = true;
        if (
            marquee.TrackId != track.Id
            || marquee.Text != text
            || marquee.FontSize != size
            || marquee.Weight != weight
        )
        {
            marquee.TrackId = track.Id;
            marquee.Text = text;
            marquee.FontSize = size;
            marquee.Weight = weight;
            marquee.TextWidth = MathF.Ceiling(_canvas.MeasureText(text, size, weight)) + 2;
            marquee.StartedAt = 0;
        }
        if (marquee.StartedAt == 0 || Math.Abs(marquee.Bounds.Width - width) > 12)
            marquee.StartedAt = _titleFrameAt;
        marquee.Bounds = new RectangleF(x, y, width, height);
        marquee.IsScrolling = marquee.TextWidth > width;
        if (!marquee.IsScrolling)
        {
            _canvas.DrawLabel(text, x, y, width, height, size, color, weight);
            return;
        }
        var (shift, wait) = GetMarqueeOffset(
            _titleFrameAt - marquee.StartedAt,
            marquee.TextWidth,
            width,
            size
        );
        RequestRepaint(marquee.Bounds, wait);
        var state = _canvas.Graphics.Save();
        try
        {
            _canvas.Graphics.SetClip(marquee.Bounds, CombineMode.Intersect);
            _canvas.DrawLabel(text, x - shift, y, marquee.TextWidth, height, size, color, weight);
            float next = marquee.TextWidth + GetMarqueeGap(size) - shift;
            if (next < width)
                _canvas.DrawLabel(
                    text,
                    x + next,
                    y,
                    marquee.TextWidth,
                    height,
                    size,
                    color,
                    weight
                );
        }
        finally
        {
            _canvas.Graphics.Restore(state);
        }
    }
}
