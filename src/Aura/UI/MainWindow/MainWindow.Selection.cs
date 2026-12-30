namespace Aura;

/// <summary>
/// Several songs of a list at once. Ctrl adds one, Shift adds all up to there, and with a
/// selection a plain click also adds or removes, so that no music starts by accident.
/// </summary>
internal sealed partial class MainWindow
{
    private const int MaxQueuedAtOnce = 40;

    private readonly HashSet<string> _selectedIds = [];
    private int _selectionAnchor;

    private List<Song> SelectedTracks =>
        ShownTracks.Where(track => _selectedIds.Contains(track.Id)).ToList();

    private void ClickShownTrack(int index, Keys modifiers)
    {
        var shown = ShownTracks;
        if (index >= shown.Count)
            return;
        bool addsRange = modifiers.HasFlag(Keys.Shift);
        if (!addsRange && !modifiers.HasFlag(Keys.Control) && _selectedIds.Count == 0)
        {
            PlayShownTrack(shown[index]);
            return;
        }
        if (addsRange && _selectedIds.Count > 0)
        {
            int first = Math.Min(index, _selectionAnchor);
            int last = Math.Min(Math.Max(index, _selectionAnchor), shown.Count - 1);
            for (int i = first; i <= last; i++)
                _selectedIds.Add(shown[i].Id);
        }
        else if (!_selectedIds.Remove(shown[index].Id))
            _selectedIds.Add(shown[index].Id);
        _selectionAnchor = index;
        Invalidate();
    }

    private void ClearSelection()
    {
        _selectedIds.Clear();
        Invalidate();
    }

    private void SelectAllShown()
    {
        if (!CanFilterList)
            return;
        foreach (var track in ShownTracks)
            _selectedIds.Add(track.Id);
        Invalidate();
    }

    /// <summary>Takes the place of the names of the columns while there is a selection.</summary>
    private void DrawSelectionBar(float y)
    {
        var selected = SelectedTracks;
        float x = _contentLeft;
        string count = string.Format(Translate("{0} selected"), selected.Count);
        _canvas.DrawLabel(count, x, y, 170, ColumnHeaderHeight, 14, InkColor, 1);
        x += _canvas.MeasureText(count, 14, 1) + 28;
        x = DrawSelectionAction(Translate("Add to a playlist…"), x, y, () =>
            OfferPlaylists(selected, new(_widgets.Pointer.X, y + ColumnHeaderHeight))
        );
        x = DrawSelectionAction(Translate("Add to queue"), x, y, () =>
        {
            ClearSelection();
            RunAndReport(() => AddToQueueAsync(selected));
        });
        if (IsEditablePlaylistPage)
        {
            var playlist = _currentItem;
            x = DrawSelectionAction(Translate("Remove"), x, y, () =>
            {
                ClearSelection();
                RunAndReport(() => RemoveFromPlaylistAsync(playlist, selected));
            });
        }
        DrawSelectionAction(Translate("Select all"), x, y, SelectAllShown);
        _widgets.DrawIconButton(
            Icons.Close,
            _contentRight - 14,
            y + ColumnHeaderHeight / 2,
            ClearSelection,
            10
        );
    }

    private float DrawSelectionAction(string label, float x, float y, Action action)
    {
        float width = _canvas.MeasureText(label, 14, 1) + 2;
        bool isHovered = _widgets.AddHitArea(x - 8, y, width + 16, ColumnHeaderHeight, action);
        int color = BlendRgb(MutedColor, InkColor, _widgets.GetHoverAmount(isHovered));
        _canvas.DrawLabel(label, x, y, width, ColumnHeaderHeight, 14, color, 1);
        return x + width + 24;
    }

    private async Task AddToQueueAsync(List<Song> tracks)
    {
        var added = tracks.Take(MaxQueuedAtOnce).ToList();
        if (added.Count == 0)
            return;
        if (!TryAddToPendingQueue(added))
        {
            // Only the last one reads the queue again.
            foreach (var track in added.SkipLast(1))
                await TransmitCommandAsync(GetQueueCommand(track), "POST", null);
            await SendPlayerCommandAsync(GetQueueCommand(added[^1]), "POST");
        }
        if (added.Count > 1)
            ShowToast(string.Format(Translate("{0} songs added to the queue."), added.Count), 4);
    }
}
