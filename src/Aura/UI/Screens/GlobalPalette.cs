namespace Aura;

/// <summary>
/// The palette over the other apps. It is a window of its own, so the one of Aura stays as it is,
/// even hidden next to the clock. It exists only while it is open. It looks at what this PC knows,
/// and asks Spotify once when the user chooses the last row.
/// </summary>
internal sealed class GlobalPalette : Form
{
    internal const float PaletteWidth = 620;
    private const float FieldHeight = 46;
    private const float EdgePadding = 12;
    private const float ListTop = EdgePadding + FieldHeight + 8;
    private const float FooterHeight = 44;
    private const float HeartRoom = 34;
    private const int MaxRows = 8;
    private const int ToolWindow = 0x80;

    private readonly MainWindow _window;
    private readonly Canvas _canvas = new();
    private readonly PaletteSearch _finder = new();
    private readonly List<PaletteEntry> _lists;
    private readonly IntPtr _previousWindow;
    private Point _pointer = Cursor.Position;
    internal bool IsBusy { get; private set; }
    private bool _isClosing;

    internal TextBox Box { get; } = new() { BorderStyle = BorderStyle.None, MaxLength = 100 };
    internal List<PaletteEntry> Rows { get; private set; } = [];
    internal int Index { get; private set; }

    /// <summary>Why the last action failed. It takes the place of the keys.</summary>
    internal string Problem { get; private set; } = "";

    private PaletteEntry Selected => Index < Rows.Count ? Rows[Index] : null;

    /// <param name="previousWindow">The one that gets the keyboard back.</param>
    internal GlobalPalette(MainWindow window, IntPtr previousWindow)
    {
        _window = window;
        _previousWindow = previousWindow;
        _lists = window.QuickPalette.GetPaletteLists().ToList();
        Text = "Aura";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = ToColor(PanelColor);
        Box.BackColor = ToColor(FieldColor);
        Box.ForeColor = ToColor(InkColor);
        Box.PlaceholderText = Translate("Song, artist or playlist");
        Box.TextChanged += (s, e) => FindRows();
        Controls.Add(Box);
        PlaceOnScreen();
        FindRows();
    }

    /// <summary>Alt Tab does not list it.</summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= ToolWindow;
            return parameters;
        }
    }

    /// <summary>In the screen of the app that the user is looking at, with its own scale.</summary>
    private void PlaceOnScreen()
    {
        var screen =
            _previousWindow == IntPtr.Zero
                ? Screen.FromPoint(Cursor.Position)
                : Screen.FromHandle(_previousWindow);
        var area = screen.WorkingArea;
        // The window takes the scale of the screen where Windows creates it.
        Location = new(area.X + area.Width / 2, area.Y + area.Height / 3);
        _ = Handle;
        MainWindow.RoundWindow(Handle);
        float systemScale = _window.IsTestMode ? 1 : DeviceDpi / 96f;
        _canvas.Scale = Math.Min(
            systemScale * _window.Settings.InterfacePercent / 100f,
            area.Width / (PaletteWidth + 40)
        );
        float tallest = GetHeight(MaxRows) * _canvas.Scale;
        Location = new(
            area.X + (area.Width - _canvas.ToPixels(PaletteWidth)) / 2,
            area.Y + Math.Max(0, (int)((area.Height - tallest) * .38f))
        );
        _window.PlaceField(
            Box,
            EdgePadding + PaletteRow.TextLeft,
            EdgePadding,
            PaletteWidth - 2 * EdgePadding - PaletteRow.TextLeft - 14,
            FieldHeight - 1,
            17,
            _canvas
        );
    }

    private static float GetHeight(int rows) => ListTop + rows * PaletteRow.Height + FooterHeight;

    internal async Task LoadSongsAsync()
    {
        Song[] nearby = [.. _window.Tracks, .. _window.Player.Upcoming];
        var (songs, likedCount) = await PaletteSearch.ReadSongsAsync(_window.LikedSongs, nearby);
        await _window.LikedSongs.PrepareAsync();
        if (IsDisposed)
            return;
        _finder.Songs = songs;
        _finder.LikedCount = likedCount;
        // Rows that came from Spotify, or that the user already moved through, stay.
        if (Index == 0 && !IsBusy)
            FindRows();
    }

    private void FindRows()
    {
        string text = Box.Text.Trim();
        Problem = "";
        ShowRows(
            text == ""
                ? GetFirstRows()
                :
                [
                    .. _finder.Find(text, MaxRows - 1, _lists, [], CreateSongEntry),
                    new(
                        string.Format(Translate("Search Spotify for “{0}”"), text),
                        "",
                        Icons.Search,
                        () => Run(() => SearchSpotifyAsync(text), closes: false)
                    ),
                ]
        );
    }

    private void ShowRows(List<PaletteEntry> rows)
    {
        Rows = rows;
        Index = 0;
        ClientSize = new(
            _canvas.ToPixels(PaletteWidth),
            _canvas.ToPixels(GetHeight(Math.Max(1, rows.Count)))
        );
        Invalidate();
    }

    /// <summary>Before typing: what the user opened from Search, and then their lists.</summary>
    private List<PaletteEntry> GetFirstRows() =>
        _window
            .SearchScreen.RecentSearches.Select(search =>
                search.Song != null ? CreateSongEntry(search.Song)
                : search.Artist != null ? CreateItemEntry(search.Artist, Page.Artist)
                : search.Album != null ? CreateItemEntry(search.Album, Page.Album)
                : search.Playlist != null ? CreateItemEntry(search.Playlist, Page.Playlist)
                : null
            )
            .OfType<PaletteEntry>()
            .Concat(_lists)
            .DistinctBy(entry => entry.Song?.Id ?? entry.Item?.Id)
            .Take(MaxRows)
            .ToList();

    private PaletteEntry CreateSongEntry(Song song, int index) =>
        CreateSongEntry(song) with
        {
            Run = () =>
                Run(() =>
                    _window.QuickPalette.PlaySongAsync(_finder.Songs, _finder.LikedCount, index)
                ),
        };

    private PaletteEntry CreateSongEntry(Song song) =>
        new(
            song.Title,
            song.Artist,
            Icons.MusicNote,
            () => Run(() => _window.QuickPalette.PlaySongAsync([song], 0, 0)),
            song.Cover,
            Song: song
        );

    private static PaletteEntry CreateItemEntry(MediaItem item, Page page) =>
        new(
            item.Name,
            page == Page.Artist ? Translate("Artist")
                : page == Page.Album ? Translate("Album")
                : "Playlist",
            page == Page.Artist ? Icons.Person
                : page == Page.Album ? Icons.Album
                : Icons.List,
            null,
            item.Cover,
            Item: item,
            Page: page
        );

    /// <summary>One request, only when the user asks for it.</summary>
    private async Task SearchSpotifyAsync(string text)
    {
        var result = await _window.Spotify.SendAsync(
            "search?type=track,artist,playlist,album&limit=10&q=" + Uri.EscapeDataString(text)
        );
        if (IsDisposed || Box.Text.Trim() != text)
            return;
        IEnumerable<PaletteEntry> GetItems(
            string section,
            SearchScreen.SearchFilter kind,
            Page page
        )
        {
            List<MediaItem> found = [];
            SearchScreen.AddSearchMatches(result?[section], found, kind);
            return found.Select(item => CreateItemEntry(item, page));
        }
        var songs = SpotifyClient
            .ParseTracks(result?["tracks"])
            .Select(song => CreateSongEntry(song))
            .ToList();
        List<PaletteEntry> rows =
        [
            .. songs.Take(4),
            .. GetItems("artists", SearchScreen.SearchFilter.Artists, Page.Artist).Take(1),
            .. GetItems("albums", SearchScreen.SearchFilter.Albums, Page.Album).Take(2),
            .. GetItems("playlists", SearchScreen.SearchFilter.Playlists, Page.Playlist).Take(1),
        ];
        ShowRows(rows);
        if (rows.Count == 0)
            Problem = Translate("No results with that name.");
    }

    /// <summary>The palette stays until Spotify answers, because it has to tell if it failed.</summary>
    private async void Run(Func<Task> action, bool closes = true)
    {
        if (IsBusy)
            return;
        IsBusy = true;
        Problem = "";
        Invalidate();
        try
        {
            await action();
            if (closes)
                Dismiss();
        }
        catch (Exception ex)
        {
            _window.Notices.ShowError(ex);
            Problem = Notices.Describe(ex);
        }
        IsBusy = false;
        if (!IsDisposed)
            Invalidate();
    }

    private void Play(PaletteEntry entry)
    {
        if (entry.Item != null)
            Run(() => _window.TrackListScreen.PlayWholeListAsync(entry.Item, entry.Page));
        else if (entry.Page == Page.Liked && _finder.LikedCount == 0)
        {
            Problem = Translate("Open Liked Songs once, so that Aura can search inside it.");
            Invalidate();
        }
        else if (entry.Page == Page.Liked)
            Run(() => _window.QuickPalette.PlaySongAsync(_finder.Songs, _finder.LikedCount, 0));
        else
            entry.Run();
    }

    private void ToggleLike(Song song)
    {
        if (_window.Spotify.CanLike)
        {
            // The heart is the answer, so the palette stays.
            Run(() => _window.ToggleLikeAsync(song), closes: false);
            return;
        }
        // The permission is asked in the browser, and Aura explains it in its window.
        Dismiss();
        _window.ShowFromTray();
        _window.RunAndReport(() => _window.ToggleLikeAsync(song));
    }

    internal bool HandleKey(Keys key)
    {
        switch (key)
        {
            case Keys.Escape:
                Dismiss();
                return true;
            case Keys.Up or Keys.Down:
                int step = key == Keys.Down ? 1 : -1;
                if (Rows.Count > 0)
                    Index = (Index + step + Rows.Count) % Rows.Count;
                Problem = "";
                Invalidate();
                return true;
            case Keys.Enter:
                if (Selected != null)
                    Play(Selected);
                return true;
            case Keys.Shift | Keys.Enter:
                if (Selected?.Song is Song added)
                    Run(() => _window.Player.AddToQueueAsync(added));
                return true;
            case Keys.Control | Keys.L:
                if (Selected?.Song is Song liked)
                    ToggleLike(liked);
                return true;
            default:
                return false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) =>
        HandleKey(key) || base.ProcessCmdKey(ref msg, key);

    /// <summary>Closes and gives the keyboard back to the app that had it.</summary>
    internal void Dismiss()
    {
        if (_isClosing || IsDisposed)
            return;
        _isClosing = true;
        if (_previousWindow != IntPtr.Zero && MainWindow.GetForegroundWindow() == Handle)
            SetForegroundWindow(_previousWindow);
        Close();
    }

    /// <summary>The user went to another window, which already has the keyboard.</summary>
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!_isClosing)
            BeginInvoke(Dismiss);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // The text box used one of its fonts.
        if (disposing)
            _canvas.Dispose();
    }

    private int FindRow(Point place)
    {
        float y = place.Y / _canvas.Scale - ListTop;
        int row = (int)MathF.Floor(y / PaletteRow.Height);
        return row >= 0 && row < Rows.Count ? row : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        // A pointer that rests where the palette opens must not choose for someone who types.
        if (Cursor.Position == _pointer)
            return;
        _pointer = Cursor.Position;
        int row = FindRow(e.Location);
        Cursor = row >= 0 ? Cursors.Hand : Cursors.Default;
        if (row < 0 || row == Index)
            return;
        Index = row;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        int row = FindRow(e.Location);
        if (e.Button != MouseButtons.Left || row < 0)
            return;
        Index = row;
        bool isOnHeart = e.X / _canvas.Scale > PaletteWidth - EdgePadding - HeartRoom;
        if (isOnHeart && Rows[row].Song is Song song)
            ToggleLike(song);
        else
            Play(Rows[row]);
    }

    protected override void OnPaint(PaintEventArgs e) => DrawPalette(e.Graphics);

    internal void DrawPalette(Graphics graphics) => _canvas.DrawOn(graphics, () =>
        {
            const float width = PaletteWidth - 2 * EdgePadding;
            float height = GetHeight(Math.Max(1, Rows.Count));
            _canvas.FillRoundedRect(0, 0, PaletteWidth, height, PanelColor);
            _window.DrawField(Box, EdgePadding, EdgePadding, width, FieldHeight, _canvas);
            _canvas.DrawIcon(
                Icons.Search,
                EdgePadding + PaletteRow.IconLeft,
                EdgePadding + FieldHeight / 2,
                18,
                _window.Backdrop.AccentColor
            );
            // The pictures of the tests do not include the real text box.
            if (_window.IsTestMode)
                _canvas.DrawLabel(
                    Box.Text == "" ? Box.PlaceholderText : Box.Text,
                    EdgePadding + PaletteRow.TextLeft,
                    EdgePadding,
                    width - PaletteRow.TextLeft,
                    FieldHeight,
                    17,
                    Box.Text == "" ? MutedColor : InkColor
                );
            for (int i = 0; i < Rows.Count; i++)
                DrawRow(i, ListTop + i * PaletteRow.Height, width);
            DrawFooter(height - FooterHeight, width);
        });

    private void DrawRow(int index, float y, float width)
    {
        var entry = Rows[index];
        bool isSelected = index == Index;
        PaletteRow.Draw(
            _canvas,
            _window.CoverStore,
            entry,
            EdgePadding,
            y,
            width,
            isSelected,
            HeartRoom - 6
        );
        if (entry.Song == null)
            return;
        bool isLiked = _window.FindSavedEdition(entry.Song) != null;
        if (isLiked || isSelected)
            _canvas.DrawIcon(
                isLiked ? Icons.HeartFilled : Icons.Heart,
                EdgePadding + width - HeartRoom / 2,
                y + PaletteRow.Height / 2,
                15,
                isLiked ? _window.Backdrop.AccentColor : MutedColor
            );
    }

    /// <summary>What each key does with the chosen row.</summary>
    private void DrawFooter(float y, float width)
    {
        float middle = y + FooterHeight / 2 + 1;
        _canvas.DrawRule(EdgePadding, y + 5, width);
        string note = IsBusy ? Translate("Asking Spotify…") : Problem;
        if (note != "")
        {
            _canvas.DrawLabel(note, EdgePadding + 10, middle - 12, width - 20, 24, 13, InkColor, 1);
            return;
        }
        float x = EdgePadding + 10;
        void DrawHint(string keys, string action)
        {
            const float size = 20;
            x += _canvas.MeasureKeys(keys, size);
            _canvas.DrawKeys(keys, x, middle, size);
            float textWidth = _canvas.MeasureText(action, 13) + 4;
            _canvas.DrawLabel(action, x + 8, middle - 12, textWidth, 24, 13, MutedColor);
            x += textWidth + 24;
        }
        if (Selected != null)
            DrawHint(
                "Enter",
                Selected.Icon == Icons.Search ? Translate("Search Spotify") : Translate("Play")
            );
        if (Selected?.Song is not Song song)
            return;
        DrawHint("Shift Enter", Translate("Add to queue"));
        DrawHint(
            "Ctrl L",
            _window.FindSavedEdition(song) != null
                ? Translate("Remove from Liked Songs")
                : Translate("Add to Liked Songs")
        );
    }
}
