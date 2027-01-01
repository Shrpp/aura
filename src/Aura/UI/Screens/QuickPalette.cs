namespace Aura;

/// <summary>
/// Ctrl K opens a box that finds an action, a setting, a list or a saved song while the user
/// types. It only looks at what Aura already has, so that it never asks Spotify for anything. The
/// last row passes the text to the search page.
/// </summary>
internal sealed partial class QuickPalette(MainWindow window) : AppScreen(window)
{
    private const float PaletteWidth = 620;
    private const float PaletteFieldHeight = 42;
    private const float PalettePadding = 12;
    private const float PaletteListTop = PalettePadding + PaletteFieldHeight + 8;
    internal const int MaxPaletteRows = 8;

    /// <summary>Songs on this PC. They are only in memory while the palette is open.</summary>
    internal PaletteSearch Finder { get; } = new();
    private List<PaletteEntry> _paletteItems = [];
    private List<PaletteEntry> _paletteSettings = [];
    internal List<PaletteEntry> PaletteRows { get; set; } = [];
    internal int PaletteIndex { get; set; }
    private int _paletteTicket;

    /// <summary>What the shared text box said before a panel took it.</summary>
    internal string PagePlaceholder { get; set; } = "";

    internal RectangleF PaletteField
    {
        get
        {
            var panel = GetBounds();
            return new(
                panel.X + PalettePadding,
                panel.Y + PalettePadding,
                panel.Width - 2 * PalettePadding - 36,
                PaletteFieldHeight
            );
        }
    }

    internal RectangleF GetBounds()
    {
        float windowWidth = Window.ClientSize.Width / Canvas.Scale;
        float room =
            Window.ClientSize.Height / Canvas.Scale
            - MainWindow.PlayerHeight
            - MainWindow.TopBarHeight;
        // The top stays in place while the number of results changes.
        float tallest = PaletteListTop + MaxPaletteRows * PaletteRow.Height + PalettePadding;
        float top = MainWindow.TopBarHeight + Math.Max(4, (room - tallest) * .3f);
        float height = PaletteListTop + PaletteRows.Count * PaletteRow.Height + PalettePadding;
        return new((windowWidth - PaletteWidth) / 2, top, PaletteWidth, height);
    }

    internal void Open()
    {
        // The guide may have a Client ID half written in the same box.
        if (Window.OpenOverlay == MainWindow.Overlay.Welcome)
            return;
        if (Window.OpenOverlay == MainWindow.Overlay.Palette)
        {
            SearchSpotify(Window.InputBox.Text.Trim());
            return;
        }
        if (Window.IsMiniPlayer)
            Window.MiniPlayer.Toggle();
        Window.ToggleOverlay(MainWindow.Overlay.Palette);
        _paletteItems = [.. GetPaletteCommands(), .. GetPaletteLists()];
        _paletteSettings = GetPaletteSettings().ToList();
        Window.InputBox.PlaceholderText = Translate("Song, playlist or setting");
        Window.InputBox.Text = "";
        FindInPalette();
        Window.InputBox.Focus();
        RunAndReport(LoadPaletteSongsAsync);
    }

    internal void Forget()
    {
        _paletteTicket++;
        Finder.Songs = [];
        _paletteItems = [];
        _paletteSettings = [];
        PaletteRows = [];
    }

    private async Task LoadPaletteSongsAsync()
    {
        int ticket = ++_paletteTicket;
        Song[] nearby = [.. Window.Tracks, .. Player.Upcoming];
        var (songs, likedCount) = await PaletteSearch.ReadSongsAsync(LikedSongs, nearby);
        if (ticket != _paletteTicket || IsDisposed)
            return;
        Finder.Songs = songs;
        Finder.LikedCount = likedCount;
        FindInPalette();
    }

    private static PaletteEntry CreateCommand(string name, string keys, string icon, Action run) =>
        new(name, "", icon, run, Keys: keys);

    private IEnumerable<PaletteEntry> GetPaletteCommands()
    {
        yield return CreateCommand(
            Translate("Search Spotify"),
            TopBar.SearchKeys,
            Icons.Search,
            () => Navigate(Page.Search)
        );
        yield return CreateCommand(
            Translate("Full screen"),
            "F11",
            Icons.FullScreen,
            Window.ToggleFullScreen
        );
        yield return CreateCommand(Translate("Lyrics"), "Ctrl L", Icons.Microphone, () =>
            Navigate(Page.NowPlaying)
        );
        yield return CreateCommand(Translate("Aura DJ"), "", Icons.Album, () =>
            Window.ToggleOverlay(MainWindow.Overlay.Dj)
        );
        yield return CreateCommand(Translate("Queue"), "Ctrl Q", Icons.Queue, () =>
            Window.ToggleOverlay(MainWindow.Overlay.Queue)
        );
        yield return CreateCommand(Translate("Shuffle queue"), "", Icons.Shuffle, () =>
            RunAndReport(Window.QueuePanel.ShuffleAsync)
        );
        yield return CreateCommand(
            Translate("Mini player"),
            "Ctrl M",
            Icons.MiniPlayer,
            Window.MiniPlayer.Toggle
        );
        yield return CreateCommand(
            Translate("Go to the current song"),
            "Ctrl J",
            Icons.Locate,
            () => RunAndReport(Window.TrackListScreen.GoToCurrentTrackAsync)
        );
        yield return CreateCommand(
            IsLight ? Translate("Use the dark theme") : Translate("Use the light theme"),
            "",
            Icons.Contrast,
            () => Window.ChangeSetting(() => Settings.Theme = IsLight ? Theme.Dark : Theme.Light)
        );
        yield return CreateCommand(
            Translate("Play or pause"),
            Translate("Space"),
            Player.IsPlaying ? Icons.Pause : Icons.Play,
            () => RunAndReport(Player.TogglePlaybackAsync)
        );
        if (
            Window.Page == Page.Playlist
            && Window.FindEditable(Window.CurrentItem) is MediaItem own
        )
            yield return CreateCommand(Translate("Find repeated songs"), "", Icons.Search, () =>
                Window.DuplicatesScreen.Open(own)
            );
        yield return CreateCommand(Translate("New playlist"), "", Icons.Add, () =>
            Window.PlaylistEditor.OpenNewPlaylist()
        );
        yield return CreateCommand(Translate("Home"), "", Icons.Home, () => Navigate(Page.Home));
        yield return CreateCommand(Translate("Collection"), "", Icons.Library, () =>
            Navigate(Page.Playlists)
        );
        yield return CreateCommand(Translate("Releases"), "", Icons.Library, () =>
            Navigate(Page.Releases)
        );
        yield return CreateCommand(Translate("Made by Spotify"), "", Icons.Library, () =>
            Navigate(Page.SpotifyLists)
        );
        yield return CreateCommand(Translate("Devices"), "", Icons.Devices, () =>
            Navigate(Page.Devices)
        );
        yield return CreateCommand(
            Translate("Audio on this PC"),
            "",
            Icons.Computer,
            Window.SoloistScreen.Open
        );
        yield return CreateCommand(Translate("Report a problem"), "", Icons.Warning, () =>
            Navigate(Page.Report)
        );
    }

    internal IEnumerable<PaletteEntry> GetPaletteLists()
    {
        yield return new(
            Translate("Liked Songs"),
            "Playlist",
            Icons.HeartFilled,
            () => Navigate(Page.Liked),
            Page: Page.Liked
        );
        foreach (var item in Library.Playlists.Items)
            yield return new(
                item.Name,
                "Playlist",
                Icons.List,
                () => Navigate(Page.Playlist, item),
                item.Cover,
                Item: item,
                Page: Page.Playlist
            );
        foreach (var item in Library.Albums.Items)
            yield return new(
                item.Name,
                Translate("Album"),
                Icons.Album,
                () => Navigate(Page.Album, item),
                item.Cover,
                Item: item,
                Page: Page.Album
            );
        foreach (var item in Library.Artists.Items)
            yield return new(
                item.Name,
                Translate("Artist"),
                Icons.Person,
                () => Window.OpenArtist(item),
                item.Cover,
                Item: item,
                Page: Page.Artist
            );
    }

    private IEnumerable<PaletteEntry> GetPaletteSettings()
    {
        foreach (
            SettingsScreen.SettingsSection section in Enum.GetValues<SettingsScreen.SettingsSection>()
        )
            yield return CreateSettingEntry(
                SettingsScreen.GetSectionName(section),
                section,
                Translate("Settings")
            );
        // The rows that people look for by name, with the section that holds each one.
        (string Name, SettingsScreen.SettingsSection Section)[] settings =
        [
            (Translate("Permissions"), SettingsScreen.SettingsSection.Account),
            (Translate("Sign out"), SettingsScreen.SettingsSection.Account),
            (Translate("Output"), SettingsScreen.SettingsSection.Playback),
            (Translate("Continue with recommendations"), SettingsScreen.SettingsSection.Playback),
            (Translate("Keep playing when closed"), SettingsScreen.SettingsSection.Data),
            (Translate("Fade between songs"), SettingsScreen.SettingsSection.Playback),
            (Translate("Turn music off after"), SettingsScreen.SettingsSection.Playback),
            (Translate("Theme"), SettingsScreen.SettingsSection.Appearance),
            (Translate("Cover light"), SettingsScreen.SettingsSection.Appearance),
            (Translate("Light intensity"), SettingsScreen.SettingsSection.Appearance),
            (Translate("Interface size"), SettingsScreen.SettingsSection.Appearance),
            (Translate("Animations"), SettingsScreen.SettingsSection.Appearance),
            (Translate("Accept other editions"), SettingsScreen.SettingsSection.Lyrics),
            (Translate("Lyrics in the mini player"), SettingsScreen.SettingsSection.Lyrics),
            (Translate("Timing adjustment"), SettingsScreen.SettingsSection.Lyrics),
            (Translate("Shortcuts across Windows"), SettingsScreen.SettingsSection.Keyboard),
            (Translate("Palette over other apps"), SettingsScreen.SettingsSection.Keyboard),
            (Translate("Saved covers"), SettingsScreen.SettingsSection.Data),
            (Translate("What the DJ learned"), SettingsScreen.SettingsSection.Data),
            (Translate("Open with Windows"), SettingsScreen.SettingsSection.Data),
            (Translate("DJ button"), SettingsScreen.SettingsSection.Appearance),
            (Translate("Report a problem"), SettingsScreen.SettingsSection.Contact),
            (Translate("What's new"), SettingsScreen.SettingsSection.About),
            (Translate("Terms of use"), SettingsScreen.SettingsSection.About),
            (Translate("Privacy policy"), SettingsScreen.SettingsSection.About),
        ];
        foreach (var (name, section) in settings)
            yield return CreateSettingEntry(name, section, SettingsScreen.GetSectionName(section));
    }

    private PaletteEntry CreateSettingEntry(
        string name,
        SettingsScreen.SettingsSection section,
        string detail
    ) => new(name, detail, Icons.Settings, () => Window.OpenSettingsPage(section));

    internal void FindInPalette()
    {
        string text = Window.InputBox.Text.Trim();
        PaletteIndex = 0;
        // A pointer that rests on the panel must not choose for someone who types.
        Widgets.Pointer = new(-1, -1);
        if (text == "")
            PaletteRows = _paletteItems.Take(MaxPaletteRows).ToList();
        else
        {
            PaletteRows =
            [
                .. Finder.Find(
                    text,
                    MaxPaletteRows - 1,
                    _paletteItems,
                    _paletteSettings,
                    CreateSongEntry
                ),
                new(
                    string.Format(Translate("Search Spotify for “{0}”"), text),
                    "",
                    Icons.Search,
                    () => SearchSpotify(text),
                    Keys: TopBar.SearchKeys
                ),
            ];
        }
        Invalidate();
    }

    private PaletteEntry CreateSongEntry(Song song, int index)
    {
        // Closing the palette forgets the songs, so the row keeps the list it plays from.
        var songs = Finder.Songs;
        int likedCount = Finder.LikedCount;
        return new(
            song.Title,
            song.Artist,
            Icons.MusicNote,
            () => RunAndReport(() => PlaySongAsync(songs, likedCount, index)),
            song.Cover
        );
    }

    /// <summary>A liked song goes on with the ones after it, as in its list.</summary>
    internal Task PlaySongAsync(List<Song> songs, int likedCount, int index)
    {
        bool isLiked = index < likedCount;
        PlaybackSource source = isLiked
            ? new PlaybackSource(
                Translate("Liked Songs"),
                null,
                songs.Take(likedCount).ToList(),
                ListPath: PlaybackSource.LikedPath
            )
            : new PlaybackSource(Translate("Search"), null, [songs[index]]);
        int start = isLiked ? index : 0;
        return
            Settings.ContinuesWithRecommendations
            && Output.PrefersLocalOutput
            && Output.IsReceiverRunning
            ? Player.PlayWithRecommendationsAsync(source, start)
            : Player.PlaySourceAsync(source, start);
    }

    private void SearchSpotify(string text)
    {
        Navigate(Page.Search);
        if (text == "")
            return;
        Window.InputBox.Text = text;
        Window.InputBox.SelectionStart = text.Length;
    }

    internal void RunPaletteRow(int index)
    {
        if (index < 0 || index >= PaletteRows.Count)
            return;
        PaletteEntry entry = PaletteRows[index];
        Window.CloseOverlay();
        Window.ExecuteAndReport(entry.Run);
    }

    internal bool HandleKey(Keys key)
    {
        if (Window.OpenOverlay != MainWindow.Overlay.Palette || key is not (Keys.Up or Keys.Down))
            return false;
        int step = key == Keys.Down ? 1 : -1;
        if (PaletteRows.Count > 0)
            PaletteIndex = (PaletteIndex + step + PaletteRows.Count) % PaletteRows.Count;
        // The arrows decide from now on, until the pointer moves to another row.
        Widgets.Pointer = new(-1, -1);
        Invalidate();
        return true;
    }

    internal void Draw(float x, float y, float width)
    {
        var field = PaletteField;
        Window.DrawField(Window.InputBox, field.X, field.Y, field.Width, field.Height);
        Canvas.DrawIcon(
            Icons.Search,
            field.X + PaletteRow.IconLeft,
            field.Y + field.Height / 2,
            17,
            MutedColor
        );
        // The pictures of the tests do not include the real text box.
        if (IsTestMode)
            Canvas.DrawLabel(
                Window.InputBox.Text == "" ? Window.InputBox.PlaceholderText : Window.InputBox.Text,
                field.X + PaletteRow.TextLeft,
                field.Y,
                field.Width - PaletteRow.TextLeft - 14,
                field.Height,
                16,
                Window.InputBox.Text == "" ? MutedColor : InkColor
            );
        for (int i = 0; i < PaletteRows.Count; i++)
            DrawPaletteRow(
                i,
                x + PalettePadding,
                y + PaletteListTop + i * PaletteRow.Height,
                width - 2 * PalettePadding
            );
    }

    private void DrawPaletteRow(int index, float x, float y, float width)
    {
        if (Widgets.AddHitArea(x, y, width, PaletteRow.Height, () => RunPaletteRow(index)))
            PaletteIndex = index;
        PaletteRow.Draw(
            Canvas,
            Window.CoverStore,
            PaletteRows[index],
            x,
            y,
            width,
            PaletteIndex == index
        );
    }
}
