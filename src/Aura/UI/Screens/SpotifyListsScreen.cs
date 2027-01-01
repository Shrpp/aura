namespace Aura;

/// <summary>Every playlist made by Spotify that Aura knows, by kind.</summary>
internal sealed class SpotifyListsScreen(MainWindow window) : AppScreen(window)
{
    private const float TitleTop = 20;
    private const float ListsTop = 84;
    private const float GroupTitleHeight = 44;
    private const float GroupGap = 20;

    internal void Draw()
    {
        var collection = Window.CollectionScreen;
        float GetHeight(SpotifyLists.Group group) =>
            GroupTitleHeight + collection.GetGridHeight(group.Items.Length) + GroupGap;
        float y = Window.BeginScroll(ListsTop + SpotifyLists.Groups.Sum(GetHeight) + 20);
        Canvas.DrawTitle(
            Translate("Made by Spotify"),
            ContentLeft,
            y + TitleTop,
            ContentWidth,
            52,
            38
        );
        y += ListsTop;
        foreach (var group in SpotifyLists.Groups)
        {
            float height = GetHeight(group);
            // Covers out of sight are not asked for.
            if (Window.IsInViewport(y, height))
            {
                Window.HomeScreen.DrawSectionTitle(Translate(group.Name), y);
                collection.DrawTiles(
                    group.Items.Select(Window.HomeScreen.Localize).ToList(),
                    y + GroupTitleHeight,
                    prepare: i => Window.HomeScreen.RequestCover(group.Items[i])
                );
            }
            y += height;
        }
        Window.EndScroll();
    }
}
