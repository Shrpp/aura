using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>
/// The icons of Aura, made of halos and bars like its mark. They are drawn on a square of
/// 24 units with one thick line.
/// </summary>
internal static class IconShapes
{
    private const float GridSize = 24;
    private const float UsualLineWidth = 2.3f;

    private static readonly Dictionary<string, Shape> _shapes = new()
    {
        [Icons.Add] = new Shape().Line(12, 4, 12, 20).Line(4, 12, 20, 12),
        [Icons.Album] = new Shape().Halo(12, 12, 8.5f).Dot(12, 12, 2.6f),
        // It is drawn small, where the usual line looks too thin.
        [Icons.Back] = new Shape(3.2f).Line(20, 12, 4, 12).Line(11, 5, 4, 12, 11, 19),
        [Icons.CheckMark] = new Shape().Line(4, 12.5f, 9.5f, 18, 20, 6.5f),
        [Icons.ChevronDown] = new Shape().Line(4, 8, 12, 16, 20, 8),
        [Icons.ChevronUp] = new Shape().Line(4, 16, 12, 8, 20, 16),
        [Icons.Close] = new Shape().Line(3, 3, 21, 21).Line(21, 3, 3, 21),
        [Icons.Contrast] = new Shape().Halo(12, 12, 8.5f).HalfDisc(12, 12, 8.5f),
        [Icons.Computer] = new Shape()
            .Line(3.5f, 5, 20.5f, 5, 20.5f, 16, 3.5f, 16, 3.5f, 5, 20.5f, 5)
            .Line(8, 20.5f, 16, 20.5f),
        [Icons.Delete] = new Shape()
            .Line(4, 6.5f, 20, 6.5f)
            .Line(9, 6, 9, 3, 15, 3, 15, 6)
            .Line(6.5f, 7, 7.5f, 20.5f, 16.5f, 20.5f, 17.5f, 7),
        [Icons.Devices] = new Shape()
            .Line(5.5f, 3, 18.5f, 3, 18.5f, 21, 5.5f, 21, 5.5f, 3, 18.5f, 3)
            .Halo(12, 14.5f, 3)
            .Dot(12, 7.3f, 1.4f),
        [Icons.Phone] = new Shape()
            .Line(7, 2.5f, 17, 2.5f, 17, 21.5f, 7, 21.5f, 7, 2.5f, 17, 2.5f)
            .Line(11, 18, 13, 18),
        [Icons.Edit] = new Shape()
            .Line(4, 20, 5, 15, 16, 4, 20, 8, 9, 19, 4, 20, 5, 15)
            .Line(13, 7, 17, 11),
        [Icons.Exit] = new Shape().Line(5.5f, 5.5f, 18.5f, 18.5f).Line(18.5f, 5.5f, 5.5f, 18.5f),
        [Icons.ExitFullScreen] = new Shape()
            .Line(9, 4, 9, 9, 4, 9)
            .Line(15, 4, 15, 9, 20, 9)
            .Line(9, 20, 9, 15, 4, 15)
            .Line(15, 20, 15, 15, 20, 15),
        [Icons.Forward] = new Shape().Line(4, 12, 20, 12).Line(13, 5, 20, 12, 13, 19),
        [Icons.FullScreen] = new Shape()
            .Line(4, 9, 4, 4, 9, 4)
            .Line(15, 4, 20, 4, 20, 9)
            .Line(4, 15, 4, 20, 9, 20)
            .Line(15, 20, 20, 20, 20, 15),
        [Icons.Grid] = new Shape()
            .Solid(4.5f, 4.5f, 9, 4.5f, 9, 9, 4.5f, 9)
            .Solid(15, 4.5f, 19.5f, 4.5f, 19.5f, 9, 15, 9)
            .Solid(4.5f, 15, 9, 15, 9, 19.5f, 4.5f, 19.5f)
            .Solid(15, 15, 19.5f, 15, 19.5f, 19.5f, 15, 19.5f),
        [Icons.Home] = new Shape()
            .Line(3.5f, 11.5f, 12, 4, 20.5f, 11.5f)
            .Line(6, 10, 6, 20, 18, 20, 18, 10),
        // Two open halos joined by a bar.
        [Icons.Link] = new Shape()
            .Arc(7.5f, 12, 4.5f, 50, 260)
            .Arc(16.5f, 12, 4.5f, 230, 260)
            .Line(8.5f, 12, 15.5f, 12),
        [Icons.List] = new Shape()
            .Line(4, 5.5f, 20, 5.5f)
            .Line(4, 12, 20, 12)
            .Line(4, 18.5f, 20, 18.5f),
        [Icons.SaveList] = new Shape()
            .Line(4, 6, 20, 6)
            .Line(4, 12, 11, 12)
            .Line(4, 18, 11, 18)
            .Line(17, 11, 17, 21)
            .Line(12.5f, 16, 21.5f, 16),
        [Icons.Heart] = new Shape().Heart(isFilled: false),
        [Icons.HeartFilled] = new Shape().Heart(isFilled: true),
        [Icons.Info] = new Shape().Halo(12, 12, 8.5f).Line(12, 11.5f, 12, 16).Dot(12, 7.8f, 1.4f),
        [Icons.Keyboard] = new Shape()
            .Line(2.5f, 6, 21.5f, 6, 21.5f, 18, 2.5f, 18, 2.5f, 6, 21.5f, 6)
            .Dot(7, 10, 1.2f)
            .Dot(12, 10, 1.2f)
            .Dot(17, 10, 1.2f)
            .Line(8, 14.3f, 16, 14.3f),
        [Icons.Language] = new Shape(2)
            .Halo(12, 12, 8.5f)
            .Line(3.5f, 12, 20.5f, 12)
            .Curve(12, 3.5f, 7, 8, 7, 16, 12, 20.5f)
            .Curve(12, 3.5f, 17, 8, 17, 16, 12, 20.5f),
        [Icons.Library] = new Shape()
            .Line(4.5f, 4, 4.5f, 20)
            .Line(10.5f, 4, 10.5f, 20)
            .Line(15.5f, 4.5f, 20, 19.5f),
        // The halo of the song that sounds, with the marks of a target.
        [Icons.Locate] = new Shape()
            .Halo(12, 12, 6)
            .Dot(12, 12, 2)
            .Line(12, 2.5f, 12, 5)
            .Line(12, 19, 12, 21.5f)
            .Line(2.5f, 12, 5, 12)
            .Line(19, 12, 21.5f, 12),
        [Icons.Mail] = new Shape()
            .Line(3, 5.5f, 21, 5.5f, 21, 18.5f, 3, 18.5f, 3, 5.5f, 21, 5.5f)
            .Line(4, 7, 12, 13, 20, 7),
        [Icons.Maximize] = new Shape().Line(3, 3, 21, 3, 21, 21, 3, 21, 3, 3, 21, 3),
        [Icons.Minimize] = new Shape().Line(3, 12, 21, 12),
        [Icons.Restore] = new Shape()
            .Line(3, 8, 16, 8, 16, 21, 3, 21, 3, 8, 16, 8)
            .Line(8, 3, 21, 3, 21, 16),
        [Icons.Warning] = new Shape()
            .Line(12, 3.5f, 21.5f, 20.5f, 2.5f, 20.5f, 12, 3.5f, 21.5f, 20.5f)
            .Line(12, 10, 12, 14)
            .Dot(12, 17.3f, 1.3f),
        [Icons.Microphone] = new Shape().Capsule().Arc(12, 11, 7, 0, 180).Line(12, 18, 12, 21.5f),
        [Icons.MiniPlayer] = new Shape()
            .Line(11, 18.5f, 3.5f, 18.5f, 3.5f, 5, 20.5f, 5, 20.5f, 9.5f)
            .Solid(15.5f, 14.5f, 20.5f, 14.5f, 20.5f, 18.5f, 15.5f, 18.5f),
        [Icons.More] = new Shape().Dot(5, 12, 2).Dot(12, 12, 2).Dot(19, 12, 2),
        [Icons.MoveDown] = new Shape().Line(12, 4, 12, 20).Line(5, 13, 12, 20, 19, 13),
        [Icons.MoveUp] = new Shape().Line(12, 20, 12, 4).Line(5, 11, 12, 4, 19, 11),
        [Icons.MusicNote] = new Shape().Halo(8, 17, 3.3f).Line(11.3f, 17, 11.3f, 4, 18, 7),
        [Icons.Muted] = new Shape()
            .Speaker()
            .Line(16.5f, 9.5f, 21.5f, 14.5f)
            .Line(21.5f, 9.5f, 16.5f, 14.5f),
        [Icons.Next] = new Shape().Solid(5, 5.5f, 14.5f, 12, 5, 18.5f).Line(19.5f, 5, 19.5f, 19),
        [Icons.Offline] = new Shape()
            .Arc(12, 19, 13, 225, 90)
            .Arc(12, 19, 7, 225, 90)
            .Dot(12, 19, 1.8f)
            .Line(4, 3.5f, 20, 20.5f),
        [Icons.OpenOutside] = new Shape()
            .Line(10, 5, 4.5f, 5, 4.5f, 19.5f, 19, 19.5f, 19, 14)
            .Line(14, 4, 20, 4, 20, 10)
            .Line(20, 4, 11.5f, 12.5f),
        [Icons.Pause] = new Shape().Line(8, 5, 8, 19).Line(16, 5, 16, 19),
        [Icons.Person] = new Shape().Halo(12, 8, 4).Arc(12, 21, 7.5f, 180, 180),
        [Icons.Play] = new Shape().Solid(7, 5, 18.5f, 12, 7, 19),
        [Icons.Previous] = new Shape().Solid(19, 5.5f, 9.5f, 12, 19, 18.5f).Line(4.5f, 5, 4.5f, 19),
        // The songs that wait, and the halo of the one that sounds.
        [Icons.Queue] = new Shape()
            .Line(3.5f, 5.5f, 20.5f, 5.5f)
            .Line(3.5f, 12, 11, 12)
            .Line(3.5f, 18.5f, 9, 18.5f)
            .Halo(17, 16, 3.7f),
        [Icons.Refresh] = new Shape().Arc(12, 12, 8, 0, 300).Line(16.5f, 1.8f, 16.5f, 5.6f, 12, 6),
        [Icons.Remove] = new Shape().Line(4, 12, 20, 12),
        [Icons.Repeat] = new Shape().Loop(),
        [Icons.RepeatOne] = new Shape().Loop().Line(12, 10.8f, 12, 13.2f),
        [Icons.Search] = new Shape().Halo(10.5f, 10.5f, 6.5f).Line(15.5f, 15.5f, 20.5f, 20.5f),
        [Icons.Shuffle] = new Shape()
            .Curve(3, 7, 11, 7, 11, 17, 20, 17)
            .Curve(3, 17, 11, 17, 11, 7, 20, 7)
            .Line(17.5f, 4, 20.5f, 7, 17.5f, 10)
            .Line(17.5f, 14, 20.5f, 17, 17.5f, 20),
        // Three bars of sound with their knobs.
        [Icons.Sliders] = new Shape()
            .Line(5, 4, 5, 20)
            .Line(12, 4, 12, 20)
            .Line(19, 4, 19, 20)
            .Dot(5, 14.5f, 3)
            .Dot(12, 8.5f, 3)
            .Dot(19, 13, 3),
        [Icons.Star] = new Shape(2).Line([
            .. Enumerable
                .Range(0, 12)
                .SelectMany(i =>
                {
                    float radius = i % 2 == 0 ? 9.5f : 4.2f;
                    float angle = i * MathF.PI / 5;
                    return new[]
                    {
                        12 + radius * MathF.Sin(angle),
                        12.6f - radius * MathF.Cos(angle),
                    };
                }),
        ]),
        [Icons.Volume] = new Shape()
            .Speaker()
            .Arc(12, 12, 4.2f, -45, 90)
            .Arc(12, 12, 8.8f, -45, 90),
    };

    /// <returns>False when nobody drew that icon.</returns>
    public static bool TryDraw(
        Graphics graphics,
        string icon,
        float centerX,
        float centerY,
        float size,
        Color color
    )
    {
        if (!_shapes.TryGetValue(icon, out var shape))
            return false;
        // The shapes keep a margin inside their square, unlike the symbols of the font.
        float scale = size * 1.14f / GridSize;
        var state = graphics.Save();
        graphics.TranslateTransform(centerX, centerY);
        graphics.ScaleTransform(scale, scale);
        graphics.TranslateTransform(-GridSize / 2, -GridSize / 2);
        using var pen = new Pen(color, shape.LineWidth)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round,
        };
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, shape.Filled);
        graphics.DrawPath(pen, shape.Outline);
        graphics.Restore(state);
        return true;
    }

    private sealed class Shape(float lineWidth = UsualLineWidth)
    {
        public readonly float LineWidth = lineWidth;
        public readonly GraphicsPath Outline = new();
        public readonly GraphicsPath Filled = new();

        /// <summary>A line through several points, written as x and y in turn.</summary>
        public Shape Line(params float[] coordinates)
        {
            Outline.StartFigure();
            Outline.AddLines(ToPoints(coordinates));
            return this;
        }

        public Shape Halo(float x, float y, float radius)
        {
            Outline.AddEllipse(x - radius, y - radius, 2 * radius, 2 * radius);
            return this;
        }

        public Shape HalfDisc(float centerX, float centerY, float radius)
        {
            Filled.AddArc(centerX - radius, centerY - radius, 2 * radius, 2 * radius, -90, 180);
            Filled.CloseFigure();
            return this;
        }

        public Shape Dot(float x, float y, float radius)
        {
            Filled.AddEllipse(x - radius, y - radius, 2 * radius, 2 * radius);
            return this;
        }

        public Shape Arc(float x, float y, float radius, float start, float sweep)
        {
            Outline.StartFigure();
            Outline.AddArc(x - radius, y - radius, 2 * radius, 2 * radius, start, sweep);
            return this;
        }

        public Shape Curve(params float[] coordinates)
        {
            Outline.StartFigure();
            Outline.AddBeziers(ToPoints(coordinates));
            return this;
        }

        /// <summary>A full shape. Its outline is drawn as well, which rounds the corners.</summary>
        public Shape Solid(params float[] coordinates)
        {
            Filled.AddPolygon(ToPoints(coordinates));
            Outline.AddPolygon(ToPoints(coordinates));
            return this;
        }

        /// <summary>The head of the microphone.</summary>
        public Shape Capsule()
        {
            Filled.AddArc(8.7f, 2, 6.6f, 6.6f, 180, 180);
            Filled.AddArc(8.7f, 7.7f, 6.6f, 6.6f, 0, 180);
            Filled.CloseFigure();
            return this;
        }

        public Shape Speaker() =>
            Solid(3.5f, 9.8f, 6.5f, 9.8f, 10.5f, 6, 10.5f, 18, 6.5f, 14.2f, 3.5f, 14.2f);

        public Shape Loop() =>
            Curve(3.5f, 12, 3.5f, 8, 5.5f, 6.5f, 9, 6.5f)
                .Line(9, 6.5f, 20, 6.5f)
                .Line(17, 3.5f, 20, 6.5f, 17, 9.5f)
                .Curve(20.5f, 12, 20.5f, 16, 18.5f, 17.5f, 15, 17.5f)
                .Line(15, 17.5f, 4, 17.5f)
                .Line(7, 14.5f, 4, 17.5f, 7, 20.5f);

        public Shape Heart(bool isFilled)
        {
            var points = ToPoints([
                12,
                20.5f,
                7,
                16.5f,
                2.8f,
                13,
                2.8f,
                8.7f,
                2.8f,
                3.2f,
                9.5f,
                2.2f,
                12,
                7,
                14.5f,
                2.2f,
                21.2f,
                3.2f,
                21.2f,
                8.7f,
                21.2f,
                13,
                17,
                16.5f,
                12,
                20.5f,
            ]);
            Outline.AddBeziers(points);
            Outline.CloseFigure();
            if (isFilled)
                Filled.AddBeziers(points);
            return this;
        }

        private static PointF[] ToPoints(float[] coordinates) =>
            [.. coordinates.Chunk(2).Select(pair => new PointF(pair[0], pair[1]))];
    }
}
