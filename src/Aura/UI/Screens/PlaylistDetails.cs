using System.Net;

namespace Aura;

/// <summary>Changes the cover, the name and the description of a playlist of the user.</summary>
internal sealed partial class PlaylistDetails(MainWindow window) : AppScreen(window)
{
    internal const float Height = 318;
    private const float Margin = 24;
    private const float CoverTop = 68;
    private const float CoverSize = 148;
    private const float FieldLeft = Margin + CoverSize + 18;
    private const float NameHeight = 44;
    private const float DescriptionTop = CoverTop + NameHeight + 10;
    private const float DescriptionHeight = CoverSize - NameHeight - 10;

    /// <summary>The one of the app of Spotify.</summary>
    private const int MaxDescriptionLength = 300;

    /// <summary>
    /// Spotify takes a while to give the address of a new cover, so Aura asks a few times.
    /// </summary>
    private static readonly int[] CoverChecks = [3, 8, 20];

    /// <summary>The playlist in the panel, or null when it is closed.</summary>
    internal MediaItem Edited { get; private set; }

    /// <summary>The description in Spotify, or null while it is not known.</summary>
    private string _savedDescription;
    private string _newCover = "";
    private byte[] _newJpeg;
    internal bool IsSaving { get; private set; }

    internal TextBox Box { get; } =
        new()
        {
            Multiline = true,
            BorderStyle = BorderStyle.None,
            BackColor = ToColor(FieldColor),
            ForeColor = ToColor(InkColor),
            MaxLength = MaxDescriptionLength,
            Visible = false,
        };

    internal void Initialize()
    {
        Window.Controls.Add(Box);
        Box.GotFocus += (s, e) => Invalidate();
        Box.LostFocus += (s, e) => Invalidate();
        Box.KeyDown += (s, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            // The descriptions of Spotify have a single paragraph.
            e.SuppressKeyPress = true;
            RunAndReport(SaveAsync);
        };
    }

    /// <summary>
    /// The playlist as the library knows it, if it belongs to the user. Collaborators can change
    /// the songs, but not this.
    /// </summary>
    internal MediaItem FindOwn(MediaItem playlist)
    {
        string user = Window.PlaylistEditor.OwnUserId;
        return user == ""
            ? null
            : Library.Playlists.Items.Find(item => item.Id == playlist?.Id && item.OwnerId == user);
    }

    internal void Open(MediaItem playlist)
    {
        if (IsSaving || !Window.PlaylistEditor.HasPlaylistPermission())
            return;
        Show(playlist);
        RunAndReport(ReadDescriptionAsync);
    }

    internal void Show(MediaItem playlist)
    {
        if (Window.OpenOverlay != MainWindow.Overlay.None)
            Window.CloseOverlay();
        Edited = playlist;
        _savedDescription = null;
        Window.ToggleOverlay(MainWindow.Overlay.PlaylistDetails);
        Window.InputBox.PlaceholderText = Translate("Name");
        Window.InputBox.Text = playlist.Name;
        Box.Text = "";
        Box.PlaceholderText = Translate("Add a description");
        Window.LayoutInputs();
        Window.InputBox.Focus();
        Window.InputBox.SelectAll();
    }

    private async Task ReadDescriptionAsync()
    {
        var playlist = Edited;
        var answer = await Spotify.TrySendAsync($"playlists/{playlist.Id}?fields=description");
        if (IsDisposed || Edited != playlist || answer == null)
            return;
        // Spotify sends it as it would go in a web page.
        _savedDescription = WebUtility.HtmlDecode(GetText(answer, "description"));
        if (Box.Text == "")
            Box.Text = _savedDescription;
    }

    /// <summary>Leaves what was not saved.</summary>
    internal void Forget()
    {
        Edited = null;
        if (!IsSaving)
            ForgetNewCover();
    }

    private void ForgetNewCover()
    {
        if (Window.CoverStore.Pictures.ContainsKey(_newCover))
            Window.CoverStore.Remove(_newCover);
        _newCover = "";
        _newJpeg = null;
    }

    private void ChooseCover()
    {
        if (IsSaving)
            return;
        if (!Spotify.CanChangeCovers)
        {
            RunAndReport(RequestCoverPermissionAsync);
            return;
        }
        using var dialog = new OpenFileDialog
        {
            Title = Translate("Choose a picture"),
            Filter = Translate("Pictures") + "|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(Window) == DialogResult.OK)
            RunAndReport(() => UseCoverAsync(dialog.FileName));
    }

    /// <summary>
    /// Sessions from earlier versions do not have it. Only those who change a cover are asked.
    /// </summary>
    private async Task RequestCoverPermissionAsync()
    {
        await Window.RequestPermissionAsync(
            Translate("Allow Aura to change covers in your browser, then come back.")
        );
        if (!IsDisposed && Spotify.CanChangeCovers)
            ShowToast(Translate("Ready. Now choose the picture."));
    }

    internal async Task UseCoverAsync(string path)
    {
        var playlist = Edited;
        var (picture, jpeg) = await Task.Run(() => CoverUpload.Prepare(path));
        if (IsDisposed || playlist == null || Edited != playlist || IsSaving)
        {
            picture.Dispose();
            return;
        }
        ForgetNewCover();
        _newCover = CoverStore.LocalPrefix + Guid.NewGuid();
        _newJpeg = jpeg;
        Window.CoverStore.Pictures[_newCover] = picture;
        Invalidate();
    }

    internal async Task SaveAsync()
    {
        if (IsSaving || Edited == null)
            return;
        string id = Edited.Id;
        string name = Window.InputBox.Text.Trim();
        string description = Regex.Replace(Box.Text, @"\s+", " ").Trim();
        if (name == "")
        {
            ShowToast(Translate("Write a name for the playlist."));
            return;
        }
        // Only what changed, so that nothing written on another device is lost.
        Dictionary<string, object> changes = [];
        if (name != Edited.Name)
            changes["name"] = name;
        if (description != (_savedDescription ?? ""))
            changes["description"] = description;
        IsSaving = true;
        Invalidate();
        try
        {
            if (changes.Count > 0)
            {
                await Spotify.SendAsync("playlists/" + id, "PUT", changes);
                if (IsDisposed)
                    return;
                Update(id, item => item with { Name = name });
                // If the cover fails, trying again only sends the cover.
                if (Edited?.Id == id)
                {
                    Edited = Edited with { Name = name };
                    _savedDescription = description;
                }
            }
            if (_newJpeg != null)
            {
                await Spotify.SendAsync($"playlists/{id}/images", "PUT", _newJpeg);
                if (IsDisposed)
                    return;
                string cover = _newCover;
                string earlierCover = FindOwn(new(id, ""))?.Cover ?? "";
                _newCover = "";
                _newJpeg = null;
                Update(id, item => item with { Cover = cover });
                RunAndReport(() => ReadNewCoverAsync(id, cover, earlierCover));
            }
        }
        finally
        {
            IsSaving = false;
            // It closed while it was saving, and Spotify refused the cover.
            if (Edited == null && !IsDisposed)
                ForgetNewCover();
            Invalidate();
        }
        if (Edited?.Id == id)
            Window.CloseOverlay();
        ShowToast(Translate("Playlist updated."), 3);
    }

    /// <summary>Changes the picture of this PC for the address of the same one in Spotify.</summary>
    private async Task ReadNewCoverAsync(string id, string cover, string earlierCover)
    {
        foreach (int seconds in CoverChecks)
        {
            await Task.Delay(IsTestMode ? 1 : seconds * 1000);
            if (IsDisposed || !Spotify.Connected)
                return;
            string address = GetImageUrl(
                await Spotify.TrySendAsync($"playlists/{id}?fields=images")
            );
            if (IsDisposed)
                return;
            if (address == "" || address == earlierCover)
                continue;
            Window.CoverStore.Rename(cover, address);
            // Another cover may have been chosen meanwhile.
            Update(id, item => item.Cover == cover ? item with { Cover = address } : item);
            return;
        }
    }

    /// <summary>In the library, on the page and in those where Back returns.</summary>
    private void Update(string id, Func<MediaItem, MediaItem> change)
    {
        var playlists = Library.Playlists.Items;
        int index = playlists.FindIndex(item => item.Id == id);
        if (index >= 0)
            playlists[index] = change(playlists[index]);
        if (Window.CurrentItem?.Id == id)
            Window.CurrentItem = change(Window.CurrentItem);
        for (int i = 0; i < Window.History.Count; i++)
            if (Window.History[i].Item?.Id == id)
                Window.History[i] = Window.History[i] with
                {
                    Item = change(Window.History[i].Item),
                };
        Invalidate();
    }

    private PointF Corner =>
        new(
            Window.ClientSize.Width / Canvas.Scale
                - MainWindow.OverlayWidth
                - MainWindow.FloatingMargin,
            Window.ClientSize.Height / Canvas.Scale
                - MainWindow.PlayerHeight
                - MainWindow.FloatingMargin
                - Height
        );

    private static float FieldWidth => MainWindow.OverlayWidth - FieldLeft - Margin;

    internal void Layout()
    {
        bool isShown =
            Window.OpenOverlay == MainWindow.Overlay.PlaylistDetails && !Window.IsMiniPlayer;
        Box.Visible = isShown;
        if (!isShown)
            return;
        Box.AccessibleName = Translate("Description");
        var corner = Corner;
        float x = corner.X + FieldLeft + 14;
        float width = FieldWidth - 28;
        Window.PlaceField(Window.InputBox, x, corner.Y + CoverTop, width, NameHeight - 1, 16);
        Window.PlaceField(Box, x, corner.Y + DescriptionTop, width, 40, 14);
        Box.SetBounds(
            0,
            Canvas.ToPixels(corner.Y + DescriptionTop + 10),
            0,
            Canvas.ToPixels(DescriptionHeight - 18),
            BoundsSpecified.Y | BoundsSpecified.Height
        );
    }

    internal void Draw(float x, float y)
    {
        Canvas.DrawLabel(Translate("Edit details"), x + Margin, y + 16, 380, 36, 21, InkColor, 1);
        DrawEditableCover(
            _newCover != "" ? _newCover : Edited?.Cover,
            x + Margin,
            y + CoverTop,
            CoverSize,
            ChooseCover
        );
        float left = x + FieldLeft;
        Window.DrawField(Window.InputBox, left, y + CoverTop, FieldWidth, NameHeight);
        Window.DrawField(Box, left, y + DescriptionTop, FieldWidth, DescriptionHeight);
        float buttonsY = y + CoverTop + CoverSize + 28;
        string save = IsSaving ? Translate("Saving…") : Translate("Save");
        float saveWidth = Math.Max(120, Canvas.MeasureText(save, 14, 1) + 40);
        Widgets.DrawButton(save, x + Margin, buttonsY, saveWidth, () => RunAndReport(SaveAsync));
        string choose = Translate("Choose a picture");
        Widgets.DrawButton(
            choose,
            x + Margin + saveWidth + 10,
            buttonsY,
            Canvas.MeasureText(choose, 14, 1) + 40,
            ChooseCover,
            false
        );
    }

    /// <summary>A cover that offers to change it when the pointer is over it.</summary>
    internal void DrawEditableCover(string cover, float x, float y, float size, Action action)
    {
        DrawCover(cover, x, y, size, Icons.Library);
        bool isHovered = Widgets.AddHitArea(x, y, size, size, action);
        float shown = Widgets.IsLastAreaFocused ? 1 : Widgets.GetHoverAmount(isHovered);
        if (shown <= 0)
            return;
        Canvas.FillShape(
            x,
            y,
            size,
            size,
            Color.FromArgb((int)(150 * shown), Color.Black),
            GetCoverRadius(size)
        );
        Canvas.DrawIcon(Icons.Edit, x + size / 2, y + size / 2, size * .2f, 0xffffff);
    }
}
