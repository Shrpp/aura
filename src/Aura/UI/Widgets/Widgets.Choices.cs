namespace Aura;

/// <summary>Switches and groups of options, whose parts slide to their new place.</summary>
internal sealed partial class Widgets
{
    private const int GlideMs = 240;

    private readonly record struct Glide(float From, float To, long StartedAt);

    private readonly Dictionary<string, Glide> _glides = [];

    /// <summary>
    /// A value that travels to its goal instead of jumping. The first time it is already there.
    /// </summary>
    /// <param name="key">Which value it is. Each one on screen needs its own.</param>
    internal float GlideTo(string key, float goal)
    {
        if (!motion.IsEnabled || !_glides.TryGetValue(key, out var glide))
        {
            _glides[key] = new(goal, goal, 0);
            return goal;
        }
        float progress = motion.GetProgress(glide.StartedAt, GlideMs);
        float current = glide.From + (glide.To - glide.From) * progress;
        if (goal != glide.To)
        {
            _glides[key] = new(current, goal, NowMs);
            motion.Animate(GlideMs + 40);
        }
        return current;
    }

    /// <summary>Puts a value somewhere at once, while the pointer moves it.</summary>
    private void HoldGlide(string key, float value) => _glides[key] = new(value, value, 0);

    /// <summary>Another page starts with everything in place.</summary>
    internal void ForgetGlides() => _glides.Clear();

    internal const float SwitchWidth = 44;

    /// <summary>It has no area of its own, because its whole row can be pressed.</summary>
    /// <param name="hover">From 0 to 1, how much the pointer is over the row.</param>
    internal void DrawSwitch(string key, float x, float middle, bool isOn, float hover)
    {
        const float height = 24;
        const float knob = 16;
        float on = GlideTo(key, isOn ? 1 : 0);
        float top = middle - height / 2;
        int off = BlendRgb(Shade(0x3a3a3a), Shade(0x525252), hover);
        canvas.FillRoundedRect(
            x,
            top,
            SwitchWidth,
            height,
            BlendRgb(off, InkColor, on),
            height / 2
        );
        // It stretches while it travels, like something that is pushed.
        float stretch = 6 * MathF.Sin(on * MathF.PI);
        float left = x + 4 + (SwitchWidth - knob - 8) * on - stretch / 2;
        int color = BlendRgb(Shade(0xd8d8d8), BackgroundColor, on);
        canvas.FillRoundedRect(left, middle - knob / 2, knob + stretch, knob, color, knob / 2);
    }

    internal float MeasureSegments(IReadOnlyList<string> names)
    {
        const float padding = 14;
        return names.Sum(name => canvas.MeasureText(name, 14, 1) + 2 * padding) + 6;
    }

    /// <summary>Several options in one bar. The chosen one has a thumb that slides.</summary>
    internal void DrawSegments(
        string key,
        float x,
        float y,
        IReadOnlyList<string> names,
        int selected,
        Action<int> change
    )
    {
        const float height = 36;
        const float padding = 14;
        const float edge = 3;
        float width = MeasureSegments(names);
        canvas.FillGlass(x, y, width, height, .08f, ControlRadius);
        float[] widths = [.. names.Select(name => canvas.MeasureText(name, 14, 1) + 2 * padding)];
        if (selected >= 0)
        {
            float thumbLeft = GlideTo(key + "/left", widths.Take(selected).Sum());
            float thumbWidth = GlideTo(key + "/width", widths[selected]);
            canvas.FillRoundedRect(
                x + edge + thumbLeft,
                y + edge,
                thumbWidth,
                height - 2 * edge,
                InkColor,
                ControlRadius - edge
            );
        }
        float left = x + edge;
        for (int i = 0; i < names.Count; i++)
        {
            int index = i;
            bool isHovered = AddHitArea(left, y, widths[i], height, () => change(index));
            float chosen = GlideTo(key + "/" + i, i == selected ? 1 : 0);
            int rest = BlendRgb(MutedColor, InkColor, GetHoverAmount(isHovered));
            canvas.DrawLabel(
                names[i],
                left,
                y,
                widths[i],
                height,
                14,
                BlendRgb(rest, BackgroundColor, chosen),
                1,
                1
            );
            left += widths[i];
        }
    }
}
