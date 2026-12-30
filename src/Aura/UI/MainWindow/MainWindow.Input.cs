namespace Aura;

internal sealed partial class MainWindow
{
    private string _dragTrackId;
    private int _wheelDelta;

    private bool HandleFocusKeys(Keys key)
    {
        if (key == Keys.Tab || key == (Keys.Shift | Keys.Tab))
        {
            if (_widgets.HitAreas.Count == 0)
                return false;
            var field =
                _inputBox.Visible ? _inputBox
                : _receiverKeyBox.Visible ? _receiverKeyBox
                : _streamKeyBox.Visible ? _streamKeyBox
                : _reportBox.Visible ? _reportBox
                : null;
            int step = key == Keys.Tab ? 1 : -1;
            if (
                field != null
                && !field.Focused
                && (
                    _widgets.FocusedArea + step >= _widgets.HitAreas.Count
                    || _widgets.FocusedArea + step < 0
                )
            )
            {
                _widgets.FocusedArea = -1;
                field.Focus();
            }
            else
            {
                ActiveControl = null;
                _widgets.FocusedArea =
                    _widgets.FocusedArea < 0
                        ? (step > 0 ? 0 : _widgets.HitAreas.Count - 1)
                        : (_widgets.FocusedArea + step + _widgets.HitAreas.Count)
                            % _widgets.HitAreas.Count;
            }
            _widgets.SkipHiddenAreas(step);
            Invalidate();
            return true;
        }
        if (
            key == Keys.Enter
            && _widgets.FocusedArea >= 0
            && _widgets.FocusedArea < _widgets.HitAreas.Count
        )
        {
            var box = _widgets.HitAreas[_widgets.FocusedArea].Bounds;
            _widgets.Pointer = new(box.Left + box.Width / 2, box.Top + box.Height / 2);
            ExecuteAndReport(_widgets.HitAreas[_widgets.FocusedArea].Action);
            _widgets.Pointer = new(-1, -1);
            return true;
        }
        return false;
    }

    private void UpdateSliderDrag(float x)
    {
        _widgets.MoveDrag(x);
        Invalidate(
            new Rectangle(
                0,
                ClientSize.Height - _canvas.ToPixels(PlayerHeight + 46),
                ClientSize.Width,
                _canvas.ToPixels(PlayerHeight + 46)
            )
        );
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            FinishBandDrag();
        if (e.Button == MouseButtons.Left)
        {
            FinishQueueDrag();
            FinishListDrag();
        }
        if (_widgets.IsDragging && e.Button == MouseButtons.Left)
        {
            UpdateSliderDrag(e.X / _canvas.Scale);
            var bar = _widgets.EndDrag();
            Capture = false;
            // A new song only invalidates the position, not the volume.
            if (bar.Preview != null || _dragTrackId == _currentTrack?.Id)
                ExecuteAndReport(() => bar.Commit(_widgets.DragValue));
            Invalidate();
        }
        if (e.Button == MouseButtons.Right)
            ShowMenu(new(e.X / _canvas.Scale, e.Y / _canvas.Scale));
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
            FinishBandDrag();
        if (!Capture)
        {
            FinishQueueDrag();
            FinishListDrag();
        }
        if (!Capture && _widgets.IsDragging)
        {
            _widgets.EndDrag();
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
        if (m.Msg == 0x1a)
        {
            ReadMotionPreference();
            ApplyTheme();
        }
        if (
            m.Msg == 0x84
            && !_isMiniPlayer
            && !_isFullScreen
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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_widgets.FocusedArea >= 0)
        {
            _widgets.FocusedArea = -1;
            Invalidate();
        }
        if (IgnoresPointer())
            return;
        // The controls of the mini player take the place of the lyrics.
        if (_isMiniPlayer && _widgets.Pointer.X < 0)
            Invalidate();
        var old = _widgets.FindHitArea(_widgets.Pointer);
        _widgets.Pointer = new(e.X / _canvas.Scale, e.Y / _canvas.Scale);
        var hit = _widgets.FindHitArea(_widgets.Pointer);
        if (_draggedBand >= 0)
        {
            DragBand(_widgets.Pointer.Y);
            return;
        }
        if (_draggedListRow >= 0)
        {
            DragListRow(_widgets.Pointer.Y);
            return;
        }
        if (_draggedQueueRow >= 0)
        {
            DragQueueRow(_widgets.Pointer.Y);
            return;
        }
        if (_widgets.IsDragging)
        {
            UpdateSliderDrag(_widgets.Pointer.X);
            return;
        }
        Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
        UpdateHover(hit);
        if (old != hit || _widgets.Sliders.Any(s => s.Bounds.Contains(_widgets.Pointer)))
            Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _widgets.Pointer = new(-1, -1);
        UpdateHover(-1);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.XButton1)
            NavigateBack();
        if (e.Button != MouseButtons.Left)
            return;
        _widgets.Pointer = new(e.X / _canvas.Scale, e.Y / _canvas.Scale);
        int index = _widgets.FindHitArea(_widgets.Pointer);
        if (index >= 0)
        {
            _widgets.Press(index);
            if (_widgets.IsDragging)
            {
                _dragTrackId = _currentTrack?.Id;
                Capture = true;
                UpdateSliderDrag(_widgets.Pointer.X);
                return;
            }
            ExecuteAndReport(_widgets.HitAreas[index].Action);
            return;
        }
        if (_overlay != Overlay.None)
        {
            if (!_overlayBounds.Contains(_widgets.Pointer))
                CloseOverlay();
            return;
        }
        if (!_isFullScreen && (_widgets.Pointer.Y < TopBarHeight || _isMiniPlayer))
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

    private void ScrollRows(int rows)
    {
        if (_overlay != Overlay.None)
        {
            _overlayScroll = Math.Clamp(_overlayScroll + rows, 0, _overlayScrollLimit);
            Invalidate();
            return;
        }
        PauseLyricsFollow();
        _scroll = Math.Clamp(_scroll + rows, 0, _scrollLimit);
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
            _volumeArea.Contains(e.X / _canvas.Scale, e.Y / _canvas.Scale)
            && _overlay != Overlay.Welcome
        )
        {
            RunAndReport(() => ChangeVolumeAsync(Math.Sign(e.Delta) * VolumeStep));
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
        if (_isFullScreen && (key & Keys.KeyCode) == Keys.Tab)
            ShowControls();
        if (HandlePaletteKey(key) || HandleFocusKeys(key))
            return true;
        switch (key)
        {
            case Keys.Control | Keys.Q:
                if (_isMiniPlayer)
                    ToggleMiniPlayer();
                ToggleOverlay(Overlay.Queue);
                break;
            case Keys.Escape:
                if (_overlay == Overlay.Welcome)
                    DeclinePermissions();
                else if (_overlay != Overlay.None)
                    CloseOverlay();
                else if (_selectedIds.Count > 0)
                    ClearSelection();
                else if (_isFilteringList)
                    ToggleListFilter();
                else if (_isMiniPlayer)
                    ToggleMiniPlayer();
                else if (_isFullScreen)
                    ToggleFullScreen();
                else
                    NavigateBack();
                break;
            case Keys.Control | Keys.K:
                OpenPalette();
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
                RunAndReport(() => ChangeVolumeAsync(VolumeStep));
                break;
            case Keys.Control | Keys.Down:
                RunAndReport(() => ChangeVolumeAsync(-VolumeStep));
                break;
            case Keys.Apps
            or (Keys.Shift | Keys.F10)
                when _widgets.FocusedArea >= 0 && _widgets.FocusedArea < _widgets.HitAreas.Count:
                var area = _widgets.HitAreas[_widgets.FocusedArea].Bounds;
                ShowMenu(new(area.X + area.Width / 2, area.Y + area.Height / 2));
                break;
            case Keys.Control | Keys.A when CanFilterList && !_inputBox.Focused:
                SelectAllShown();
                break;
            case Keys.Control | Keys.J:
                RunAndReport(GoToCurrentTrackAsync);
                break;
            case Keys.Control | Keys.M:
                ToggleMiniPlayer();
                break;
            case Keys.Control | Keys.Right:
                RunAndReport(() => SkipTrackAsync(1));
                break;
            case Keys.Control | Keys.Left:
                RunAndReport(() => SkipTrackAsync(-1));
                break;
            case Keys.Space when !IsTyping:
                RunAndReport(TogglePlaybackAsync);
                break;
            case Keys.PageDown when !_streamKeyBox.Focused && !_reportBox.Focused:
                ScrollRows(5);
                break;
            case Keys.PageUp when !_streamKeyBox.Focused && !_reportBox.Focused:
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
}
