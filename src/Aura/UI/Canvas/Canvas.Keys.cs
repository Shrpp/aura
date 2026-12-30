namespace Aura;

/// <summary>Shortcuts drawn as the keys of a keyboard.</summary>
internal sealed partial class Canvas
{
    internal const float KeySize = 24;
    private const float KeyGap = 5;
    private const float KeyChoiceGap = 16;
    private const string KeyChoice = "  /  ";

    private float MeasureKey(string key, float size) =>
        MathF.Ceiling(Math.Max(size, MeasureText(key, size * .52f, 1) + size * .62f));

    /// <param name="keys">Keys separated by spaces, and combinations by <see cref="KeyChoice"/>.</param>
    internal float MeasureKeys(string keys, float size = KeySize)
    {
        float width = 0;
        foreach (string combination in keys.Split(KeyChoice))
        {
            string[] caps = combination.Split(' ');
            width += width > 0 ? KeyChoiceGap : 0;
            width += caps.Sum(key => MeasureKey(key, size)) + (caps.Length - 1) * KeyGap;
        }
        return width;
    }

    internal void DrawKeys(string keys, float right, float middle, float size = KeySize)
    {
        float x = right - MeasureKeys(keys, size);
        foreach (string combination in keys.Split(KeyChoice))
        {
            foreach (string key in combination.Split(' '))
            {
                float width = MeasureKey(key, size);
                DrawKey(key, x, middle - size / 2, width, size);
                x += width + KeyGap;
            }
            x += KeyChoiceGap - KeyGap;
        }
    }

    private void DrawKey(string key, float x, float y, float width, float size)
    {
        float radius = size * .27f;
        // The edge that shows below gives the key its height.
        FillRoundedRect(x, y, width, size, Shade(0x4a4a4a), radius);
        FillRoundedRect(x, y, width, size - 2, Shade(0x2c2c2c), radius);
        DrawLabel(key, x, y - 1, width, size, size * .52f, InkColor, 1, 1);
    }
}
