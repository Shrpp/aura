namespace Aura;

/// <summary>What the page of playlists shows, and in which order.</summary>
internal sealed partial class CollectionScreen
{
    internal enum PlaylistGroup
    {
        All,
        Own,
        Saved,
        Spotify,
    }

    internal enum PlaylistOrder
    {
        Spotify,
        Name,
        Songs,
    }

    private const float ToolsHeight = 46;

    internal PlaylistGroup Group { get; set; }
    internal PlaylistOrder Order { get; set; }

    /// <summary>Where the items start, below the tabs and the line with the groups.</summary>
    private float ListTop => IndexTop + (HasGroups ? ToolsHeight : 0);

    private bool HasGroups => Window.Page == Page.Playlists && Library.Playlists.Items.Count > 0;

    private PlaylistGroup FindGroup(MediaItem playlist) =>
        playlist.OwnerId == "spotify" || SpotifyLists.IsOwnedBySpotify(playlist.Id)
            ? PlaylistGroup.Spotify
        : Window.PlaylistDetails.FindOwn(playlist) != null ? PlaylistGroup.Own
        : PlaylistGroup.Saved;

    /// <summary>Liked goes first, because it behaves like one more playlist of the user.</summary>
    internal List<MediaItem> GetShownPlaylists()
    {
        var playlists = Library.Playlists.Items.Where(item =>
            Group == PlaylistGroup.All || FindGroup(item) == Group
        );
        var byText = StringComparer.Create(CurrentCulture, ignoreCase: true);
        playlists = Order switch
        {
            PlaylistOrder.Name => playlists.OrderBy(item => item.Name, byText),
            PlaylistOrder.Songs => playlists.OrderByDescending(item => item.Count),
            _ => playlists,
        };
        return Group is PlaylistGroup.All or PlaylistGroup.Own
            ? [LikedShortcut, .. playlists]
            : playlists.ToList();
    }

    private void DrawPlaylistTools(float y)
    {
        (PlaylistGroup Group, string Name)[] groups =
        [
            (PlaylistGroup.All, Translate("All")),
            (PlaylistGroup.Own, Translate("Created by you")),
            (PlaylistGroup.Saved, Translate("Saved")),
            (PlaylistGroup.Spotify, "Spotify"),
        ];
        float x = ContentLeft;
        foreach (var (group, name) in groups)
            x = DrawGroupButton(group, name, x, y);
        string order = GetOrderName(Order);
        float width = Canvas.MeasureText(order, 14, 1) + 2;
        float left = ContentRight - width - 22;
        bool isHovered = Widgets.AddHitArea(left - 8, y, width + 34, 32, () =>
            Window.ShowMenuAt(
                new(left - 8, y + 36),
                Enum.GetValues<PlaylistOrder>()
                    .Select(choice => new MainWindow.MenuEntry(
                        GetOrderName(choice),
                        () => Change(() => Order = choice),
                        choice == Order ? Icons.CheckMark : ""
                    ))
                    .ToList()
            )
        );
        int color = BlendRgb(MutedColor, InkColor, Widgets.GetHoverAmount(isHovered));
        Canvas.DrawLabel(order, left, y, width, 32, 14, color, 1);
        Canvas.DrawIcon(Icons.ChevronDown, ContentRight - 8, y + 16, 10, color);
    }

    private static string GetOrderName(PlaylistOrder order) =>
        order switch
        {
            PlaylistOrder.Name => Translate("By name"),
            PlaylistOrder.Songs => Translate("By number of songs"),
            _ => Translate("Spotify order"),
        };

    private float DrawGroupButton(PlaylistGroup group, string name, float x, float y)
    {
        const float height = 32;
        bool isChosen = Group == group;
        float width = Canvas.MeasureText(name, 13, 1) + 28;
        bool isHovered = Widgets.AddHitArea(x, y, width, height, () => Change(() => Group = group));
        float hover = Widgets.GetHoverAmount(isHovered);
        if (isChosen)
            Canvas.FillRoundedRect(x, y, width, height, InkColor, height / 2);
        else
            Canvas.FillGlass(x, y, width, height, .1f + .08f * hover, height / 2);
        Canvas.DrawLabel(
            name,
            x,
            y,
            width,
            height,
            13,
            isChosen ? BackgroundColor : InkColor,
            1,
            1
        );
        return x + width + 8;
    }

    private void Change(Action change)
    {
        Window.StartCrossfade();
        change();
        Window.ScrollTarget = 0;
        IndexPreview = 0;
        RunAndReport(ReadAllPlaylistsAsync);
        Invalidate();
    }

    /// <summary>A group or an order of only the first page would leave playlists out.</summary>
    internal async Task ReadAllPlaylistsAsync()
    {
        int sessionEpoch = Spotify.SessionEpoch;
        while (
            (Group != PlaylistGroup.All || Order != PlaylistOrder.Spotify)
            && Library.Playlists.HasMore
            && !IsDisposed
            && sessionEpoch == Spotify.SessionEpoch
        )
        {
            if (Library.Playlists.IsLoading)
                await Task.Delay(120);
            else
                await Library.Playlists.LoadMoreAsync();
        }
    }
}
