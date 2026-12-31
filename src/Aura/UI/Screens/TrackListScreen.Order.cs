namespace Aura;

/// <summary>Moves a song to another place of a playlist that the user can change.</summary>
internal sealed partial class TrackListScreen
{
    internal int DraggedListRow { get; set; } = -1;
    private int _listDragStart;
    private int _listDragGeneration;
    internal float ListRowsTop { get; set; }
    private bool _isMovingTrack;

    /// <summary>
    /// Spotify moves by position. The rows only match it when the list shows its own order and
    /// nothing in it was left out.
    /// </summary>
    internal bool CanReorder =>
        Window.PlaylistEditor.IsEditablePlaylistPage
        && ListView == DefaultListView
        && SelectedIds.Count == 0
        && !_isMovingTrack
        && Window.TrackOffset == Window.Tracks.Count;

    internal void StartListDrag(int index)
    {
        // The Enter key also runs the actions of the window, and it cannot drag.
        if (!CanReorder || !IsTestMode && Control.MouseButtons != MouseButtons.Left)
            return;
        if (!Window.PlaylistEditor.HasPlaylistPermission())
            return;
        DraggedListRow = _listDragStart = index;
        _listDragGeneration = Window.PageGeneration;
        Window.Capture = true;
        Invalidate();
    }

    internal void DragListRow(float y)
    {
        if (_listDragGeneration != Window.PageGeneration || DraggedListRow >= Window.Tracks.Count)
        {
            DraggedListRow = -1;
            return;
        }
        if (y < MainWindow.TopBarHeight + ColumnHeaderHeight)
            Window.ScrollRows(-1);
        else if (y > PlayerTop - 20)
            Window.ScrollRows(1);
        int target = (int)MathF.Floor((y - ListRowsTop) / MainWindow.ScrollStep);
        target = Math.Clamp(target, 0, Window.Tracks.Count - 1);
        MoveRow(DraggedListRow, target);
        DraggedListRow = target;
        Invalidate();
    }

    internal void FinishListDrag()
    {
        if (DraggedListRow < 0)
            return;
        int target = DraggedListRow;
        DraggedListRow = -1;
        Window.Capture = false;
        Invalidate();
        if (target != _listDragStart && _listDragGeneration == Window.PageGeneration)
            RunAndReport(() => SaveMoveAsync(_listDragStart, target));
    }

    /// <summary>The same change from the menu, for the keyboard.</summary>
    internal void MoveTrackBy(Song track, int distance)
    {
        int from = Window.Tracks.IndexOf(track);
        int to = from + distance;
        if (
            !CanReorder
            || from < 0
            || to < 0
            || to >= Window.Tracks.Count
            || !Window.PlaylistEditor.HasPlaylistPermission()
        )
            return;
        MoveRow(from, to);
        Invalidate();
        RunAndReport(() => SaveMoveAsync(from, to));
    }

    private void MoveRow(int from, int to)
    {
        if (from == to)
            return;
        var track = Window.Tracks[from];
        Window.Tracks.RemoveAt(from);
        Window.Tracks.Insert(to, track);
        Window.ShiftRows(from, to);
    }

    private async Task SaveMoveAsync(int from, int to)
    {
        var playlist = Window.CurrentItem;
        var track = Window.Tracks[to];
        int generation = Window.PageGeneration;
        _isMovingTrack = true;
        try
        {
            // Another device may have changed the playlist, and then this would move another song.
            var place = await Spotify.SendAsync(
                $"{PlaylistEditor.GetItemsPath(playlist)}?limit=1&offset={from}"
            );
            if (SpotifyClient.ParseTracks(place).FirstOrDefault()?.Id != track.Id)
                throw new InvalidOperationException(
                    Translate("The playlist changed somewhere else. Open it again to sort it.")
                );
            await Spotify.SendAsync(
                PlaylistEditor.GetItemsPath(playlist),
                "PUT",
                new
                {
                    range_start = from,
                    // Spotify counts the places before taking the song out.
                    insert_before = to > from ? to + 1 : to,
                    range_length = 1,
                }
            );
            TrackLists.Remove(GetListKey(Page.Playlist, playlist));
            Library.Versions.ExpectOwnChange(Library.FindPlaylist(playlist));
        }
        catch
        {
            if (generation == Window.PageGeneration && !IsDisposed)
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
        index == DraggedListRow
        || DraggedListRow < 0
            && Widgets.Pointer.Y >= rowY
            && Widgets.Pointer.Y < rowY + MainWindow.ScrollStep
            && Widgets.Pointer.Y < PlayerTop
            && Window.OpenOverlay == MainWindow.Overlay.None
            && CanReorder;

    internal void DrawDragHandle(float x, float middle, bool isHovered)
    {
        for (int line = -1; line <= 1; line++)
            Canvas.FillGlass(x, middle + line * 5 - 1, 14, 2, isHovered ? 1 : .6f, 1);
    }
}
