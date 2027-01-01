namespace Aura;

/// <summary>Logo, sections, search box and buttons of the window.</summary>
internal sealed partial class TopBar(MainWindow window) : AppScreen(window)
{
    private bool IsCollectionPage =>
        Window.Page
            is Page.Playlists
                or Page.SavedAlbums
                or Page.FollowedArtists
                or Page.Releases
                or Page.Duplicates
                or Page.Liked
                or Page.Playlist
                or Page.Album
                or Page.Artist;

    internal void Draw()
    {
        if (Window.CanGoBack)
            Widgets.DrawIconButton(Icons.Back, 21, 30, Window.NavigateBack, 15, false, 32);
        bool isLogoHovered = Widgets.AddHitArea(ContentLeft, 10, 76, 40, () => Navigate(Page.Home));
        DrawWordmark(Canvas.Graphics, ContentLeft + 8, 22, 16, ToColor(InkColor));
        if (isLogoHovered)
            Widgets.SetTooltip(Translate("Home"), ContentLeft + 30, 30);
        float x = ContentLeft + 108;
        x = Widgets.DrawTab(
            Translate("Home"),
            x,
            14,
            Window.Page is Page.Home or Page.SpotifyLists,
            () => Navigate(Page.Home)
        );
        x = Widgets.DrawTab(Translate("Collection"), x, 14, IsCollectionPage, () =>
            Navigate(Page.Playlists)
        );
        float settingsX = DrawSettingsButton(Window.WindowWidth - 138);
        float outputX = settingsX - 24 - Window.DevicesScreen.DrawOutput(settingsX - 24, 30, 170);
        // A fault of the connection matters more than an update, which can wait for it to end.
        outputX -=
            Window.ConnectionPill.State == Connection.Fine
                ? Window.Updates.DrawButton(outputX - 20)
                : Window.ConnectionPill.Draw(outputX - 20);
        x = DrawSearchBar(x + 8, outputX - 30);
        DrawStickyTitle(x + 10, outputX - 30);
        DrawWindowButtons();
    }

    /// <returns>Where the button starts.</returns>
    private float DrawSettingsButton(float right)
    {
        const float iconSize = 21;
        float x = right - iconSize;
        int color = DrawTopBarButton(
            Translate("Settings"),
            x,
            iconSize,
            Window.Page is Page.Settings or Page.LocalAudio or Page.StreamCounts or Page.Report,
            Page.Settings,
            out float hover
        );
        DrawGear(Canvas.Graphics, x + iconSize / 2, 30.5f, iconSize, ToColor(color), hover);
        return x;
    }

    /// <summary>The area, name and line of a tab that shows an icon instead of text.</summary>
    /// <returns>The colour for the icon.</returns>
    private int DrawTopBarButton(
        string label,
        float x,
        float width,
        bool isSelected,
        Page page,
        out float hover
    )
    {
        bool isHovered = Widgets.AddHitArea(x - 9, 12, width + 18, 38, () => Navigate(page));
        hover = Widgets.GetHoverAmount(isHovered);
        if (isHovered)
            Widgets.SetTooltip(label, x + width / 2, 30);
        if (isSelected)
            Canvas.FillRoundedRect(x, 46, width, 2, InkColor, 1);
        return BlendRgb(isSelected ? InkColor : MutedColor, InkColor, hover);
    }

    internal void DrawWindowButtons()
    {
        Widgets.DrawIconButton(
            Icons.Minimize,
            Window.WindowWidth - 100,
            30,
            () => Window.WindowState = FormWindowState.Minimized,
            10
        );
        Widgets.DrawIconButton(
            Window.WindowState == FormWindowState.Maximized ? Icons.Restore : Icons.Maximize,
            Window.WindowWidth - 62,
            30,
            Window.ToggleMaximize,
            10
        );
        Widgets.DrawIconButton(Icons.Close, Window.WindowWidth - 24, 30, Window.Close, 10);
    }

    /// <summary>Repeats the page name once its large title has scrolled out of view.</summary>
    private void DrawStickyTitle(float left, float right)
    {
        float titleLeavesAt =
            Window.Page == Page.Artist ? Window.ArtistScreen.ArtistPhotoHeight - 150 : 230;
        if (
            Window.Page is not (Page.Playlist or Page.Liked or Page.Album or Page.Artist)
            || Window.TrackListScreen.IsFilteringList
            || Window.ScrollPosition * MainWindow.ScrollStep < titleLeavesAt
        )
            return;
        string title = GetPageCaption();
        float width = Math.Min(right - left, Canvas.MeasureText(title, 15, 1) + 2);
        Canvas.DrawLabel(title, right - width, 14, width, 32, 15, InkColor, 1);
    }

    internal string GetPageCaption() =>
        Window.Page switch
        {
            Page.StreamCounts => Translate("Play counts"),
            Page.Report => Translate("Report a problem"),
            Page.Artist => Window.CurrentItem?.Name ?? Translate("Artist"),
            Page.Search => Translate("Search"),
            Page.Liked => Translate("Liked Songs"),
            Page.Playlists => Translate("Collection"),
            Page.Releases => Translate("Releases"),
            Page.SpotifyLists => Translate("Made by Spotify"),
            Page.Duplicates => Translate("Repeated songs"),
            Page.Queue => Translate("Queue"),
            Page.Playlist => Window.CurrentItem?.Name ?? "Playlist",
            Page.Album => Window.CurrentItem?.Name ?? Translate("Album"),
            Page.NowPlaying => Translate("Now playing"),
            Page.Settings => Translate("Settings"),
            Page.Devices => Translate("Devices"),
            Page.LocalAudio => Translate("Audio on this PC"),
            _ => Translate("Home"),
        };
}
