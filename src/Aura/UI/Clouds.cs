using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Aura;

/// <summary>
/// Clouds of two colours that form and come apart without end. They are made on a small grid and
/// then enlarged, which is quick and also makes them soft.
/// </summary>
/// <param name="columns">Width of the grid.</param>
/// <param name="count">How many clouds fit from side to side, more or less.</param>
internal sealed class Clouds(int columns, float count) : IDisposable
{
    /// <summary>Violet and rose, while nothing plays.</summary>
    internal static readonly (int Main, int Second) RestColors = (0x6a2bd9, 0xe0346b);

    /// <summary>
    /// Windows rounds it up to 31 ms, two steps of its clock. That is 32 frames per second, where
    /// the movement already looks continuous. With 33 it would be three steps and 21 frames.
    /// </summary>
    internal const int FrameMs = 30;

    private const int Channels = 4;

    private int[] _grid = [];
    private Vector128<float>[] _tones = [];

    /// <summary>Each row of the grid with its final width, and 256 steps between two tones.</summary>
    private ushort[] _wide = [];
    private ushort[] _grain = [];
    private int[] _line = [];
    private const int StripHeight = 64;
    private Bitmap _strip;
    private Size _size;
    private int _rows;

    internal Bitmap Picture { get; private set; }

    /// <summary>The colours of a cover, lively and dark enough to have white over them.</summary>
    internal static (int Main, int Second) Prepare((int Main, int Second) colors) =>
        (Deepen(Enliven(colors.Main)), Deepen(Enliven(colors.Second)));

    /// <param name="tone">Changes a colour according to its place, from 0 to 1.</param>
    internal void Render(
        int width,
        int height,
        float seconds,
        (int Main, int Second) colors,
        Func<int, float, int> tone = null
    )
    {
        if (Picture?.Width != width || Picture.Height != height)
        {
            Picture?.Dispose();
            Picture = new(width, height, PixelFormat.Format32bppPArgb);
        }
        Compute(width, height, seconds, colors, tone);
        Enlarge(Picture, 0);
    }

    /// <summary>Whether there is something to draw in strips.</summary>
    internal bool IsComputed => _wide.Length > 0;

    /// <summary>Prepares a frame that <see cref="Draw"/> shows, as many times as needed.</summary>
    internal void Compute(
        int width,
        int height,
        float seconds,
        (int Main, int Second) colors,
        Func<int, float, int> tone = null
    )
    {
        _size = new(width, height);
        _rows = Math.Max(4, columns * height / width);
        FillGrid(_rows, seconds, colors, tone);
        Widen(_rows, width);
    }

    /// <summary>
    /// Draws the frame in strips, only where it shows. A picture as large as the window would take
    /// up to 16 MB, and a strip also stays in the cache of the processor.
    /// </summary>
    internal void Draw(Graphics graphics)
    {
        if (_strip?.Width != _size.Width)
        {
            _strip?.Dispose();
            _strip = new(_size.Width, StripHeight, PixelFormat.Format32bppPArgb);
        }
        var state = graphics.Save();
        graphics.ResetTransform();
        // The clouds have no transparent pixels, so copying them is enough.
        graphics.CompositingMode = CompositingMode.SourceCopy;
        graphics.SmoothingMode = SmoothingMode.None;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        var visible = graphics.VisibleClipBounds;
        int first = Math.Max(0, (int)visible.Top / StripHeight * StripHeight);
        float end = Math.Min(_size.Height, visible.Bottom);
        for (int top = first; top < end; top += StripHeight)
        {
            Enlarge(_strip, top);
            graphics.DrawImageUnscaled(_strip, 0, top);
        }
        graphics.Restore(state);
    }

    /// <summary>
    /// Smoke of one colour over the other. The place of each point is moved by more clouds, which
    /// is what curls them.
    /// </summary>
    private void FillGrid(
        int rows,
        float seconds,
        (int Main, int Second) colors,
        Func<int, float, int> tone
    )
    {
        if (_grid.Length != columns * rows)
            _grid = new int[columns * rows];
        var (main, second) = colors;
        int light = Deepen(BlendRgb(BlendRgb(main, second, .7f), 0xffffff, .28f));
        int dark = BlendRgb(main, 0, .65f);
        float drift = seconds * .07f;
        float change = seconds * .11f;
        for (int i = 0; i < _grid.Length; i++)
        {
            float x = i % columns * count / columns;
            float y = i / columns * count / columns;
            float curlX = GetCloud(x + drift, y, change, 2);
            float curlY = GetCloud(x + 5.2f, y + 1.3f - drift, change, 2);
            float body = GetCloud(x + .8f * curlX + drift, y + .8f * curlY, change + 7, 3);
            float shade = GetCloud(x + .6f * curlY + 9, y + .6f * curlX - drift, change + 3, 2);
            int color = BlendRgb(dark, main, Rise(shade, .2f, .62f));
            color = BlendRgb(color, second, Rise(body, .34f, .66f));
            color = BlendRgb(color, light, .75f * Rise(body * .6f + curlX * .4f, .5f, .78f));
            _grid[i] = tone == null ? color : tone(color, i % columns / (columns - 1f));
        }
    }

    private void Widen(int rows, int width)
    {
        int length = width * Channels;
        if (_wide.Length != rows * length)
            _wide = new ushort[rows * length];
        if (_tones.Length != _grid.Length)
            _tones = new Vector128<float>[_grid.Length];
        for (int i = 0; i < _grid.Length; i++)
        {
            int color = _grid[i];
            _tones[i] =
                256 * Vector128.Create(color & 0xff, color >> 8 & 0xff, color >> 16 & 0xff, 0f);
        }
        Span<float> weights = stackalloc float[4];
        for (int x = 0; x < width; x++)
        {
            float place = (float)x / width * (columns - 1);
            SetWeights(place - MathF.Floor(place), weights);
            int second = (int)place;
            int first = Math.Max(second - 1, 0);
            int third = Math.Min(second + 1, columns - 1);
            int fourth = Math.Min(second + 2, columns - 1);
            for (int row = 0; row < rows; row++)
            {
                var tones = _tones.AsSpan(row * columns, columns);
                var sum =
                    weights[0] * tones[first]
                    + weights[1] * tones[second]
                    + weights[2] * tones[third]
                    + weights[3] * tones[fourth];
                var whole = Vector128.ConvertToInt32(sum).AsUInt32();
                Vector128
                    .Narrow(whole, whole)
                    .GetLower()
                    .CopyTo(_wide.AsSpan(row * length + x * Channels));
            }
        }
    }

    /// <summary>
    /// Joins four rows for each line of the picture, eight numbers at a time. A window has more
    /// than a million points, and one by one they would take most of a frame.
    /// </summary>
    /// <param name="top">Line of the whole frame where the picture starts.</param>
    private void Enlarge(Bitmap picture, int top)
    {
        int rows = _rows;
        int width = picture.Width;
        if (_line.Length != width + Vector128<int>.Count)
            _line = new int[width + Vector128<int>.Count];
        int length = width * Channels;
        PrepareGrain(length);
        var data = picture.LockBits(
            new(0, 0, width, picture.Height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppPArgb
        );
        Span<float> weights = stackalloc float[4];
        var opaque = Vector128.Create(0xff000000u).AsByte();
        var bytes = MemoryMarshal.AsBytes(_line.AsSpan());
        for (int y = 0; y < picture.Height; y++)
        {
            // The last strip can go below the frame.
            int line = Math.Min(top + y, _size.Height - 1);
            float place = (float)line / _size.Height * (rows - 1);
            SetWeights(place - MathF.Floor(place), weights);
            ReadOnlySpan<ushort> GetRow(int step) =>
                _wide.AsSpan(Math.Clamp((int)place + step, 0, rows - 1) * length, length);
            var first = GetRow(-1);
            var second = GetRow(0);
            var third = GetRow(1);
            var fourth = GetRow(2);
            var firstWeight = Vector128.Create((ushort)(weights[0] * 65535));
            var secondWeight = Vector128.Create((ushort)(weights[1] * 65535));
            var thirdWeight = Vector128.Create((ushort)(weights[2] * 65535));
            var fourthWeight = Vector128.Create((ushort)(weights[3] * 65535));
            // The same line always has the same grain, also when it is drawn alone.
            uint seed = (uint)(line + 1) * 2654435761;
            seed ^= seed >> 15;
            var grain = _grain.AsSpan((int)(seed % GrainShifts) * Channels);

            int x = Avx2.IsSupported
                ? JoinWide(first, second, third, fourth, grain, weights, bytes, length)
                : 0;
            Vector128<ushort> Join(
                ReadOnlySpan<ushort> a,
                ReadOnlySpan<ushort> b,
                ReadOnlySpan<ushort> c,
                ReadOnlySpan<ushort> d,
                ReadOnlySpan<ushort> noise,
                int at
            ) =>
                (
                    Sse2.MultiplyHigh(
                        Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(a), (nuint)at),
                        firstWeight
                    )
                    + Sse2.MultiplyHigh(
                        Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(b), (nuint)at),
                        secondWeight
                    )
                    + Sse2.MultiplyHigh(
                        Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(c), (nuint)at),
                        thirdWeight
                    )
                    + Sse2.MultiplyHigh(
                        Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(d), (nuint)at),
                        fourthWeight
                    )
                    + Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(noise), (nuint)at)
                ) >>> 8;

            for (; x + 16 <= length; x += 16)
            {
                var left = Join(first, second, third, fourth, grain, x);
                var right = Join(first, second, third, fourth, grain, x + 8);
                (Vector128.Narrow(left, right) | opaque).CopyTo(bytes[x..]);
            }
            for (; x < length; x++)
            {
                float sum =
                    first[x] * weights[0]
                    + second[x] * weights[1]
                    + third[x] * weights[2]
                    + fourth[x] * weights[3];
                bytes[x] =
                    x % Channels == 3 ? (byte)255 : (byte)Math.Min(255, (sum + grain[x]) / 256);
            }
            Marshal.Copy(_line, 0, IntPtr.Add(data.Scan0, y * data.Stride), width);
        }
        picture.UnlockBits(data);
    }

    /// <summary>The same as above, sixteen numbers at a time, for the processors that can.</summary>
    /// <returns>How many were joined. The rest is less than one step.</returns>
    private static int JoinWide(
        ReadOnlySpan<ushort> first,
        ReadOnlySpan<ushort> second,
        ReadOnlySpan<ushort> third,
        ReadOnlySpan<ushort> fourth,
        ReadOnlySpan<ushort> grain,
        ReadOnlySpan<float> weights,
        Span<byte> bytes,
        int length
    )
    {
        var firstWeight = Vector256.Create((ushort)(weights[0] * 65535));
        var secondWeight = Vector256.Create((ushort)(weights[1] * 65535));
        var thirdWeight = Vector256.Create((ushort)(weights[2] * 65535));
        var fourthWeight = Vector256.Create((ushort)(weights[3] * 65535));
        var opaque = Vector256.Create(0xff000000u).AsByte();
        ref ushort a = ref MemoryMarshal.GetReference(first);
        ref ushort b = ref MemoryMarshal.GetReference(second);
        ref ushort c = ref MemoryMarshal.GetReference(third);
        ref ushort d = ref MemoryMarshal.GetReference(fourth);
        ref ushort noise = ref MemoryMarshal.GetReference(grain);
        ref byte result = ref MemoryMarshal.GetReference(bytes);
        int x = 0;
        for (; x + 32 <= length; x += 32)
        {
            nuint at = (nuint)x;
            nuint next = at + 16;
            var left =
                Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref a, at), firstWeight)
                + Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref b, at), secondWeight)
                + Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref c, at), thirdWeight)
                + Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref d, at), fourthWeight)
                + Vector256.LoadUnsafe(ref noise, at);
            var right =
                Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref a, next), firstWeight)
                + Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref b, next), secondWeight)
                + Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref c, next), thirdWeight)
                + Avx2.MultiplyHigh(Vector256.LoadUnsafe(ref d, next), fourthWeight)
                + Vector256.LoadUnsafe(ref noise, next);
            (Vector256.Narrow(left >>> 8, right >>> 8) | opaque).StoreUnsafe(ref result, at);
        }
        return x;
    }

    private const int GrainShifts = 61;

    /// <summary>A little noise hides the bands that soft colours show on screens.</summary>
    private void PrepareGrain(int length)
    {
        int wanted = length + GrainShifts * Channels;
        if (_grain.Length == wanted)
            return;
        _grain = new ushort[wanted];
        var random = new Random(1);
        for (int i = 0; i < wanted; i += Channels)
            _grain.AsSpan(i, Channels).Fill((ushort)random.Next(255));
    }

    /// <summary>Four weights of a cubic B-spline, which never shows the grid.</summary>
    private static void SetWeights(float fraction, Span<float> weights) =>
        CoverLight.SetWeights(fraction, weights);

    /// <summary>From 0 to 1 between two values, without corners.</summary>
    private static float Rise(float value, float from, float to)
    {
        float part = Math.Clamp((value - from) / (to - from), 0, 1);
        return part * part * (3 - 2 * part);
    }

    /// <summary>Large shapes with smaller ones over them, from 0 to 1.</summary>
    /// <param name="time">The third side of the noise, so that the clouds change as they move.</param>
    private static float GetCloud(float x, float y, float time, int layers)
    {
        float sum = 0;
        float total = 0;
        float weight = 1;
        for (int layer = 0; layer < layers; layer++)
        {
            sum += weight * GetNoise(x, y, time);
            total += weight;
            weight *= .5f;
            x = 2 * x + 17.3f;
            y = 2 * y + 9.1f;
            time = 1.4f * time + 4.7f;
        }
        return sum / total;
    }

    /// <summary>A value for each whole point of space, joined smoothly.</summary>
    private static float GetNoise(float x, float y, float z)
    {
        int left = (int)MathF.Floor(x);
        int top = (int)MathF.Floor(y);
        int near = (int)MathF.Floor(z);
        float partX = Rise(x - left, 0, 1);
        float partY = Rise(y - top, 0, 1);
        float partZ = Rise(z - near, 0, 1);

        float JoinRow(int row, int depth) =>
            float.Lerp(GetPoint(left, row, depth), GetPoint(left + 1, row, depth), partX);
        float JoinSheet(int depth) =>
            float.Lerp(JoinRow(top, depth), JoinRow(top + 1, depth), partY);
        return float.Lerp(JoinSheet(near), JoinSheet(near + 1), partZ);
    }

    /// <summary>It looks random, but the same point always gives the same value.</summary>
    private static float GetPoint(int x, int y, int z)
    {
        uint mixed = (uint)x * 374761393 + (uint)y * 668265263 + (uint)z * 2147483647;
        mixed = (mixed ^ mixed >> 13) * 1274126177;
        return ((mixed ^ mixed >> 16) & 0xffff) / 65535f;
    }

    /// <summary>Further from grey. Mixed colours lose strength.</summary>
    private static int Enliven(int color)
    {
        const float strength = 1.45f;
        int red = color >> 16 & 0xff;
        int green = color >> 8 & 0xff;
        int blue = color & 0xff;
        float grey = (red + green + blue) / 3f;
        int Move(int part) => (int)Math.Clamp(grey + (part - grey) * strength, 0, 255);
        return Move(red) << 16 | Move(green) << 8 | Move(blue);
    }

    private static int Deepen(int color)
    {
        float black = 0;
        while (Backdrop.GetLuminance(BlendRgb(color, 0, black)) > .32)
            black += .04f;
        return BlendRgb(color, 0, black);
    }

    public void Dispose()
    {
        Picture?.Dispose();
        Picture = null;
        _strip?.Dispose();
        _strip = null;
        _wide = [];
    }
}
