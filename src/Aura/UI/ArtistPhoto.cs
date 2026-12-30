namespace Aura;

/// <summary>Prepares the photo at the top of an artist page, which melts into the background.</summary>
internal static class ArtistPhoto
{
    // Faces are usually in the upper part, so most of what is cut comes from below.
    private const float ShareCutAbove = .2f;

    /// <summary>
    /// The photo fills the size and keeps its proportions. It fades out to the left, where the
    /// name goes, and to the bottom, where the songs start.
    /// </summary>
    internal static Bitmap Render(Bitmap photo, int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        float scale = Math.Max((float)width / photo.Width, (float)height / photo.Height);
        float sourceWidth = width / scale;
        float sourceHeight = height / scale;
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var edges = new ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY);
            graphics.DrawImage(
                photo,
                new Rectangle(0, 0, width, height),
                (photo.Width - sourceWidth) / 2,
                (photo.Height - sourceHeight) * ShareCutAbove,
                sourceWidth,
                sourceHeight,
                GraphicsUnit.Pixel,
                edges
            );
        }
        Fade(bitmap);
        return bitmap;
    }

    private static void Fade(Bitmap bitmap)
    {
        var data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadWrite,
            PixelFormat.Format32bppPArgb
        );
        var line = new byte[bitmap.Width * 4];
        for (int y = 0; y < bitmap.Height; y++)
        {
            var row = IntPtr.Add(data.Scan0, y * data.Stride);
            Marshal.Copy(row, line, 0, line.Length);
            float rowOpacity = GetRowOpacity((float)y / bitmap.Height);
            for (int x = 0; x < bitmap.Width; x++)
            {
                float opacity = rowOpacity * CoverLight.SmoothStep(x / (bitmap.Width * .6f));
                // The colours of this format are already multiplied by the opacity.
                for (int channel = 0; channel < 4; channel++)
                    line[x * 4 + channel] = (byte)(line[x * 4 + channel] * opacity);
            }
            Marshal.Copy(line, 0, row, line.Length);
        }
        bitmap.UnlockBits(data);
    }

    /// <summary>Darker behind the top bar, so that its texts can be read on a white photo.</summary>
    private static float GetRowOpacity(float position) =>
        (.2f + .8f * CoverLight.SmoothStep((position - .12f) / .28f))
        * (1 - CoverLight.SmoothStep((position - .45f) / .55f));
}
