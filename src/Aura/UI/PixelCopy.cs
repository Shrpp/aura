namespace Aura;

/// <summary>
/// Puts a picture straight on a window. The usual drawing first reads what is on screen, which
/// takes more than ten times longer and stops the whole window meanwhile.
/// </summary>
internal static class PixelCopy
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PictureHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int ImageSize;
        public int HorizontalResolution;
        public int VerticalResolution;
        public int UsedColors;
        public int ImportantColors;
    }

    /// <param name="shape">Only what is inside changes, in pixels of the window.</param>
    internal static void Show(Graphics target, Bitmap picture, int x, int y, GraphicsPath shape)
    {
        using var region = new Region(shape);
        IntPtr clip = region.GetHrgn(target);
        var data = picture.LockBits(
            new(Point.Empty, picture.Size),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppPArgb
        );
        IntPtr device = target.GetHdc();
        try
        {
            var header = new PictureHeader
            {
                Size = Marshal.SizeOf<PictureHeader>(),
                Width = data.Width,
                // Negative because the first line is the top one.
                Height = -data.Height,
                Planes = 1,
                BitCount = 32,
            };
            SelectClipRgn(device, clip);
            SetDIBitsToDevice(
                device,
                x,
                y,
                data.Width,
                data.Height,
                0,
                0,
                0,
                data.Height,
                data.Scan0,
                ref header,
                0
            );
            SelectClipRgn(device, IntPtr.Zero);
        }
        finally
        {
            target.ReleaseHdc(device);
            picture.UnlockBits(data);
            DeleteObject(clip);
        }
    }

    [DllImport("gdi32.dll")]
    private static extern int SelectClipRgn(IntPtr device, IntPtr region);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern int SetDIBitsToDevice(
        IntPtr device,
        int x,
        int y,
        int width,
        int height,
        int sourceX,
        int sourceY,
        uint firstLine,
        int lines,
        IntPtr pixels,
        ref PictureHeader header,
        uint colorUse
    );
}
