namespace Aura;

/// <summary>Turns a cover into the soft light behind the interface.</summary>
internal static class CoverLight
{
    private const int GridSize = 8;
    private const float Saturation = 1.35f;

    // Brightest light allowed, so that white and grey text stay readable on any cover.
    private const float MaxLuminance = 92;

    // On a light background the opposite is needed: a soft tint under dark text.
    private const float MinTintLuminance = 222;
    private const float LightBackground = 250;

    internal enum Shape
    {
        /// <summary>From the top right corner, fading to the background.</summary>
        Corner,

        /// <summary>The whole window, stronger on the left, behind the cover.</summary>
        Full,
    }

    /// <summary>Average colours of the cover in a small grid, as red, green and blue.</summary>
    internal static float[,,] Sample(Bitmap cover, float intensity = 1)
    {
        using var small = new Bitmap(GridSize, GridSize);
        using (var graphics = Graphics.FromImage(small))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var edges = new ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY);
            graphics.DrawImage(
                cover,
                new Rectangle(0, 0, GridSize, GridSize),
                0,
                0,
                cover.Width,
                cover.Height,
                GraphicsUnit.Pixel,
                edges
            );
        }
        var grid = new float[GridSize, GridSize, 3];
        for (int row = 0; row < GridSize; row++)
        for (int column = 0; column < GridSize; column++)
        {
            var pixel = small.GetPixel(column, row);
            float luminance = GetLuminance(pixel.R, pixel.G, pixel.B);
            float Boost(float channel) =>
                Math.Clamp(luminance + (channel - luminance) * Saturation, 0, 255);
            float red = Boost(pixel.R);
            float green = Boost(pixel.G);
            float blue = Boost(pixel.B);
            if (IsLight)
            {
                // The grid keeps how much each channel goes down from the background.
                float boosted = GetLuminance(red, green, blue);
                float white = Math.Clamp((MinTintLuminance - boosted) / (255 - boosted), 0, 1);
                float Lower(float channel) =>
                    Math.Max(0, LightBackground - channel - (255 - channel) * white) * intensity;
                grid[row, column, 0] = Lower(red);
                grid[row, column, 1] = Lower(green);
                grid[row, column, 2] = Lower(blue);
                continue;
            }
            float scale =
                intensity * Math.Min(1, MaxLuminance / Math.Max(1, GetLuminance(red, green, blue)));
            grid[row, column, 0] = red * scale;
            grid[row, column, 1] = green * scale;
            grid[row, column, 2] = blue * scale;
        }
        return grid;
    }

    private static float GetLuminance(float red, float green, float blue) =>
        .299f * red + .587f * green + .114f * blue;

    /// <summary>Four weights of a cubic B-spline, which never shows the grid.</summary>
    internal static void SetWeights(float fraction, Span<float> weights)
    {
        float rest = 1 - fraction;
        weights[0] = rest * rest * rest / 6;
        weights[1] = (3 * fraction * fraction * fraction - 6 * fraction * fraction + 4) / 6;
        weights[2] = (3 * rest * rest * rest - 6 * rest * rest + 4) / 6;
        weights[3] = fraction * fraction * fraction / 6;
    }

    internal static float SmoothStep(float value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }

    private static float GetStrength(Shape shape, float x, float y) =>
        shape == Shape.Full
            ? 1 - .72f * SmoothStep((x - .2f) / .8f)
            : SmoothStep((x - .12f) / .88f) * (1 - SmoothStep(y / .96f));

    internal static Bitmap Render(float[,,] grid, int width, int height, Shape shape)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var data = bitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppPArgb
        );
        var line = new int[width];
        var columns = new float[GridSize, 3];
        Span<float> weights = stackalloc float[4];
        uint seed = 2463534242;
        for (int y = 0; y < height; y++)
        {
            float gridY = (float)y / height * (GridSize - 1);
            SetWeights(gridY - MathF.Floor(gridY), weights);
            for (int column = 0; column < GridSize; column++)
            for (int channel = 0; channel < 3; channel++)
            {
                float sum = 0;
                for (int i = 0; i < 4; i++)
                    sum +=
                        weights[i]
                        * grid[Math.Clamp((int)gridY - 1 + i, 0, GridSize - 1), column, channel];
                columns[column, channel] = sum;
            }
            for (int x = 0; x < width; x++)
            {
                float gridX = (float)x / width * (GridSize - 1);
                SetWeights(gridX - MathF.Floor(gridX), weights);
                float strength = GetStrength(shape, (float)x / width, (float)y / height);
                // A little noise hides the bands that dark gradients show on screens.
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                float noise = (seed & 1023) / 1023f;
                int color = 255;
                for (int channel = 0; channel < 3; channel++)
                {
                    float sum = 0;
                    for (int i = 0; i < 4; i++)
                        sum +=
                            weights[i]
                            * columns[Math.Clamp((int)gridX - 1 + i, 0, GridSize - 1), channel];
                    float level = sum * strength + noise;
                    if (IsLight)
                        level = Math.Max(0, LightBackground + 2 * noise - level);
                    color = color << 8 | Math.Min(255, (int)level);
                }
                line[x] = color;
            }
            Marshal.Copy(line, 0, IntPtr.Add(data.Scan0, y * data.Stride), width);
        }
        bitmap.UnlockBits(data);
        return bitmap;
    }
}
