namespace Aura;

internal sealed partial class MainWindow
{
    private int _focusedHitArea = -1;
    private readonly List<(
        RectangleF Bounds,
        float Left,
        float Width,
        Action<float> Commit,
        Action<float> Preview
    )> _sliders = [];
    private Action<float> _activeSliderAction;

    /// <summary>What the slider does while it moves, or null if it waits for the release.</summary>
    private Action<float> _activeSliderPreview;
    private float _dragLeft;
    private float _dragWidth;
    private float _dragValue;
    private string _dragTrackId;
    private readonly List<(RectangleF Bounds, Action Action)> _hitAreas = [];
    private PointF _pointer = new(-1, -1);
    private int _wheelDelta;

    private bool HandleFocusKeys(Keys key)
    {
        if (key == Keys.Tab || key == (Keys.Shift | Keys.Tab))
        {
            if (_hitAreas.Count == 0)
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
                && (_focusedHitArea + step >= _hitAreas.Count || _focusedHitArea + step < 0)
            )
            {
                _focusedHitArea = -1;
                field.Focus();
            }
            else
            {
                ActiveControl = null;
                _focusedHitArea =
                    _focusedHitArea < 0
                        ? (step > 0 ? 0 : _hitAreas.Count - 1)
                        : (_focusedHitArea + step + _hitAreas.Count) % _hitAreas.Count;
            }
            SkipHiddenAreas(step);
            Invalidate();
            return true;
        }
        if (key == Keys.Enter && _focusedHitArea >= 0 && _focusedHitArea < _hitAreas.Count)
        {
            var box = _hitAreas[_focusedHitArea].Bounds;
            _pointer = new(box.Left + box.Width / 2, box.Top + box.Height / 2);
            ExecuteAndReport(_hitAreas[_focusedHitArea].Action);
            _pointer = new(-1, -1);
            return true;
        }
        return false;
    }

    /// <summary>Rows that are scrolled out of view cannot take the focus.</summary>
    private void SkipHiddenAreas(int step)
    {
        for (int i = 0; i < _hitAreas.Count && _focusedHitArea >= 0; i++)
        {
            if (_hitAreas[_focusedHitArea].Bounds != HiddenArea)
                return;
            _focusedHitArea = (_focusedHitArea + step + _hitAreas.Count) % _hitAreas.Count;
        }
    }

    private void DrawKeyboardFocus()
    {
        if (_focusedHitArea < 0 || _focusedHitArea >= _hitAreas.Count)
            return;
        var rect = _hitAreas[_focusedHitArea].Bounds;
        using var path = CreateRoundedRect(
            rect.X - 2,
            rect.Y - 2,
            rect.Width + 4,
            rect.Height + 4,
            Math.Min(ControlRadius + 2, rect.Height / 2)
        );
        using var pen = new Pen(ToColor(InkColor), 2);
        _canvas.Graphics.DrawPath(pen, path);
    }

    private void UpdateSliderDrag(float x)
    {
        _dragValue = Math.Clamp((x - _dragLeft) / _dragWidth, 0, 1);
        _activeSliderPreview?.Invoke(_dragValue);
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
        if (_activeSliderAction != null && e.Button == MouseButtons.Left)
        {
            UpdateSliderDrag(e.X / _canvas.Scale);
            var commit = _activeSliderAction;
            _activeSliderAction = null;
            Capture = false;
            // A new song only invalidates the position, not the volume.
            if (_activeSliderPreview != null || _dragTrackId == _currentTrack?.Id)
                ExecuteAndReport(() => commit(_dragValue));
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
        if (!Capture && _activeSliderAction != null)
        {
            _activeSliderAction = null;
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

    private int FindHitArea(PointF point) =>
        _hitAreas.FindLastIndex(area => area.Bounds.Contains(point));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_focusedHitArea >= 0)
        {
            _focusedHitArea = -1;
            Invalidate();
        }
        if (IgnoresPointer())
            return;
        // The controls of the mini player take the place of the lyrics.
        if (_isMiniPlayer && _pointer.X < 0)
            Invalidate();
        var old = FindHitArea(_pointer);
        _pointer = new(e.X / _canvas.Scale, e.Y / _canvas.Scale);
        var hit = FindHitArea(_pointer);
        if (_draggedBand >= 0)
        {
            DragBand(_pointer.Y);
            return;
        }
        if (_draggedListRow >= 0)
        {
            DragListRow(_pointer.Y);
            return;
        }
        if (_draggedQueueRow >= 0)
        {
            DragQueueRow(_pointer.Y);
            return;
        }
        if (_activeSliderAction != null)
        {
            UpdateSliderDrag(_pointer.X);
            return;
        }
        Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
        UpdateHover(hit);
        if (old != hit || _sliders.Any(s => s.Bounds.Contains(_pointer)))
            Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _pointer = new(-1, -1);
        UpdateHover(-1);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.XButton1)
            NavigateBack();
        if (e.Button != MouseButtons.Left)
            return;
        _pointer = new(e.X / _canvas.Scale, e.Y / _canvas.Scale);
        int index = FindHitArea(_pointer);
        if (index >= 0)
        {
            _pressedBounds = _hitAreas[index].Bounds;
            _pressedAt = NowMs;
            _motion.Animate(225);
            foreach (var bar in _sliders)
                if (bar.Bounds == _pressedBounds)
                {
                    _dragLeft = bar.Left;
                    _dragWidth = bar.Width;
                    _activeSliderAction = bar.Commit;
                    _activeSliderPreview = bar.Preview;
                    _dragTrackId = _currentTrack?.Id;
                    Capture = true;
                    UpdateSliderDrag(_pointer.X);
                    return;
                }
            ExecuteAndReport(_hitAreas[index].Action);
            return;
        }
        if (_overlay != Overlay.None)
        {
            if (!_overlayBounds.Contains(_pointer))
                CloseOverlay();
            return;
        }
        if (!_isFullScreen && (_pointer.Y < TopBarHeight || _isMiniPlayer))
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
                when _focusedHitArea >= 0 && _focusedHitArea < _hitAreas.Count:
                var area = _hitAreas[_focusedHitArea].Bounds;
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
