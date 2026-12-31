namespace Aura;

/// <summary>Changes the cover, the name, the description and the privacy of a playlist of the user.</summary>
internal sealed partial class PlaylistDetails(MainWindow window) : AppScreen(window)
{
    /// <summary>The one of the app of Spotify.</summary>
    private const int MaxDescriptionLength = 300;

    /// <summary>
    /// Spotify takes a while to give the address of a new cover, so Aura asks a few times.
    /// </summary>
    private static readonly int[] CoverChecks = [3, 8, 20];

    /// <summary>The playlist in the panel, or null when it is closed.</summary>
    internal MediaItem Edited { get; private set; }

    /// <summary>What is chosen in the panel. It has no value if Spotify did not say it.</summary>
    private bool? _isPublic;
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
        Box.TextChanged += (s, e) => Invalidate();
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
    }

    internal void Show(MediaItem playlist)
    {
        if (Window.OpenOverlay != MainWindow.Overlay.None)
            Window.CloseOverlay();
        Edited = playlist;
        _isPublic = playlist.IsPublic;
        Window.ToggleOverlay(MainWindow.Overlay.PlaylistDetails);
        Window.InputBox.PlaceholderText = Translate("Name");
        Window.InputBox.Text = playlist.Name;
        Box.Text = playlist.Description;
        Box.PlaceholderText = Translate("Add a description");
        Window.LayoutInputs();
        Window.InputBox.Focus();
        Window.InputBox.SelectAll();
    }

    /// <summary>A single paragraph, as Spotify keeps it.</summary>
    private string WrittenDescription => Regex.Replace(Box.Text, @"\s+", " ").Trim();

    private bool HasChanges =>
        Edited != null
        && (
            _newJpeg != null
            || Window.InputBox.Text.Trim() != Edited.Name
            || WrittenDescription != Edited.Description
            || _isPublic != Edited.IsPublic
        );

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
        if (!HasChanges)
        {
            Window.CloseOverlay();
            return;
        }
        string id = Edited.Id;
        string name = Window.InputBox.Text.Trim();
        string description = WrittenDescription;
        bool? isPublic = _isPublic;
        if (name == "")
        {
            ShowToast(Translate("Write a name for the playlist."));
            return;
        }
        // Only what changed, so that nothing written on another device is lost.
        Dictionary<string, object> changes = [];
        if (name != Edited.Name)
            changes["name"] = name;
        if (description != Edited.Description)
            changes["description"] = description;
        if (isPublic != Edited.IsPublic)
            changes["public"] = isPublic;
        IsSaving = true;
        Invalidate();
        try
        {
            if (changes.Count > 0)
            {
                await Spotify.SendAsync("playlists/" + id, "PUT", changes);
                if (IsDisposed)
                    return;
                MediaItem Apply(MediaItem item) =>
                    item with
                    {
                        Name = name,
                        Description = description,
                        IsPublic = isPublic,
                    };
                Update(id, Apply);
                // If the cover fails, trying again only sends the cover.
                if (Edited?.Id == id)
                    Edited = Apply(Edited);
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
            Library.Versions.ExpectOwnChange(Library.FindPlaylist(new(id, name)));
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
}
