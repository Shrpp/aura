namespace Aura;

internal sealed partial class MainWindow
{
    internal void DrawArtistLink(
        Song track,
        float x,
        float y,
        float width,
        float height,
        float size,
        int? color = null,
        int weight = 0
    )
    {
        bool isHovered =
            IsValidId(track.ArtistId)
            && Widgets.AddHitArea(
                x,
                y,
                Math.Min(width, Canvas.MeasureText(track.Artist, size, weight) + 6),
                height,
                () => OpenArtist(new(track.ArtistId, track.PrimaryArtist))
            );
        Canvas.DrawLabel(
            track.Artist,
            x,
            y,
            width,
            height,
            size,
            isHovered ? InkColor : color ?? MutedColor,
            weight
        );
        if (isHovered)
        {
            float lineWidth = Math.Min(width, Canvas.MeasureText(track.Artist, size, weight));
            Canvas.FillGlass(x, y + height / 2 + size * .55f, lineWidth, 1, .8f);
        }
    }

    internal void OpenArtist(MediaItem artist)
    {
        if (!IsValidId(artist.Id))
            return;
        Navigate(Page.Artist, artist);
    }

    internal void OpenRelease(MediaItem album) => Navigate(Page.Album, album);
}
