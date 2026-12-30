namespace Aura;

/// <summary>
/// The buttons under the preview that Windows shows when the pointer is over the taskbar.
/// Reference: https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-itaskbarlist3-thumbbaraddbuttons
/// </summary>
internal sealed class TaskbarButtons : IDisposable
{
    private const int CommandMessage = 0x111;
    private const int ButtonClicked = 0x1800;
    private const int SmallIconWidth = 49;
    private const uint HasIconTipAndFlags = 2 | 4 | 8;
    private const uint Disabled = 1;

    private static readonly MediaCommand[] Commands =
    [
        MediaCommand.Previous,
        MediaCommand.Toggle,
        MediaCommand.Next,
    ];

    /// <summary>Windows sends it each time it creates the button of the window.</summary>
    private static readonly int ReadyMessage = RegisterWindowMessage("TaskbarButtonCreated");

    private ITaskbarList _taskbar;
    private IntPtr _window;
    private List<IntPtr> _icons = [];
    private (bool IsPlaying, bool IsEnabled, bool IsLight, string Tip)? _shown;

    /// <summary>What Windows answered to the last change. Zero means that it was accepted.</summary>
    internal int LastResult { get; private set; }

    /// <returns>True when Windows asks for the buttons, which are then added by Show.</returns>
    internal bool IsReadyMessage(Message message)
    {
        if (message.Msg != ReadyMessage)
            return false;
        _window = message.HWnd;
        _shown = null;
        return true;
    }

    /// <summary>The command of the button that was pressed, or null for any other message.</summary>
    internal static MediaCommand? GetCommand(Message message)
    {
        if (message.Msg != CommandMessage)
            return null;
        long value = message.WParam.ToInt64();
        int button = (int)(value & 0xffff);
        return (value >> 16 & 0xffff) == ButtonClicked && button < Commands.Length
            ? Commands[button]
            : null;
    }

    /// <param name="isEnabled">Without a song the buttons stay grey.</param>
    internal void Show(bool isPlaying, bool isEnabled)
    {
        if (_window == IntPtr.Zero)
            return;
        var wanted = (isPlaying, isEnabled, IsWindowsLight(isTaskbar: true), Translate("Next"));
        if (_shown == wanted)
            return;
        bool isNew = _shown == null;
        try
        {
            if (_taskbar == null)
            {
                _taskbar = (ITaskbarList)new TaskbarList();
                _taskbar.HrInit();
            }
            var oldIcons = _icons;
            _icons = [];
            var buttons = new[]
            {
                CreateButton(0, Icons.Previous, Translate("Previous"), isEnabled),
                CreateButton(
                    1,
                    isPlaying ? Icons.Pause : Icons.Play,
                    isPlaying ? Translate("Pause") : Translate("Play"),
                    isEnabled
                ),
                CreateButton(2, Icons.Next, Translate("Next"), isEnabled),
            };
            uint count = (uint)buttons.Length;
            if (isNew)
                LastResult = _taskbar.ThumbBarAddButtons(_window, count, buttons);
            // Windows only lets a window add them once, so from then on they are changed.
            if (!isNew || LastResult != 0)
                LastResult = _taskbar.ThumbBarUpdateButtons(_window, count, buttons);
            DestroyIcons(oldIcons);
            _shown = wanted;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            // Without Explorer there is no taskbar. It announces itself when it returns.
            _window = IntPtr.Zero;
        }
    }

    private ThumbButton CreateButton(uint id, string icon, string tip, bool isEnabled)
    {
        IntPtr handle = CreateIcon(icon);
        _icons.Add(handle);
        return new()
        {
            Mask = HasIconTipAndFlags,
            Id = id,
            Icon = handle,
            Tip = tip,
            Flags = isEnabled ? 0 : Disabled,
        };
    }

    private static IntPtr CreateIcon(string icon)
    {
        int size = Math.Max(16, GetSystemMetrics(SmallIconWidth));
        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var color = IsWindowsLight(isTaskbar: true) ? Color.Black : Color.White;
            if (icon == Icons.Pause)
            {
                // At this size the two lines of the usual icon are too thin.
                using var brush = new SolidBrush(color);
                graphics.FillRectangle(brush, size * .22f, size * .16f, size * .2f, size * .68f);
                graphics.FillRectangle(brush, size * .58f, size * .16f, size * .2f, size * .68f);
            }
            else
            {
                IconShapes.TryDraw(graphics, icon, size / 2f, size / 2f, size * .9f, color);
            }
        }
        return bitmap.GetHicon();
    }

    private static void DestroyIcons(List<IntPtr> icons)
    {
        foreach (IntPtr icon in icons)
            DestroyIcon(icon);
    }

    public void Dispose()
    {
        DestroyIcons(_icons);
        _icons = [];
        _window = IntPtr.Zero;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ThumbButton
    {
        public uint Mask;
        public uint Id;
        public uint Bitmap;
        public IntPtr Icon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Tip;
        public uint Flags;
    }

    [ComImport, Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarList;

    [
        ComImport,
        Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    private interface ITaskbarList
    {
        // The methods that Aura does not use only keep the order that Windows expects.
        void HrInit();
        void AddTab(IntPtr window);
        void DeleteTab(IntPtr window);
        void ActivateTab(IntPtr window);
        void SetActiveAlt(IntPtr window);
        void MarkFullscreenWindow(IntPtr window, int isFullscreen);
        void SetProgressValue(IntPtr window, ulong completed, ulong total);
        void SetProgressState(IntPtr window, int state);
        void RegisterTab(IntPtr tab, IntPtr window);
        void UnregisterTab(IntPtr tab);
        void SetTabOrder(IntPtr tab, IntPtr before);
        void SetTabActive(IntPtr tab, IntPtr window, uint reserved);

        [PreserveSig]
        int ThumbBarAddButtons(
            IntPtr window,
            uint count,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] ThumbButton[] buttons
        );

        [PreserveSig]
        int ThumbBarUpdateButtons(
            IntPtr window,
            uint count,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] ThumbButton[] buttons
        );
    }
}
