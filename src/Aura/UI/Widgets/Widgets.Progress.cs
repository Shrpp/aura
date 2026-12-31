namespace Aura;

/// <summary>Signs that something is happening or has just finished.</summary>
internal sealed partial class Widgets
{
    internal void DrawSpinner(float centerX, float centerY, float size, int color)
    {
        var area = new RectangleF(centerX - size / 2, centerY - size / 2, size, size);
        using var track = new Pen(Color.FromArgb(46, ToColor(color)), 2.6f);
        canvas.Graphics.DrawEllipse(track, area);
        using var arc = new Pen(ToColor(color), 2.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        // Without animations it stays still.
        float turn = motion.IsEnabled ? Motion.NowMs % 900 * .4f : 0;
        canvas.Graphics.DrawArc(arc, area, turn - 90, 100);
        motion.Animate(60);
    }

    /// <summary>A check mark that is written from left to right.</summary>
    /// <param name="progress">How much of the line is there, from 0 to 1.</param>
    internal void DrawCheckStroke(
        float centerX,
        float centerY,
        float size,
        Color color,
        float progress
    )
    {
        if (progress <= 0)
            return;
        var start = new PointF(centerX - .42f * size, centerY + .04f * size);
        var corner = new PointF(centerX - .12f * size, centerY + .33f * size);
        var end = new PointF(centerX + .44f * size, centerY - .32f * size);
        // The first stroke is about a third of the line.
        const float cornerAt = .33f;
        List<PointF> points = [start, MoveTowards(start, corner, progress / cornerAt)];
        if (progress > cornerAt)
            points.Add(MoveTowards(corner, end, (progress - cornerAt) / (1 - cornerAt)));
        using var pen = new Pen(color, 2.8f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        canvas.Graphics.DrawLines(pen, points.ToArray());
    }

    private static PointF MoveTowards(PointF from, PointF to, float amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return new(from.X + (to.X - from.X) * amount, from.Y + (to.Y - from.Y) * amount);
    }
}
