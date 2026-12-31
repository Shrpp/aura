using System.Net;

namespace Aura;

/// <summary>
/// The palette over the other apps. It is drawn and gets its keys without showing it, and no
/// shortcut reaches Windows.
/// </summary>
internal sealed partial class MainWindow
{
    private static void SavePalette(GlobalPalette palette, string dir, string name)
    {
        using var image = new Bitmap(palette.ClientSize.Width, palette.ClientSize.Height);
        using (var graphics = Graphics.FromImage(image))
            palette.DrawPalette(graphics);
        image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
    }

    private static void TestGlobalPalette(Action<bool, string> check, string dir)
    {
        TestShortcutKeys(check, dir);
        var server = new SlowServer();
        using var window = new MainWindow(true, false, new SpotifyClient(server));
        window.FillWithDemoMusic();
        var song = new Song("spotify:track:lantern", "Paper lantern", "Sail", 180000);
        window.Player.Upcoming.AddRange([.. window._demoSongs.Skip(4).Take(5), song]);
        window.Player.IsPlaying = false;
        window.Motion.IsEnabled = false;
        GlobalPalette Open()
        {
            var opened = new GlobalPalette(window, IntPtr.Zero);
            Pump(opened.LoadSongsAsync());
            return opened;
        }

        // After playing, Aura asks for the state of the player by itself.
        bool HasSent(string path, string body = "") =>
            Eventually(() =>
                server.Requests.Any(sent =>
                    sent.Path.StartsWith("/v1/" + path) && sent.Body.Contains(body)
                )
            );
        void Reply(string text)
        {
            server.Requests.Clear();
            server.Reply(text);
        }

        var palette = Open();
        check(
            palette.Rows.Count == 8
                && palette.Rows.All(row => row.Song != null || row.Page != Page.Home),
            "the palette over the other apps opens with music and without actions of the window"
        );
        SavePalette(palette, dir, "global-palette");
        palette.Dismiss();
        window.Settings.InterfacePercent = 150;
        palette = Open();
        check(palette.ClientSize.Width == 930, "the palette follows the size of the interface");
        SavePalette(palette, dir, "global-palette-150");
        palette.Dismiss();
        window.Settings.InterfacePercent = 100;
        palette = Open();
        palette.Box.Text = song.Title;
        check(
            palette.Rows[0].Song?.Id == song.Id
                && palette.Rows[^1].Icon == Icons.Search
                && server.Requests.Count == 0,
            "it finds a song without asking Spotify"
        );
        SavePalette(palette, dir, "global-palette-song");

        palette.HandleKey(Keys.Shift | Keys.Enter);
        check(
            HasSent("me/player/queue?uri=") && !palette.IsDisposed,
            "Shift Enter adds the song to the queue and waits for the answer"
        );
        server.Requests.Clear();
        server.Reply("", HttpStatusCode.InternalServerError);
        check(
            Eventually(() => palette.Problem != "") && !palette.IsDisposed,
            "a failure is told in the palette, because the window of Aura may be hidden"
        );
        SavePalette(palette, dir, "global-palette-problem");
        palette.HandleKey(Keys.Shift | Keys.Enter);
        HasSent("me/player/queue?uri=");
        Reply("");
        check(Eventually(() => palette.IsDisposed), "it closes when the action is done");

        palette = Open();
        palette.Box.Text = song.Title;
        palette.HandleKey(Keys.Enter);
        check(HasSent("me/player/play", song.Id), "Enter plays the song");
        Reply("");
        check(
            Eventually(() => palette.IsDisposed)
                && window.Page == Page.Home
                && window.OpenOverlay == Overlay.None
                && !window.Visible,
            "and the window of Aura stays as it was"
        );

        palette = Open();
        var playlist = window.Library.Playlists.Items[0];
        palette.Box.Text = playlist.Name;
        palette.HandleKey(Keys.Shift | Keys.Enter);
        check(
            server.Requests.All(sent => !sent.Path.Contains("queue?")),
            "a whole playlist does not enter the queue by mistake"
        );
        palette.HandleKey(Keys.Enter);
        check(
            HasSent("me/player/play", "spotify:playlist:" + playlist.Id),
            "Enter plays a playlist without opening it"
        );
        Reply("");
        Eventually(() => palette.IsDisposed);

        palette = Open();
        palette.Box.Text = "nothing like this";
        check(palette.Rows.Count == 1, "without matches only the search of Spotify is left");
        palette.HandleKey(Keys.Enter);
        check(
            HasSent("search?type=track,artist,playlist,album")
                && server.Requests.Count(sent => sent.Path.StartsWith("/v1/search")) == 1,
            "the last row asks Spotify once"
        );
        Reply(
            """
            {"tracks":{"items":[{"uri":"spotify:track:F1","name":"Found song","artists":[{"name":"Sail"}]}]},
             "artists":{"items":[{"id":"F2","name":"Found artist"}]},
             "albums":{"items":[{"id":"F3","name":"Found album","artists":[{"name":"Sail"}]}]},
             "playlists":{"items":[null,{"id":"F4","name":"Found list"}]}}
            """
        );
        check(
            Eventually(() => palette.Rows.Count == 4 && !palette.IsBusy)
                && palette
                    .Rows.Select(row => row.Page)
                    .SequenceEqual([Page.Home, Page.Artist, Page.Album, Page.Playlist]),
            "the results of Spotify take the place of the rows"
        );
        SavePalette(palette, dir, "global-palette-spotify");
        palette.HandleKey(Keys.Down);
        palette.HandleKey(Keys.Enter);
        check(HasSent("me/player/play", "spotify:artist:F2"), "an artist plays too");
        Reply("");
        Eventually(() => palette.IsDisposed);

        palette = Open();
        palette.HandleKey(Keys.Up);
        check(palette.Index == palette.Rows.Count - 1, "the arrows go around");
        palette.HandleKey(Keys.Escape);
        check(
            palette.IsDisposed && server.Requests.All(sent => sent.Path == "/v1/me/player"),
            "Esc closes without doing anything"
        );

        window.ChangeSetting(() => window.Settings.Theme = Theme.Light);
        SetLanguage("de");
        palette = Open();
        palette.Box.Text = song.Title;
        SavePalette(palette, dir, "global-palette-light-de");
        palette.Dismiss();
        SetLanguage("en");
        window.ChangeSetting(() => window.Settings.Theme = Theme.Dark);
    }

    private static void TestShortcutKeys(Action<bool, string> check, string dir)
    {
        const Keys controlAlt = Keys.Control | Keys.Alt;
        check(
            ShortcutKeys.IsAllowed(controlAlt | Keys.K)
                && ShortcutKeys.IsAllowed(Keys.Control | Keys.Shift | Keys.F5)
                && !ShortcutKeys.IsAllowed(Keys.Control | Keys.C)
                && !ShortcutKeys.IsAllowed(Keys.F5)
                && !ShortcutKeys.IsAllowed(controlAlt | Keys.Delete)
                && ShortcutKeys.IsOnlyModifier(Keys.Control | Keys.ControlKey)
                && !ShortcutKeys.WritesCharacter(Keys.Control | Keys.Shift | Keys.K)
                && ShortcutKeys.Describe(controlAlt | Keys.D7) == "Ctrl Alt 7",
            "a shortcut needs two modifiers and a common key"
        );

        using var window = new MainWindow(true, false, new SpotifyClient(new FakeSpotifyServer()));
        window.Motion.IsEnabled = false;
        _ = window.Handle;
        List<(int Id, Keys Keys)> asked = [];
        const Keys taken = Keys.Control | Keys.Shift | Keys.F9;
        const Keys free = Keys.Control | Keys.Shift | Keys.F8;
        window.RegisterShortcut = (id, keys) =>
        {
            asked.Add((id, keys));
            return keys != taken;
        };
        window.ChangeSetting(() => { });
        check(
            asked.Count == 0 && !window.Settings.UsesGlobalPalette,
            "the palette over the other apps is off until the user turns it on"
        );
        window.ChangeSetting(() => window.Settings.UsesGlobalPalette = true);
        window.ChangeSetting(() => { });
        check(
            asked.Count == 1 && asked[0].Keys == (controlAlt | Keys.K),
            "turning it on asks Windows for its keys once"
        );

        window.Navigate(Page.Settings);
        window.SettingsScreen.Section = SettingsScreen.SettingsSection.Keyboard;
        window.Settings.UsesGlobalShortcuts = true;
        SaveReportSnapshot(window, dir, "keyboard-palette", new(1170, 1240));
        window.Settings.UsesGlobalShortcuts = false;
        var message = new Message();
        void Choose(Keys keys)
        {
            SaveReportSnapshot(window, dir, "keyboard-palette-choosing", new(1170, 1240));
            // The button to change the keys is the last one of the page.
            window
                .Widgets.HitAreas.Last(area =>
                    area.Bounds is { Height: 36, Right: < 1100 }
                    && area.Bounds.Y > 700
                    && area.Bounds.Bottom < window.PlayerTop
                )
                .Action();
            window.ProcessCmdKey(ref message, keys);
        }
        Choose(Keys.Control | Keys.C);
        check(
            window.SettingsScreen.IsChoosingKeys
                && window.Settings.PaletteKeys == (int)(controlAlt | Keys.K),
            "Ctrl C stays for the other apps"
        );
        window.ProcessCmdKey(ref message, Keys.Escape);
        check(
            !window.SettingsScreen.IsChoosingKeys && window.Page == Page.Settings,
            "Esc keeps the earlier keys"
        );
        Choose(taken);
        check(
            window.Settings.PaletteKeys == (int)(controlAlt | Keys.K)
                && !window.IsPaletteShortcutTaken
                && window.Notices.Text == "Another app already uses Ctrl Shift F9."
                && asked[^1].Keys == (controlAlt | Keys.K),
            "keys of another app are told, and the earlier ones return"
        );
        Choose(free);
        check(
            window.Settings.PaletteKeys == (int)free && asked[^1].Keys == free,
            "free keys are used at once"
        );
    }
}
