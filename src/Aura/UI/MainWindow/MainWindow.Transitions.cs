namespace Aura;

/// <summary>
/// Changes of page and the movement of rows. A change of page takes one picture of the window
/// and lets Windows fade it over the new page, which costs much less than drawing both pages.
/// </summary>
internal sealed partial class MainWindow
{
    private const int CrossfadeMs = 220;
    private const int PageRiseMs = 260;
    private const float PageRise = 14;
    private const int RowShiftMs = 150;
    private const int CopyPixels = 0x00CC0020;

    // The whole window, also the part under the text box.
    private const int WholeWindowContext = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        internal byte Operation;
        internal byte Flags;
        internal byte Opacity;
        internal byte Format;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetDCEx(IntPtr window, IntPtr region, int flags);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr context);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr context);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr context, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr context, IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr context);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(
        IntPtr target,
        int x,
        int y,
        int width,
        int height,
        IntPtr source,
        int sourceX,
        int sourceY,
        int operation
    );

    [DllImport("msimg32.dll")]
    private static extern bool AlphaBlend(
        IntPtr target,
        int x,
        int y,
        int width,
        int height,
        IntPtr source,
        int sourceX,
        int sourceY,
        int sourceWidth,
        int sourceHeight,
        BlendFunction blend
    );

    private IntPtr _oldFrame;
    private Size _oldFrameSize;
    private long _crossfadeAt;
    private long _pageShownAt;
    private int _shiftFirst;
    private int _shiftLast = -1;
    private float _shiftFrom;
    private long _shiftedAt;

    /// <summary>Call it before a change, while the window still shows what there was.</summary>
    internal void StartCrossfade()
    {
        if (
            !Motion.IsEnabled
            || !IsHandleCreated
            || !Visible
            || IsMiniPlayer
            || WindowState == FormWindowState.Minimized
        )
            return;
        // One click can close a panel and change the page. The first picture serves both.
        if (_oldFrame != IntPtr.Zero && NowMs - _crossfadeAt < 30)
            return;
        ReleaseOldFrame();
        var size = ClientSize;
        IntPtr window = GetDCEx(Handle, IntPtr.Zero, WholeWindowContext);
        if (window == IntPtr.Zero)
            return;
        IntPtr memory = CreateCompatibleDC(window);
        IntPtr picture = CreateCompatibleBitmap(window, size.Width, size.Height);
        IntPtr before = SelectObject(memory, picture);
        bool isCopied = BitBlt(memory, 0, 0, size.Width, size.Height, window, 0, 0, CopyPixels);
        SelectObject(memory, before);
        DeleteDC(memory);
        ReleaseDC(Handle, window);
        if (!isCopied)
        {
            DeleteObject(picture);
            return;
        }
        _oldFrame = picture;
        _oldFrameSize = size;
        _crossfadeAt = NowMs;
        Motion.Animate(CrossfadeMs);
    }

    /// <param name="height">The player at the bottom does not change with the page.</param>
    private void DrawCrossfade(int height)
    {
        if (_oldFrame == IntPtr.Zero)
            return;
        float progress = Motion.GetProgress(_crossfadeAt, CrossfadeMs);
        if (progress >= 1 || _oldFrameSize != ClientSize)
        {
            ReleaseOldFrame();
            return;
        }
        BlendFunction blend = new BlendFunction { Opacity = (byte)(255 * (1 - progress)) };
        IntPtr target = Canvas.Graphics.GetHdc();
        try
        {
            IntPtr memory = CreateCompatibleDC(target);
            IntPtr before = SelectObject(memory, _oldFrame);
            int width = _oldFrameSize.Width;
            AlphaBlend(target, 0, 0, width, height, memory, 0, 0, width, height, blend);
            SelectObject(memory, before);
            DeleteDC(memory);
        }
        finally
        {
            Canvas.Graphics.ReleaseHdc(target);
        }
    }

    private void ReleaseOldFrame()
    {
        if (_oldFrame != IntPtr.Zero)
            DeleteObject(_oldFrame);
        _oldFrame = IntPtr.Zero;
    }

    /// <summary>A new page comes up a little while it appears.</summary>
    private float GetPageRise() =>
        MathF.Round(PageRise * (1 - Motion.GetProgress(_pageShownAt, PageRiseMs)) * Canvas.Scale)
        / Canvas.Scale;

    /// <summary>The rows between both places slide to leave room for the one that moves.</summary>
    internal void ShiftRows(int from, int to)
    {
        if (from == to)
            return;
        bool goesDown = to > from;
        _shiftFirst = goesDown ? from : to + 1;
        _shiftLast = goesDown ? to - 1 : from;
        _shiftFrom = goesDown ? ScrollStep : -ScrollStep;
        _shiftedAt = NowMs;
        Motion.Animate(RowShiftMs);
    }

    internal float GetRowShift(int index) =>
        index >= _shiftFirst && index <= _shiftLast
            ? _shiftFrom * (1 - Motion.GetProgress(_shiftedAt, RowShiftMs))
            : 0;

    /// <summary>The row that is being moved follows the pointer above the others.</summary>
    internal float GetDraggedRowTop(float top) =>
        Motion.IsEnabled ? Widgets.Pointer.Y - ScrollStep / 2 : top;
}
