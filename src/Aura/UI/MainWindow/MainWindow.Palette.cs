namespace Aura;

/// <summary>
/// Ctrl K opens a box that finds an action, a setting, a list or a saved song while the user
/// types. It only looks at what Aura already has, so that it never asks Spotify for anything. The
/// last row passes the text to the search page.
/// </summary>
internal sealed partial class MainWindow
{
    private const float PaletteWidth = 620;
    private const float PaletteRowHeight = 44;
    private const float PaletteFieldHeight = 42;
    private const float PalettePadding = 12;
    private const float PaletteListTop = PalettePadding + PaletteFieldHeight + 8;
    private const float PaletteIconLeft = 23;
    private const float PaletteTextLeft = 50;
    private const int MaxPaletteRows = 8;

    /// <summary>Songs never fill the whole palette, so that a setting is always close.</summary>
    private const int MaxPaletteSongs = 5;

    private sealed record PaletteEntry(
        string Name,
        string Detail,
        string Icon,
        Action Run,
        string Cover = null,
        string Keys = ""
    );

    /// <summary>Songs on this PC. They are only in memory while the palette is open.</summary>
    private List<Song> _paletteSongs = [];
    private int _paletteLikedCount;
    private List<PaletteEntry> _paletteItems = [];
    private List<PaletteEntry> _paletteSettings = [];
    private List<PaletteEntry> _paletteRows = [];
    private int _paletteIndex;
    private int _paletteTicket;

    /// <summary>What the shared text box said before a panel took it.</summary>
    private string _pagePlaceholder = "";

    private RectangleF PaletteField
    {
        get
        {
            var panel = GetPaletteBounds();
            return new(
                panel.X + PalettePadding,
                panel.Y + PalettePadding,
                panel.Width - 2 * PalettePadding - 36,
                PaletteFieldHeight
            );
        }
    }

    private RectangleF GetPaletteBounds()
    {
        float windowWidth = ClientSize.Width / _canvas.Scale;
        float room = ClientSize.Height / _canvas.Scale - PlayerHeight - TopBarHeight;
        // The top stays in place while the number of results changes.
        float tallest = PaletteListTop + MaxPaletteRows * PaletteRowHeight + PalettePadding;
        float top = TopBarHeight + Math.Max(4, (room - tallest) * .3f);
        float height = PaletteListTop + _paletteRows.Count * PaletteRowHeight + PalettePadding;
        return new((windowWidth - PaletteWidth) / 2, top, PaletteWidth, height);
    }

    private void OpenPalette()
    {
        // The guide may have a Client ID half written in the same box.
        if (_overlay == Overlay.Welcome)
            return;
        if (_overlay == Overlay.Palette)
        {
            SearchSpotify(_inputBox.Text.Trim());
            return;
        }
        if (_isMiniPlayer)
            ToggleMiniPlayer();
        ToggleOverlay(Overlay.Palette);
        _paletteItems = [.. GetPaletteCommands(), .. GetPaletteLists()];
        _paletteSettings = GetPaletteSettings().ToList();
        _inputBox.PlaceholderText = Translate("Song, playlist or setting");
        _inputBox.Text = "";
        FindInPalette();
        _inputBox.Focus();
        RunAndReport(LoadPaletteSongsAsync);
    }

    private void ForgetPalette()
    {
        _paletteTicket++;
        _paletteSongs = [];
        _paletteItems = [];
        _paletteSettings = [];
        _paletteRows = [];
    }

    private async Task LoadPaletteSongsAsync()
    {
        int ticket = ++_paletteTicket;
        Song[] nearby = [.. _tracks, .. _upcoming];
        var (songs, likedCount) = await Task.Run(() =>
        {
            var liked = _likedSongs.ReadSaved()?.Tracks ?? [];
            var mixed = ReadSavedMusic()?.Groups.SelectMany(group => group.Tracks) ?? [];
            var known = liked.Concat(nearby).Concat(mixed).DistinctBy(track => track.Id).ToList();
            return (known, liked.DistinctBy(track => track.Id).Count());
        });
        if (ticket != _paletteTicket || IsDisposed)
            return;
        _paletteSongs = songs;
        _paletteLikedCount = likedCount;
        FindInPalette();
    }

    private static PaletteEntry CreateCommand(string name, string keys, string icon, Action run) =>
        new(name, "", icon, run, Keys: keys);

    private IEnumerable<PaletteEntry> GetPaletteCommands()
    {
        yield return CreateCommand(Translate("Search Spotify"), SearchKeys, Icons.Search, () =>
            Navigate(Page.Search)
        );
        yield return CreateCommand(
            Translate("Full screen"),
            "F11",
            Icons.FullScreen,
            ToggleFullScreen
        );
        yield return CreateCommand(Translate("Lyrics"), "Ctrl L", Icons.Microphone, () =>
            Navigate(Page.NowPlaying)
        );
        yield return CreateCommand(Translate("Aura DJ"), "", Icons.Album, () =>
            ToggleOverlay(Overlay.Dj)
        );
        yield return CreateCommand(Translate("Queue"), "Ctrl Q", Icons.Queue, () =>
            ToggleOverlay(Overlay.Queue)
        );
        yield return CreateCommand(Translate("Shuffle queue"), "", Icons.Shuffle, () =>
            RunAndReport(ShuffleQueueAsync)
        );
        yield return CreateCommand(
            Translate("Mini player"),
            "Ctrl M",
            Icons.MiniPlayer,
            ToggleMiniPlayer
        );
        yield return CreateCommand(
            Translate("Go to the current song"),
            "Ctrl J",
            Icons.Locate,
            () => RunAndReport(GoToCurrentTrackAsync)
        );
        yield return CreateCommand(
            IsLight ? Translate("Use the dark theme") : Translate("Use the light theme"),
            "",
            Icons.Contrast,
            () => ChangeSetting(() => _settings.Theme = IsLight ? Theme.Dark : Theme.Light)
        );
        yield return CreateCommand(
            Translate("Play or pause"),
            Translate("Space"),
            _isPlaying ? Icons.Pause : Icons.Play,
            () => RunAndReport(TogglePlaybackAsync)
        );
        yield return CreateCommand(Translate("New playlist"), "", Icons.Add, () =>
            OpenNewPlaylist()
        );
        yield return CreateCommand(Translate("Home"), "", Icons.Home, () => Navigate(Page.Home));
        yield return CreateCommand(Translate("Collection"), "", Icons.Library, () =>
            Navigate(Page.Playlists)
        );
        yield return CreateCommand(Translate("Devices"), "", Icons.Devices, () =>
            Navigate(Page.Devices)
        );
        yield return CreateCommand(
            Translate("Audio on this PC"),
            "",
            Icons.Computer,
            OpenLocalAudio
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
        foreach (var item in _library.Playlists.Items)
            yield return new(
                item.Name,
                "Playlist",
                Icons.List,
                () => Navigate(Page.Playlist, item),
                item.Cover
            );
        foreach (var item in _library.Albums.Items)
            yield return new(
                item.Name,
                Translate("Album"),
                Icons.Album,
                () => Navigate(Page.Album, item),
                item.Cover
            );
        foreach (var item in _library.Artists.Items)
            yield return new(
                item.Name,
                Translate("Artist"),
                Icons.Person,
                () => OpenArtist(item),
                item.Cover
            );
    }

    private IEnumerable<PaletteEntry> GetPaletteSettings()
    {
        foreach (var section in Enum.GetValues<SettingsSection>())
            yield return CreateSettingEntry(
                GetSectionName(section),
                section,
                Translate("Settings")
            );
        // The rows that people look for by name, with the section that holds each one.
        (string Name, SettingsSection Section)[] settings =
        [
            (Translate("Permissions"), SettingsSection.Account),
            (Translate("Sign out"), SettingsSection.Account),
            (Translate("Output"), SettingsSection.Playback),
            (Translate("Continue with recommendations"), SettingsSection.Playback),
            (Translate("Keep playing when closed"), SettingsSection.Playback),
            (Translate("Fade between songs"), SettingsSection.Playback),
            (Translate("Turn music off after"), SettingsSection.Playback),
            (Translate("Theme"), SettingsSection.Appearance),
            (Translate("Cover light"), SettingsSection.Appearance),
            (Translate("Light intensity"), SettingsSection.Appearance),
            (Translate("Interface size"), SettingsSection.Appearance),
            (Translate("Animations"), SettingsSection.Appearance),
            (Translate("Accept other editions"), SettingsSection.Lyrics),
            (Translate("Lyrics in the mini player"), SettingsSection.Lyrics),
            (Translate("Timing adjustment"), SettingsSection.Lyrics),
            (Translate("Shortcuts across Windows"), SettingsSection.Keyboard),
            (Translate("Saved covers"), SettingsSection.Data),
            (Translate("What the DJ learned"), SettingsSection.Data),
            (Translate("Open with Windows"), SettingsSection.Data),
        ];
        foreach (var (name, section) in settings)
            yield return CreateSettingEntry(name, section, GetSectionName(section));
    }

    private PaletteEntry CreateSettingEntry(string name, SettingsSection section, string detail) =>
        new(name, detail, Icons.Settings, () => OpenSettingsPage(section));

    /// <summary>
    /// How well a name answers the text: 0 starts with it, 1 has a word that does, 2 contains it
    /// and 3 has every word somewhere, also in the detail. Null when it does not.
    /// </summary>
    internal static int? RankMatch(string name, string detail, string text)
    {
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        int place = compare.IndexOf(name, text, options);
        if (place >= 0)
            return place == 0 ? 0
                : char.IsLetterOrDigit(name[place - 1]) ? 2
                : 1;
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word =>
                compare.IndexOf(name, word, options) >= 0
                || compare.IndexOf(detail, word, options) >= 0
            )
            ? 3
            : null;
    }

    private void FindInPalette()
    {
        string text = _inputBox.Text.Trim();
        _paletteIndex = 0;
        // A pointer that rests on the panel must not choose for someone who types.
        _widgets.Pointer = new(-1, -1);
        if (text == "")
            _paletteRows = _paletteItems.Take(MaxPaletteRows).ToList();
        else
        {
            const int room = MaxPaletteRows - 1;
            IEnumerable<(int? Rank, PaletteEntry Item)> Rank(List<PaletteEntry> items) =>
                items.Select(item => (RankMatch(item.Name, item.Detail, text), item));
            var songs = _paletteSongs
                .Select(
                    (song, index) =>
                        (Rank: RankMatch(song.Title, song.Artist, text), Song: song, Index: index)
                )
                .Where(match => match.Rank != null)
                .OrderBy(match => match.Rank)
                .Take(MaxPaletteSongs)
                .Select(match => (match.Rank, Item: CreateSongEntry(match.Song, match.Index)));
            // The order is stable: actions, lists, songs and settings that match as well.
            _paletteRows = Rank(_paletteItems)
                .Concat(songs)
                .Concat(Rank(_paletteSettings))
                .Where(match => match.Rank != null)
                .OrderBy(match => match.Rank)
                .Take(room)
                .Select(match => match.Item)
                .Append(
                    new(
                        string.Format(Translate("Search Spotify for “{0}”"), text),
                        "",
                        Icons.Search,
                        () => SearchSpotify(text),
                        Keys: SearchKeys
                    )
                )
                .ToList();
        }
        Invalidate();
    }

    private PaletteEntry CreateSongEntry(Song song, int index)
    {
        // Closing the palette forgets the songs, so the row keeps the list it plays from.
        var songs = _paletteSongs;
        int likedCount = _paletteLikedCount;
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
        var source = isLiked
            ? new PlaybackSource(Translate("Liked Songs"), null, songs.Take(likedCount).ToList())
            : new PlaybackSource(Translate("Search"), null, [songs[index]]);
        int start = isLiked ? index : 0;
        return _settings.ContinuesWithRecommendations && _prefersLocalOutput && IsReceiverRunning
            ? PlayWithRecommendationsAsync(source, start)
            : PlaySourceAsync(source, start);
    }

    private void SearchSpotify(string text)
    {
        Navigate(Page.Search);
        if (text == "")
            return;
        _inputBox.Text = text;
        _inputBox.SelectionStart = text.Length;
    }

    private void RunPaletteRow(int index)
    {
        if (index < 0 || index >= _paletteRows.Count)
            return;
        var entry = _paletteRows[index];
        CloseOverlay();
        ExecuteAndReport(entry.Run);
    }

    private bool HandlePaletteKey(Keys key)
    {
        if (_overlay != Overlay.Palette || key is not (Keys.Up or Keys.Down))
            return false;
        int step = key == Keys.Down ? 1 : -1;
        if (_paletteRows.Count > 0)
            _paletteIndex = (_paletteIndex + step + _paletteRows.Count) % _paletteRows.Count;
        // The arrows decide from now on, until the pointer moves to another row.
        _widgets.Pointer = new(-1, -1);
        Invalidate();
        return true;
    }

    private void DrawPalette(float x, float y, float width)
    {
        var field = PaletteField;
        DrawField(_inputBox, field.X, field.Y, field.Width, field.Height);
        _canvas.DrawIcon(
            Icons.Search,
            field.X + PaletteIconLeft,
            field.Y + field.Height / 2,
            17,
            MutedColor
        );
        // The pictures of the tests do not include the real text box.
        if (_isTestMode)
            _canvas.DrawLabel(
                _inputBox.Text == "" ? _inputBox.PlaceholderText : _inputBox.Text,
                field.X + PaletteTextLeft,
                field.Y,
                field.Width - PaletteTextLeft - 14,
                field.Height,
                16,
                _inputBox.Text == "" ? MutedColor : InkColor
            );
        for (int i = 0; i < _paletteRows.Count; i++)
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
        var entry = _paletteRows[index];
        if (_widgets.AddHitArea(x, y, width, PaletteRowHeight, () => RunPaletteRow(index)))
            _paletteIndex = index;
        bool isSelected = _paletteIndex == index;
        if (isSelected)
            _canvas.FillGlass(x, y + 1, width, PaletteRowHeight - 2, .1f, ControlRadius);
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
            DrawGear(_canvas.Graphics, iconX, middle, 18, ToColor(iconColor), 0);
        else
            _canvas.DrawIcon(entry.Icon, iconX, middle, 17, iconColor);
        float detailWidth =
            entry.Keys != ""
                ? _canvas.MeasureKeys(entry.Keys)
                : Math.Min(width * .36f, _canvas.MeasureText(entry.Detail, 13) + 4);
        float nameWidth = width - PaletteTextLeft - detailWidth - 28;
        _canvas.DrawLabel(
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
            _canvas.DrawKeys(entry.Keys, x + width - 14, middle);
            return;
        }
        _canvas.DrawLabel(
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
