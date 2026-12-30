namespace Aura;

/// <summary>Moves a song to another place of a playlist that the user can change.</summary>
internal sealed partial class MainWindow
{
    private int _draggedListRow = -1;
    private int _listDragStart;
    private int _listDragGeneration;
    private float _listRowsTop;
    private bool _isMovingTrack;

    /// <summary>
    /// Spotify moves by position. The rows only match it when the list shows its own order and
    /// nothing in it was left out.
    /// </summary>
    private bool CanReorder =>
        IsEditablePlaylistPage
        && _listView == DefaultListView
        && _selectedIds.Count == 0
        && !_isMovingTrack
        && _trackOffset == _tracks.Count;

    private void StartListDrag(int index)
    {
        // The Enter key also runs the actions of the window, and it cannot drag.
        if (!CanReorder || !_isTestMode && MouseButtons != MouseButtons.Left)
            return;
        if (!HasPlaylistPermission())
            return;
        _draggedListRow = _listDragStart = index;
        _listDragGeneration = _pageGeneration;
        Capture = true;
        Invalidate();
    }

    private void DragListRow(float y)
    {
        if (_listDragGeneration != _pageGeneration || _draggedListRow >= _tracks.Count)
        {
            _draggedListRow = -1;
            return;
        }
        if (y < TopBarHeight + ColumnHeaderHeight)
            ScrollRows(-1);
        else if (y > _playerTop - 20)
            ScrollRows(1);
        int target = (int)MathF.Floor((y - _listRowsTop) / ScrollStep);
        target = Math.Clamp(target, 0, _tracks.Count - 1);
        MoveRow(_draggedListRow, target);
        _draggedListRow = target;
        Invalidate();
    }

    private void FinishListDrag()
    {
        if (_draggedListRow < 0)
            return;
        int target = _draggedListRow;
        _draggedListRow = -1;
        Capture = false;
        Invalidate();
        if (target != _listDragStart && _listDragGeneration == _pageGeneration)
            RunAndReport(() => SaveMoveAsync(_listDragStart, target));
    }

    /// <summary>The same change from the menu, for the keyboard.</summary>
    private void MoveTrackBy(Song track, int distance)
    {
        int from = _tracks.IndexOf(track);
        int to = from + distance;
        if (!CanReorder || from < 0 || to < 0 || to >= _tracks.Count || !HasPlaylistPermission())
            return;
        MoveRow(from, to);
        Invalidate();
        RunAndReport(() => SaveMoveAsync(from, to));
    }

    private void MoveRow(int from, int to)
    {
        if (from == to)
            return;
        var track = _tracks[from];
        _tracks.RemoveAt(from);
        _tracks.Insert(to, track);
        ShiftRows(from, to);
    }

    private async Task SaveMoveAsync(int from, int to)
    {
        var playlist = _currentItem;
        var track = _tracks[to];
        int generation = _pageGeneration;
        _isMovingTrack = true;
        try
        {
            // Another device may have changed the playlist, and then this would move another song.
            var place = await _spotify.SendAsync($"{GetItemsPath(playlist)}?limit=1&offset={from}");
            if (SpotifyClient.ParseTracks(place).FirstOrDefault()?.Id != track.Id)
                throw new InvalidOperationException(
                    Translate("The playlist changed somewhere else. Open it again to sort it.")
                );
            await _spotify.SendAsync(
                GetItemsPath(playlist),
                "PUT",
                new
                {
                    range_start = from,
                    // Spotify counts the places before taking the song out.
                    insert_before = to > from ? to + 1 : to,
                    range_length = 1,
                }
            );
            _trackLists.Remove(GetListKey(Page.Playlist, playlist));
        }
        catch
        {
            if (generation == _pageGeneration && !IsDisposed)
            {
                MoveRow(to, from);
                Invalidate();
            }
            throw;
        }
        finally
        {
            _isMovingTrack = false;
        }
    }

    private bool ShowsDragHandle(int index, float rowY) =>
        index == _draggedListRow
        || _draggedListRow < 0
            && _widgets.Pointer.Y >= rowY
            && _widgets.Pointer.Y < rowY + ScrollStep
            && _widgets.Pointer.Y < _playerTop
            && _overlay == Overlay.None
            && CanReorder;

    private void DrawDragHandle(float x, float middle, bool isHovered)
    {
        for (int line = -1; line <= 1; line++)
            _canvas.FillGlass(x, middle + line * 5 - 1, 14, 2, isHovered ? 1 : .6f, 1);
    }
}
