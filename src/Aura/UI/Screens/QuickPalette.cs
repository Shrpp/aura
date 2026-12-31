namespace Aura;

/// <summary>
/// Ctrl K opens a box that finds an action, a setting, a list or a saved song while the user
/// types. It only looks at what Aura already has, so that it never asks Spotify for anything. The
/// last row passes the text to the search page.
/// </summary>
internal sealed partial class QuickPalette(MainWindow window) : AppScreen(window)
{
    private const float PaletteWidth = 620;
    private const float PaletteRowHeight = 44;
    private const float PaletteFieldHeight = 42;
    private const float PalettePadding = 12;
    private const float PaletteListTop = PalettePadding + PaletteFieldHeight + 8;
    private const float PaletteIconLeft = 23;
    internal const float PaletteTextLeft = 50;
    internal const int MaxPaletteRows = 8;

    /// <summary>Songs never fill the whole palette, so that a setting is always close.</summary>
    private const int MaxPaletteSongs = 5;

    /// <summary>Songs on this PC. They are only in memory while the palette is open.</summary>
    internal List<Song> PaletteSongs { get; set; } = [];
    internal int PaletteLikedCount { get; set; }
    private List<PaletteEntry> _paletteItems = [];
    private List<PaletteEntry> _paletteSettings = [];
    internal List<PaletteEntry> PaletteRows { get; set; } = [];
    internal int PaletteIndex { get; set; }
    private int _paletteTicket;
    private string[][] _songWords = [];

    /// <summary>What the shared text box said before a panel took it.</summary>
    internal string PagePlaceholder { get; set; } = "";

    internal sealed record PaletteEntry(
        string Name,
        string Detail,
        string Icon,
        Action Run,
        string Cover = null,
        string Keys = ""
    );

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
        float tallest = PaletteListTop + MaxPaletteRows * PaletteRowHeight + PalettePadding;
        float top = MainWindow.TopBarHeight + Math.Max(4, (room - tallest) * .3f);
        float height = PaletteListTop + PaletteRows.Count * PaletteRowHeight + PalettePadding;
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
        PaletteSongs = [];
        _songWords = [];
        _paletteItems = [];
        _paletteSettings = [];
        PaletteRows = [];
    }

    private async Task LoadPaletteSongsAsync()
    {
        int ticket = ++_paletteTicket;
        Song[] nearby = [.. Window.Tracks, .. Player.Upcoming];
        var (songs, likedCount) = await Task.Run(() =>
        {
            var liked = LikedSongs.ReadSaved()?.Tracks ?? [];
            var mixed = Dj.ReadSavedMusic()?.Groups.SelectMany(group => group.Tracks) ?? [];
            var known = liked.Concat(nearby).Concat(mixed).DistinctBy(track => track.Id).ToList();
            return (known, liked.DistinctBy(track => track.Id).Count());
        });
        if (ticket != _paletteTicket || IsDisposed)
            return;
        PaletteSongs = songs;
        _songWords = [];
        PaletteLikedCount = likedCount;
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

    private IEnumerable<PaletteEntry> GetPaletteLists()
    {
        yield return new(Translate("Liked Songs"), "Playlist", Icons.HeartFilled, () =>
            Navigate(Page.Liked)
        );
        foreach (var item in Library.Playlists.Items)
            yield return new(
                item.Name,
                "Playlist",
                Icons.List,
                () => Navigate(Page.Playlist, item),
                item.Cover
            );
        foreach (var item in Library.Albums.Items)
            yield return new(
                item.Name,
                Translate("Album"),
                Icons.Album,
                () => Navigate(Page.Album, item),
                item.Cover
            );
        foreach (var item in Library.Artists.Items)
            yield return new(
                item.Name,
                Translate("Artist"),
                Icons.Person,
                () => Window.OpenArtist(item),
                item.Cover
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
            (Translate("Keep playing when closed"), SettingsScreen.SettingsSection.Playback),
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
            (Translate("Saved covers"), SettingsScreen.SettingsSection.Data),
            (Translate("What the DJ learned"), SettingsScreen.SettingsSection.Data),
            (Translate("Open with Windows"), SettingsScreen.SettingsSection.Data),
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
            const int room = MaxPaletteRows - 1;
            var found = RankPalette(entry => NameMatch.Rank(entry.Name, entry.Detail, text));
            // Names with mistakes only fill the room that the good ones leave.
            if (found.Count < room)
            {
                string[] typed = NameMatch.SplitWords(text);
                found.AddRange(
                    RankPalette(entry =>
                        NameMatch.Rank(entry.Name, entry.Detail, text) == null
                            ? NameMatch.RankWithMistakes(entry.Words, typed)
                            : null
                    )
                );
            }
            PaletteRows = found
                .OrderBy(match => match.Rank)
                .Take(room)
                .Select(match => match.CreateRow())
                .Append(
                    new(
                        string.Format(Translate("Search Spotify for “{0}”"), text),
                        "",
                        Icons.Search,
                        () => SearchSpotify(text),
                        Keys: TopBar.SearchKeys
                    )
                )
                .ToList();
        }
        Invalidate();
    }

    /// <summary>What the search compares. The words are prepared only if there are mistakes.</summary>
    private readonly record struct PaletteName(string Name, string Detail, Func<string[]> GetWords)
    {
        internal string[] Words => GetWords();
    }

    /// <summary>The order is stable: actions, lists, songs and settings that match as well.</summary>
    private List<(int Rank, Func<PaletteEntry> CreateRow)> RankPalette(Func<PaletteName, int?> rank)
    {
        IEnumerable<(int Rank, Func<PaletteEntry> CreateRow)> RankEntries(
            List<PaletteEntry> entries
        )
        {
            foreach (var entry in entries)
                if (
                    rank(new(entry.Name, entry.Detail, () => NameMatch.SplitWords(entry.Name)))
                    is int place
                )
                    yield return (place, () => entry);
        }

        var songs = PaletteSongs
            .Select(
                (song, index) =>
                    (Rank: rank(new(song.Title, song.Artist, () => GetSongWords(index))), index)
            )
            .Where(match => match.Rank != null)
            .OrderBy(match => match.Rank)
            .Take(MaxPaletteSongs)
            .Select(match =>
                (
                    match.Rank.Value,
                    (Func<PaletteEntry>)(
                        () => CreateSongEntry(PaletteSongs[match.index], match.index)
                    )
                )
            );
        return [.. RankEntries(_paletteItems), .. songs, .. RankEntries(_paletteSettings)];
    }

    /// <summary>Kept while the palette is open, because each key asks for all of them again.</summary>
    private string[] GetSongWords(int index)
    {
        if (_songWords.Length != PaletteSongs.Count)
            _songWords = new string[PaletteSongs.Count][];
        var song = PaletteSongs[index];
        return _songWords[index] ??= NameMatch.SplitWords(song.Title + " " + song.Artist);
    }

    private PaletteEntry CreateSongEntry(Song song, int index)
    {
        // Closing the palette forgets the songs, so the row keeps the list it plays from.
        var songs = PaletteSongs;
        int likedCount = PaletteLikedCount;
        return new(
            song.Title,
            song.Artist,
            Icons.MusicNote,
            () => RunAndReport(() => PlayFromPaletteAsync(songs, likedCount, index)),
            song.Cover
        );
    }

    /// <summary>A liked song goes on with the ones after it, as in its list.</summary>
    private Task PlayFromPaletteAsync(List<Song> songs, int likedCount, int index)
    {
        bool isLiked = index < likedCount;
        PlaybackSource source = isLiked
            ? new PlaybackSource(Translate("Liked Songs"), null, songs.Take(likedCount).ToList())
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
            field.X + PaletteIconLeft,
            field.Y + field.Height / 2,
            17,
            MutedColor
        );
        // The pictures of the tests do not include the real text box.
        if (IsTestMode)
            Canvas.DrawLabel(
                Window.InputBox.Text == "" ? Window.InputBox.PlaceholderText : Window.InputBox.Text,
                field.X + PaletteTextLeft,
                field.Y,
                field.Width - PaletteTextLeft - 14,
                field.Height,
                16,
                Window.InputBox.Text == "" ? MutedColor : InkColor
            );
        for (int i = 0; i < PaletteRows.Count; i++)
            DrawPaletteRow(
                i,
                x + PalettePadding,
                y + PaletteListTop + i * PaletteRowHeight,
                width - 2 * PalettePadding
            );
    }

    private void DrawPaletteRow(int index, float x, float y, float width)
    {
        const float pictureSize = 30;
        PaletteEntry entry = PaletteRows[index];
        if (Widgets.AddHitArea(x, y, width, PaletteRowHeight, () => RunPaletteRow(index)))
            PaletteIndex = index;
        bool isSelected = PaletteIndex == index;
        if (isSelected)
            Canvas.FillGlass(x, y + 1, width, PaletteRowHeight - 2, .1f, ControlRadius);
        float middle = y + PaletteRowHeight / 2;
        float iconX = x + PaletteIconLeft;
        int iconColor = isSelected ? InkColor : MutedColor;
        if (!string.IsNullOrEmpty(entry.Cover))
            DrawCover(
                entry.Cover,
                iconX - pictureSize / 2,
                middle - pictureSize / 2,
                pictureSize,
                entry.Icon
            );
        else if (entry.Icon == Icons.Settings)
            DrawGear(Canvas.Graphics, iconX, middle, 18, ToColor(iconColor), 0);
        else
            Canvas.DrawIcon(entry.Icon, iconX, middle, 17, iconColor);
        float detailWidth =
            entry.Keys != ""
                ? Canvas.MeasureKeys(entry.Keys)
                : Math.Min(width * .36f, Canvas.MeasureText(entry.Detail, 13) + 4);
        float nameWidth = width - PaletteTextLeft - detailWidth - 28;
        Canvas.DrawLabel(
            entry.Name,
            x + PaletteTextLeft,
            y,
            nameWidth,
            PaletteRowHeight,
            15,
            InkColor,
            1
        );
        if (entry.Keys != "")
        {
            Canvas.DrawKeys(entry.Keys, x + width - 14, middle);
            return;
        }
        Canvas.DrawLabel(
            entry.Detail,
            x + width - detailWidth - 14,
            y,
            detailWidth,
            PaletteRowHeight,
            13,
            MutedColor,
            0,
            2
        );
    }
}
