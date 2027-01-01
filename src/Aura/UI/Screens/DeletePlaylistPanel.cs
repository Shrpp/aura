namespace Aura;

/// <summary>
/// Asks before deleting a playlist of the user. Spotify deletes it when its owner stops following
/// it, and brings it back when they follow it again, which is how it can be undone.
/// </summary>
internal sealed class DeletePlaylistPanel(MainWindow window) : AppScreen(window)
{
    private const float Width = 460;
    private const float Height = 232;
    private const float Margin = 24;
    private const float CoverSize = 72;
    private const int UndoSeconds = 12;

    private MediaItem _playlist;
    private bool _isDeleting;

    internal RectangleF GetBounds()
    {
        float windowWidth = Window.ClientSize.Width / Canvas.Scale;
        float room = Window.ClientSize.Height / Canvas.Scale - MainWindow.PlayerHeight;
        return new((windowWidth - Width) / 2, Math.Max(8, (room - Height) / 2), Width, Height);
    }

    internal void Open(MediaItem playlist)
    {
        if (Window.PlaylistEditor.HasPlaylistPermission())
            Show(playlist);
    }

    internal void Show(MediaItem playlist)
    {
        _playlist = playlist;
        Window.ToggleOverlay(MainWindow.Overlay.DeletePlaylist);
    }

    internal void Draw(float x, float y)
    {
        float left = x + Margin;
        Canvas.DrawLabel(
            Translate("Delete this playlist?"),
            left,
            y + 16,
            380,
            36,
            21,
            InkColor,
            1
        );
        DrawCover(_playlist.Cover, left, y + 70, CoverSize, Icons.Library);
        float textX = left + CoverSize + 16;
        float textWidth = x + Width - Margin - textX;
        Canvas.DrawLabel(_playlist.Name, textX, y + 72, textWidth, 24, 16, InkColor, 1);
        Canvas.DrawLabel(
            MainWindow.FormatTrackCount(_playlist.Count),
            textX,
            y + 96,
            textWidth,
            20,
            13,
            MutedColor
        );
        Canvas.DrawLabel(
            Translate("It is deleted on all your devices."),
            textX,
            y + 118,
            textWidth,
            20,
            13,
            MutedColor
        );
        string delete = Translate("Delete");
        float deleteWidth = Math.Max(120, Canvas.MeasureText(delete, 14, 1) + 40);
        float buttonsY = y + Height - Margin - 40;
        float deleteX = x + Width - Margin - deleteWidth;
        Widgets.DrawButton(
            delete,
            deleteX,
            buttonsY,
            deleteWidth,
            () =>
            {
                var playlist = _playlist;
                Window.CloseOverlay();
                RunAndReport(() => DeleteAsync(playlist));
            },
            fill: DangerColor,
            ink: OnCoverColor
        );
        string cancel = Translate("Cancel");
        float cancelWidth = Canvas.MeasureText(cancel, 14, 1) + 36;
        Widgets.DrawButton(
            cancel,
            deleteX - 10 - cancelWidth,
            buttonsY,
            cancelWidth,
            Window.CloseOverlay,
            false
        );
    }

    private static string GetUri(MediaItem playlist) => "spotify:playlist:" + playlist.Id;

    internal async Task DeleteAsync(MediaItem playlist)
    {
        // Only what belongs to the user. To leave the playlist of somebody else is another action.
        if (_isDeleting || Window.PlaylistDetails.FindOwn(playlist) == null)
            return;
        _isDeleting = true;
        try
        {
            await Library.SetSavedAsync(GetUri(playlist), playlist, Library.Playlists, save: false);
        }
        finally
        {
            _isDeleting = false;
        }
        if (IsDisposed)
            return;
        Window.TrackListScreen.TrackLists.Remove(
            TrackListScreen.GetListKey(Page.Playlist, playlist)
        );
        Window.HomeScreen.ForgetItem(playlist.Id);
        Window.LeaveItem(playlist.Id);
        ShowToast(
            new Toast(
                Translate("Playlist deleted"),
                playlist.Name,
                playlist.Cover ?? "",
                Translate("Undo"),
                () => RunAndReport(() => RestoreAsync(playlist))
            ),
            UndoSeconds
        );
    }

    private async Task RestoreAsync(MediaItem playlist)
    {
        await Library.SetSavedAsync(GetUri(playlist), playlist, Library.Playlists, save: true);
        if (IsDisposed)
            return;
        // An empty collection does not know whether it was ever read.
        if (Library.Playlists.Items.Count == 0)
            RunAndReport(Library.Playlists.ReloadAsync);
        ShowToast(new Toast(Translate("Playlist restored"), playlist.Name, playlist.Cover ?? ""));
    }
}
