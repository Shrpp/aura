namespace Aura;

/// <summary>
/// Several songs of a list at once. Ctrl adds one, Shift adds all up to there, and with a
/// selection a plain click also adds or removes, so that no music starts by accident.
/// </summary>
internal sealed partial class TrackListScreen
{
    internal const int MaxQueuedAtOnce = 40;
    internal HashSet<string> SelectedIds { get; } = [];
    private int _selectionAnchor;
    internal List<Song> SelectedTracks =>
        ShownTracks.Where(track => SelectedIds.Contains(track.Id)).ToList();

    internal void ClickShownTrack(int index, Keys modifiers)
    {
        var shown = ShownTracks;
        if (index >= shown.Count)
            return;
        bool addsRange = modifiers.HasFlag(Keys.Shift);
        if (!addsRange && !modifiers.HasFlag(Keys.Control) && SelectedIds.Count == 0)
        {
            PlayShownTrack(shown[index]);
            return;
        }
        if (addsRange && SelectedIds.Count > 0)
        {
            int first = Math.Min(index, _selectionAnchor);
            int last = Math.Min(Math.Max(index, _selectionAnchor), shown.Count - 1);
            for (int i = first; i <= last; i++)
                SelectedIds.Add(shown[i].Id);
        }
        else if (!SelectedIds.Remove(shown[index].Id))
            SelectedIds.Add(shown[index].Id);
        _selectionAnchor = index;
        Invalidate();
    }

    internal void ClearSelection()
    {
        SelectedIds.Clear();
        Invalidate();
    }

    internal void SelectAllShown()
    {
        if (!CanFilterList)
            return;
        foreach (var track in ShownTracks)
            SelectedIds.Add(track.Id);
        Invalidate();
    }

    /// <summary>Takes the place of the names of the columns while there is a selection.</summary>
    private void DrawSelectionBar(float y)
    {
        var selected = SelectedTracks;
        float x = ContentLeft;
        string count = string.Format(Translate("{0} selected"), selected.Count);
        Canvas.DrawLabel(count, x, y, 170, ColumnHeaderHeight, 14, InkColor, 1);
        x += Canvas.MeasureText(count, 14, 1) + 28;
        x = DrawSelectionAction(Translate("Add to a playlist…"), x, y, () =>
            Window.PlaylistEditor.OfferPlaylists(
                selected,
                new(Widgets.Pointer.X, y + ColumnHeaderHeight)
            )
        );
        x = DrawSelectionAction(Translate("Add to queue"), x, y, () =>
        {
            ClearSelection();
            RunAndReport(() => Window.AddToQueueAsync(selected));
        });
        if (Window.PlaylistEditor.IsEditablePlaylistPage)
        {
            var playlist = Window.CurrentItem;
            x = DrawSelectionAction(Translate("Remove"), x, y, () =>
            {
                ClearSelection();
                RunAndReport(() =>
                    Window.PlaylistEditor.RemoveFromPlaylistAsync(playlist, selected)
                );
            });
        }
        DrawSelectionAction(Translate("Select all"), x, y, SelectAllShown);
        Widgets.DrawIconButton(
            Icons.Close,
            ContentRight - 14,
            y + ColumnHeaderHeight / 2,
            ClearSelection,
            10
        );
    }

    private float DrawSelectionAction(string label, float x, float y, Action action)
    {
        float width = Canvas.MeasureText(label, 14, 1) + 2;
        bool isHovered = Widgets.AddHitArea(x - 8, y, width + 16, ColumnHeaderHeight, action);
        int color = BlendRgb(MutedColor, InkColor, Widgets.GetHoverAmount(isHovered));
        Canvas.DrawLabel(label, x, y, width, ColumnHeaderHeight, 14, color, 1);
        return x + width + 24;
    }
}
