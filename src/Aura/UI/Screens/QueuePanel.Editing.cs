namespace Aura;

/// <summary>
/// Removes and moves songs of the queue. Spotify has no order for that, so the new queue waits
/// for the end of the song and is sent whole.
/// </summary>
internal sealed partial class QueuePanel
{
    private int _dragStartRow;
    private string _dragStartTrackId;
    private List<Song> _dragStartOrder;
    internal float RowsTop { get; set; }
    internal int DraggedRow { get; set; } = -1;

    internal void Remove(int index)
    {
        if (index < 0 || index >= Player.Upcoming.Count)
            return;
        Window.StartCrossfade();
        var order = Player.Upcoming.ToList();
        var track = order[index];
        order.RemoveAt(index);
        RunAndReport(() => Player.ApplyQueueAsync(order));
        ShowToast(
            new Toast(
                Translate("Removed from the queue"),
                track.Title,
                track.Cover,
                Translate("Undo"),
                Undo
            ),
            6
        );
    }

    internal void Undo()
    {
        Window.StartCrossfade();
        ShowToast(
            Player.UndoQueueChange()
                ? Translate("The queue is as it was before.")
                : Translate("There are no queue changes to undo."),
            3
        );
    }

    internal void StartDrag(int index)
    {
        // The Enter key also runs the actions of the window, and it cannot drag.
        if (Player.CurrentTrack == null || !IsTestMode && Control.MouseButtons != MouseButtons.Left)
            return;
        DraggedRow = _dragStartRow = index;
        Player.IsReordering = true;
        _dragStartTrackId = Player.CurrentTrack.Id;
        _dragStartOrder = Player.Upcoming.ToList();
        Window.Capture = true;
        Invalidate();
    }

    /// <summary>The song takes its new place while the pointer moves.</summary>
    internal void DragRow(float y)
    {
        if (DraggedRow >= Player.Upcoming.Count)
            return;
        int row = (int)MathF.Floor((y - RowsTop) / MainWindow.ScrollStep);
        if (row < 0)
            Scroll = Math.Max(0, Scroll - 1);
        int target = Math.Max(0, row) + Scroll;
        // The title of the recommendations takes one row.
        int recommended = Player.FindRecommendedStart();
        if (recommended > 0 && recommended < Player.Upcoming.Count && target > recommended)
            target--;
        target = Math.Clamp(target, 0, Player.Upcoming.Count - 1);
        if (target != DraggedRow)
        {
            var track = Player.Upcoming[DraggedRow];
            Player.Upcoming.RemoveAt(DraggedRow);
            Player.Upcoming.Insert(target, track);
            Window.ShiftRows(DraggedRow, target);
            DraggedRow = target;
        }
        Invalidate();
    }

    internal void FinishDrag()
    {
        if (DraggedRow < 0)
            return;
        bool hasMoved = DraggedRow != _dragStartRow;
        DraggedRow = -1;
        Player.IsReordering = false;
        Window.Capture = false;
        Invalidate();
        if (!hasMoved)
            return;
        // A song that ended meanwhile changes the queue, so the old order no longer applies.
        if (Player.CurrentTrack?.Id == _dragStartTrackId)
            RunAndReport(() => Player.ApplyQueueAsync(Player.Upcoming.ToList(), _dragStartOrder));
        else
            RunAndReport(() => Player.ReadQueueAsync(false));
    }

    /// <summary>
    /// The handle to move a song and the cross to remove it, over the row in use.
    /// </summary>
    private void DrawRowTools(int index, float right, float top)
    {
        float middle = top + MainWindow.ScrollStep / 2;
        Widgets.DrawIconButton(Icons.Close, right - 30, middle, () => Remove(index), 10, false, 30);
        float x = right - 64;
        bool isHovered = Widgets.AddHitArea(x - 15, top + 8, 30, 40, () => StartDrag(index));
        if (isHovered)
            Widgets.SetTooltip(Translate("Drag to move"), x, middle);
        Window.TrackListScreen.DrawDragHandle(x - 7, middle, isHovered);
    }
}
