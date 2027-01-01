namespace Aura;

internal sealed partial class MainWindow
{
    private string _dragTrackId;
    private int _wheelDelta;

    private bool HandleFocusKeys(Keys key)
    {
        if (key == Keys.Tab || key == (Keys.Shift | Keys.Tab))
        {
            if (Widgets.HitAreas.Count == 0)
                return false;
            // The only panel with two fields.
            if (PlaylistDetails.Box.Visible)
            {
                if (key == Keys.Tab && InputBox.Focused)
                    return PlaylistDetails.Box.Focus();
                if (key != Keys.Tab && PlaylistDetails.Box.Focused)
                    return InputBox.Focus();
            }
            var field =
                InputBox.Visible ? InputBox
                : SoloistScreen.ReceiverKeyBox.Visible ? SoloistScreen.ReceiverKeyBox
                : StreamCountsScreen.KeyBox.Visible ? StreamCountsScreen.KeyBox
                : ReportScreen.Box.Visible ? ReportScreen.Box
                : null;
            int step = key == Keys.Tab ? 1 : -1;
            if (
                field != null
                && !field.Focused
                && (
                    Widgets.FocusedArea + step >= Widgets.HitAreas.Count
                    || Widgets.FocusedArea + step < 0
                )
            )
            {
                Widgets.FocusedArea = -1;
                field.Focus();
            }
            else
            {
                ActiveControl = null;
                Widgets.FocusedArea =
                    Widgets.FocusedArea < 0
                        ? (step > 0 ? 0 : Widgets.HitAreas.Count - 1)
                        : (Widgets.FocusedArea + step + Widgets.HitAreas.Count)
                            % Widgets.HitAreas.Count;
            }
            Widgets.SkipHiddenAreas(step);
            Invalidate();
            return true;
        }
        if (
            key == Keys.Enter
            && Widgets.FocusedArea >= 0
            && Widgets.FocusedArea < Widgets.HitAreas.Count
        )
        {
            var box = Widgets.HitAreas[Widgets.FocusedArea].Bounds;
            Widgets.Pointer = new(box.Left + box.Width / 2, box.Top + box.Height / 2);
            ExecuteAndReport(Widgets.HitAreas[Widgets.FocusedArea].Action);
            Widgets.Pointer = new(-1, -1);
            return true;
        }
        return false;
    }

    private void UpdateSliderDrag(float x)
    {
        Widgets.MoveDrag(x);
        // Those of the settings change what is around them.
        if (Page == Page.Settings)
        {
            Invalidate();
            return;
        }
        Invalidate(
            new Rectangle(
                0,
                ClientSize.Height - Canvas.ToPixels(PlayerHeight + 46),
                ClientSize.Width,
                Canvas.ToPixels(PlayerHeight + 46)
            )
        );
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            SettingsScreen.FinishBandDrag();
        if (e.Button == MouseButtons.Left)
        {
            QueuePanel.FinishDrag();
            TrackListScreen.FinishListDrag();
        }
        if (Widgets.IsDragging && e.Button == MouseButtons.Left)
        {
            UpdateSliderDrag(e.X / Canvas.Scale);
            var bar = Widgets.EndDrag();
            Capture = false;
            // A new song only invalidates the position, not the volume.
            if (bar.Preview != null || _dragTrackId == Player.CurrentTrack?.Id)
                ExecuteAndReport(() => bar.Commit(Widgets.DragValue));
            Invalidate();
        }
        if (e.Button == MouseButtons.Right)
            ShowMenu(new(e.X / Canvas.Scale, e.Y / Canvas.Scale));
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
            SettingsScreen.FinishBandDrag();
        if (!Capture)
        {
            QueuePanel.FinishDrag();
            TrackListScreen.FinishListDrag();
        }
        if (!Capture && Widgets.IsDragging)
        {
            Widgets.EndDrag();
            Invalidate();
        }
        base.OnMouseCaptureChanged(e);
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

    protected override void WndProc(ref Message m)
    {
        const int getObjectMessage = 0x3d;
        if (m.Msg == getObjectMessage)
        {
            // Windows describes the window by its title, as Windows Forms would, but without the
            // 200 methods that .NET has to prepare for it while Aura opens.
            DefWndProc(ref m);
            return;
        }
        if (m.Msg == 0x1a)
        {
            ReadMotionPreference();
            ApplyTheme();
        }
        if (
            m.Msg == 0x84
            && !IsMiniPlayer
            && !IsFullScreen
            && WindowState == FormWindowState.Normal
        )
        {
            Point point = PointToClient(
                new Point(
                    unchecked((short)m.LParam.ToInt64()),
                    unchecked((short)(m.LParam.ToInt64() >> 16))
                )
            );
            int horizontalEdge =
                point.X < 6 ? 1
                : point.X >= ClientSize.Width - 6 ? 2
                : 0;
            int verticalEdge =
                point.Y < 6 ? 1
                : point.Y >= ClientSize.Height - 6 ? 2
                : 0;
            if (horizontalEdge + verticalEdge != 0)
            {
                m.Result = (IntPtr)(
                    verticalEdge == 1 ? 12 + horizontalEdge
                    : verticalEdge == 2 ? 15 + horizontalEdge
                    : 9 + horizontalEdge
                );
                return;
            }
        }
        if (_taskbarButtons.IsReadyMessage(m))
            ShowTaskbarButtons();
        if (TaskbarButtons.GetCommand(m) is MediaCommand pressed)
        {
            RunMediaCommand(pressed);
            ShowTaskbarButtons();
            return;
        }
        if (m.Msg == HotKeyMessage)
        {
            RunShortcut((int)m.WParam);
            return;
        }
        if (m.Msg == 0x319)
        {
            int appCommand = (int)((m.LParam.ToInt64() >> 16) & 0xfff);
            if (GetMediaCommand(appCommand) is MediaCommand command)
            {
                RunMediaCommand(command);
                m.Result = (IntPtr)1;
                return;
            }
        }
        base.WndProc(ref m);
    }

    /// <summary>Home does not change what is under a pointer that moves.</summary>
    internal long PointerMovedAt { get; set; } = -60000;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        PointerMovedAt = NowMs;
        if (Widgets.FocusedArea >= 0)
        {
            Widgets.FocusedArea = -1;
            Invalidate();
        }
        if (IgnoresPointer())
            return;
        // The controls of the mini player take the place of the lyrics.
        if (IsMiniPlayer && Widgets.Pointer.X < 0)
            Invalidate();
        var old = Widgets.FindHitArea(Widgets.Pointer);
        Widgets.Pointer = new(e.X / Canvas.Scale, e.Y / Canvas.Scale);
        var hit = Widgets.FindHitArea(Widgets.Pointer);
        if (SettingsScreen.DraggedBand >= 0)
        {
            SettingsScreen.DragBand(Widgets.Pointer.Y);
            return;
        }
        if (TrackListScreen.DraggedListRow >= 0)
        {
            TrackListScreen.DragListRow(Widgets.Pointer.Y);
            return;
        }
        if (QueuePanel.DraggedRow >= 0)
        {
            QueuePanel.DragRow(Widgets.Pointer.Y);
            return;
        }
        if (Widgets.IsDragging)
        {
            UpdateSliderDrag(Widgets.Pointer.X);
            return;
        }
        Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
        UpdateHover(hit);
        if (old != hit || Widgets.Sliders.Any(s => s.Bounds.Contains(Widgets.Pointer)))
            Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Widgets.Pointer = new(-1, -1);
        UpdateHover(-1);
        Invalidate();
    }

    private long _userActedAt;

    /// <summary>
    /// The user just pressed something and waits for it. Opening a page does not count, because the
    /// page itself says what is missing.
    /// </summary>
    internal bool IsUserWaiting => NowMs - _userActedAt < 5000 && _pageShownAt < _userActedAt;

    internal void NoteUserAction() => _userActedAt = NowMs;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.XButton1)
            NavigateBack();
        if (e.Button != MouseButtons.Left)
            return;
        NoteUserAction();
        Widgets.Pointer = new(e.X / Canvas.Scale, e.Y / Canvas.Scale);
        int index = Widgets.FindHitArea(Widgets.Pointer);
        if (index >= 0)
        {
            Widgets.Press(index);
            if (Widgets.IsDragging)
            {
                _dragTrackId = Player.CurrentTrack?.Id;
                Capture = true;
                UpdateSliderDrag(Widgets.Pointer.X);
                return;
            }
            ExecuteAndReport(Widgets.HitAreas[index].Action);
            return;
        }
        if (OpenOverlay != Overlay.None)
        {
            if (!OverlayBounds.Contains(Widgets.Pointer))
                CloseOverlay();
            return;
        }
        if (!IsFullScreen && (Widgets.Pointer.Y < TopBarHeight || IsMiniPlayer))
        {
            if (e.Clicks == 2)
            {
                ToggleMaximize();
                return;
            }
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }
    }

    internal void ScrollRows(int rows)
    {
        if (OpenOverlay != Overlay.None)
        {
            QueuePanel.Scroll = Math.Clamp(QueuePanel.Scroll + rows, 0, QueuePanel.ScrollLimit);
            Invalidate();
            return;
        }
        NowPlayingScreen.PauseLyricsFollow();
        ScrollTarget = Math.Clamp(ScrollTarget + rows, 0, ScrollLimit);
        if (rows > 0)
            LoadMoreRows();
        Invalidate();
    }

    /// <summary>
    /// A wheel sends 120 per notch. A touchpad sends many small amounts, which add up here so that
    /// the page follows the fingers.
    /// </summary>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        const int deltaPerRow = 40;
        if (
            PlayerBar.VolumeArea.Contains(e.X / Canvas.Scale, e.Y / Canvas.Scale)
            && OpenOverlay != Overlay.Welcome
        )
        {
            RunAndReport(() => Player.ChangeVolumeAsync(Math.Sign(e.Delta) * Player.VolumeStep));
            return;
        }
        if (Math.Sign(e.Delta) != Math.Sign(_wheelDelta))
            _wheelDelta = 0;
        _wheelDelta += e.Delta;
        int rows = _wheelDelta / deltaPerRow;
        _wheelDelta -= rows * deltaPerRow;
        if (rows != 0)
            ScrollRows(-rows);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        NoteUserAction();
        if (IsFullScreen && (key & Keys.KeyCode) == Keys.Tab)
            ShowControls();
        if (SettingsScreen.ChooseKeys(key))
            return true;
        if (QuickPalette.HandleKey(key) || HandleFocusKeys(key))
            return true;
        switch (key)
        {
            case Keys.Control | Keys.Q:
                if (IsMiniPlayer)
                    MiniPlayer.Toggle();
                ToggleOverlay(Overlay.Queue);
                break;
            case Keys.Escape:
                if (OpenOverlay == Overlay.Welcome)
                    GuideScreen.DeclinePermissions();
                else if (OpenOverlay != Overlay.None)
                    CloseOverlay();
                else if (TrackListScreen.SelectedIds.Count > 0)
                    TrackListScreen.ClearSelection();
                else if (TrackListScreen.IsFilteringList)
                    TrackListScreen.ToggleListFilter();
                else if (IsMiniPlayer)
                    MiniPlayer.Toggle();
                else if (IsFullScreen)
                    ToggleFullScreen();
                else
                    NavigateBack();
                break;
            case Keys.Control | Keys.K:
                QuickPalette.Open();
                break;
            case Keys.F11:
                ToggleFullScreen();
                break;
            case Keys.Control | Keys.L:
                ToggleNowPlaying();
                break;
            case Keys.Alt | Keys.Left:
                NavigateBack();
                break;
            case Keys.Control | Keys.Up:
                RunAndReport(() => Player.ChangeVolumeAsync(Player.VolumeStep));
                break;
            case Keys.Control | Keys.Down:
                RunAndReport(() => Player.ChangeVolumeAsync(-Player.VolumeStep));
                break;
            case Keys.Apps
            or (Keys.Shift | Keys.F10)
                when Widgets.FocusedArea >= 0 && Widgets.FocusedArea < Widgets.HitAreas.Count:
                var area = Widgets.HitAreas[Widgets.FocusedArea].Bounds;
                ShowMenu(new(area.X + area.Width / 2, area.Y + area.Height / 2));
                break;
            case Keys.Control | Keys.A when TrackListScreen.CanFilterList && !IsTyping:
                TrackListScreen.SelectAllShown();
                break;
            case Keys.Control | Keys.Z when !IsTyping:
                QueuePanel.Undo();
                break;
            case Keys.Control | Keys.J:
                RunAndReport(TrackListScreen.GoToCurrentTrackAsync);
                break;
            case Keys.Control | Keys.M:
                MiniPlayer.Toggle();
                break;
            case Keys.Control | Keys.Right:
                RunAndReport(() => Player.SkipTrackAsync(1));
                break;
            case Keys.Control | Keys.Left:
                RunAndReport(() => Player.SkipTrackAsync(-1));
                break;
            case Keys.Space when !IsTyping:
                RunAndReport(Player.TogglePlaybackAsync);
                break;
            case Keys.PageDown when !StreamCountsScreen.KeyBox.Focused && !ReportScreen.Box.Focused:
                ScrollRows(5);
                break;
            case Keys.PageUp when !StreamCountsScreen.KeyBox.Focused && !ReportScreen.Box.Focused:
                ScrollRows(-5);
                break;
            case Keys.Up when !IsTyping:
                ScrollRows(-1);
                break;
            case Keys.Down when !IsTyping:
                ScrollRows(1);
                break;
            default:
                return base.ProcessCmdKey(ref msg, key);
        }
        return true;
    }

    /// <summary>
    /// The keys that control the music or move the page belong to the text meanwhile.
    /// </summary>
    private bool IsTyping =>
        InputBox.Focused
        || SoloistScreen.ReceiverKeyBox.Focused
        || StreamCountsScreen.KeyBox.Focused
        || ReportScreen.Box.Focused
        || PlaylistDetails.Box.Focused;
}
