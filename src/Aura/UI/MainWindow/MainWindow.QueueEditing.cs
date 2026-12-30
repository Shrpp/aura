namespace Aura;

/// <summary>
/// Removes and moves songs of the queue. Spotify has no order for that, so the new queue waits
/// for the end of the song and is sent whole.
/// </summary>
internal sealed partial class MainWindow
{
    private const int MaxSentTracks = 78;

    private bool _isQueueEdited;
    private int _draggedQueueRow = -1;
    private int _dragStartRow;
    private string _dragStartTrackId;
    private float _queueRowsTop;

    internal bool IsQueueShuffled => _shuffledTrackId != "" && !_isQueueEdited;

    private void RemoveFromQueue(int index)
    {
        if (index < 0 || index >= Upcoming.Count)
            return;
        StartCrossfade();
        var order = Upcoming.ToList();
        order.RemoveAt(index);
        RunAndReport(() => ApplyQueueAsync(order));
    }

    private void PlayNext(int index)
    {
        if (index <= 0 || index >= Upcoming.Count)
            return;
        var order = Upcoming.ToList();
        var track = order[index];
        order.RemoveAt(index);
        order.Insert(0, track);
        RunAndReport(() => ApplyQueueAsync(order));
    }

    private void StartQueueDrag(int index)
    {
        // The Enter key also runs the actions of the window, and it cannot drag.
        if (CurrentTrack == null || !IsTestMode && MouseButtons != MouseButtons.Left)
            return;
        _draggedQueueRow = _dragStartRow = index;
        _dragStartTrackId = CurrentTrack.Id;
        Capture = true;
        Invalidate();
    }

    /// <summary>The song takes its new place while the pointer moves.</summary>
    private void DragQueueRow(float y)
    {
        if (_draggedQueueRow >= Upcoming.Count)
            return;
        int row = (int)MathF.Floor((y - _queueRowsTop) / ScrollStep);
        if (row < 0)
            _overlayScroll = Math.Max(0, _overlayScroll - 1);
        int target = Math.Max(0, row) + _overlayScroll;
        // The title of the recommendations takes one row.
        int recommended = FindRecommendedStart();
        if (recommended > 0 && recommended < Upcoming.Count && target > recommended)
            target--;
        target = Math.Clamp(target, 0, Upcoming.Count - 1);
        if (target != _draggedQueueRow)
        {
            var track = Upcoming[_draggedQueueRow];
            Upcoming.RemoveAt(_draggedQueueRow);
            Upcoming.Insert(target, track);
            ShiftRows(_draggedQueueRow, target);
            _draggedQueueRow = target;
        }
        Invalidate();
    }

    private void FinishQueueDrag()
    {
        if (_draggedQueueRow < 0)
            return;
        bool hasMoved = _draggedQueueRow != _dragStartRow;
        _draggedQueueRow = -1;
        Capture = false;
        Invalidate();
        if (!hasMoved)
            return;
        // A song that ended meanwhile changes the queue, so the old order no longer applies.
        if (CurrentTrack?.Id == _dragStartTrackId)
            RunAndReport(() => ApplyQueueAsync(Upcoming.ToList()));
        else
            RunAndReport(() => ReadQueueAsync(false));
    }

    private async Task ApplyQueueAsync(List<Song> order)
    {
        string id = CurrentTrack?.Id;
        if (id == null)
            return;
        order = CompleteWithSource(order);
        _shuffleTicket++;
        _isQueueEdited = true;
        PlaybackSource source = Source;
        if (source != null)
        {
            // Without the address of the playlist, a removed song does not return when the user
            // jumps to another one. The DJ goes on from this same list.
            int current = source.Items.FindIndex(track => track.Id == id);
            Source = source with
            {
                ContextUri = null,
                Items = [.. source.Items.Take(current + 1), .. order],
                FollowsQueue = true,
            };
        }
        await HoldQueueAsync(id, order);
    }

    /// <summary>
    /// Spotify only tells the next 20 songs. Without the rest of the playlist, the music would
    /// stop after them.
    /// </summary>
    private List<Song> CompleteWithSource(List<Song> order)
    {
        int current = Source?.Items.FindIndex(track => track.Id == CurrentTrack.Id) ?? -1;
        if (current >= 0 && _shuffledTrackId == "" && !SpotifyShuffle)
        {
            var visible = Upcoming.Select(track => track.RecordingKey).ToHashSet();
            var hidden = Source
                .Items.Skip(current + 1)
                .Where(track => !visible.Contains(track.RecordingKey));
            order = [.. order, .. hidden];
        }
        return order.Take(MaxSentTracks).ToList();
    }

    /// <summary>The handle to move a song and the cross to remove it, over the row in use.</summary>
    private void DrawQueueRowTools(int index, float right, float top)
    {
        float middle = top + ScrollStep / 2;
        Widgets.DrawIconButton(
            Icons.Close,
            right - 30,
            middle,
            () => RemoveFromQueue(index),
            10,
            false,
            30
        );
        float x = right - 64;
        bool isHovered = Widgets.AddHitArea(x - 15, top + 8, 30, 40, () => StartQueueDrag(index));
        if (isHovered)
            Widgets.SetTooltip(Translate("Drag to move"), x, middle);
        TrackListScreen.DrawDragHandle(x - 7, middle, isHovered);
    }
}
