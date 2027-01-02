namespace Aura;

/// <summary>The playlists, albums and artists of the user.</summary>
internal sealed partial class Library
{
    private const int PageSize = 50;

    private readonly SpotifyClient _spotify;

    internal Library(SpotifyClient spotify)
    {
        _spotify = spotify;
        Playlists = new(ReadPlaylistsAsync);
        Albums = new(ReadAlbumsAsync);
        Artists = new(ReadArtistsAsync);
        foreach (var list in new[] { Playlists, Albums, Artists })
        {
            list.Changed += () => Changed?.Invoke();
            list.Read += Save;
        }
    }

    internal event Action Changed;

    internal ItemList Playlists { get; }
    internal ItemList Albums { get; }
    internal ItemList Artists { get; }

    /// <summary>Whether each address that was asked, of an album, an artist or a playlist, is saved.</summary>
    internal Dictionary<string, bool> Saved { get; } = [];

    internal PlaylistVersions Versions { get; } = new();

    internal MixedPlaylists Mixed { get; } = new();

    internal bool IsSaving { get; private set; }

    internal void Reset()
    {
        Playlists.Reset();
        Albums.Reset();
        Artists.Reset();
        Saved.Clear();
        Versions.Forget();
        Mixed.Forget();
        ForgetSaved();
    }

    /// <summary>The playlist as the library has it now. A page can keep an earlier copy.</summary>
    internal MediaItem FindPlaylist(MediaItem playlist) =>
        Playlists.Items.Find(item => item.Id == playlist?.Id) ?? playlist;

    private async Task<ItemPage> ReadPlaylistsAsync(string start)
    {
        int offset = int.Parse(start);
        var page = await _spotify.GetPlaylistPageAsync(offset);
        Versions.Learn(page.Items, offset == 0 && !page.More);
        return new(page.Items, page.More ? (offset + page.Count).ToString() : "", page.Total);
    }

    private async Task<ItemPage> ReadAlbumsAsync(string start)
    {
        var page = await _spotify.SendAsync($"me/albums?limit={PageSize}&offset={start}");
        var rows = page?["items"] as JsonArray ?? [];
        bool hasMore = rows.Count > 0 && page["next"] != null;
        return new(
            ParseItems(rows.Select(row => row?["album"]), GetArtistNames),
            hasMore ? (int.Parse(start) + rows.Count).ToString() : "",
            GetNumber(page, "total")
        );
    }

    /// <summary>Artists continue after the last one, not from a number.</summary>
    private async Task<ItemPage> ReadArtistsAsync(string start)
    {
        if (!_spotify.CanReadFollowed)
            return new([], "", 0);
        string after = start == "0" ? "" : "&after=" + start;
        var answer = await _spotify.SendAsync($"me/following?type=artist&limit={PageSize}{after}");
        var page = answer?["artists"];
        var rows = page?["items"] as JsonArray ?? [];
        bool hasMore = rows.Count > 0 && page["next"] != null;
        return new(
            ParseItems(rows, _ => Translate("Artist")),
            hasMore ? GetText(page["cursors"], "after") : "",
            GetNumber(page, "total")
        );
    }

    private static List<MediaItem> ParseItems(
        IEnumerable<JsonNode> rows,
        Func<JsonNode, string> describe
    ) =>
        rows.Where(item => IsValidId(GetText(item, "id")))
            .Select(item => new MediaItem(
                GetText(item, "id"),
                GetText(item, "name"),
                GetImageUrl(item),
                describe(item),
                GetNumber(item, "total_tracks")
            ))
            .ToList();

    /// <summary>Asks once whether an album, an artist or a playlist is saved.</summary>
    internal async Task CheckSavedAsync(string uri)
    {
        if (uri == "" || Saved.ContainsKey(uri))
            return;
        // Without an answer the button offers to save, which does no harm if it already was.
        var answer = await _spotify.TrySendAsync(
            "me/library/contains?uris=" + Uri.EscapeDataString(uri)
        );
        if (answer is not JsonArray { Count: 1 } values)
            return;
        Saved[uri] = values[0].GetValue<bool>();
        Changed?.Invoke();
    }

    /// <summary>
    /// Follows an artist, saves an album or a playlist, or undoes it. All are the same request.
    /// </summary>
    internal async Task SetSavedAsync(string uri, MediaItem item, ItemList list, bool save)
    {
        IsSaving = true;
        try
        {
            await _spotify.SetSavedAsync(uri, save);
            Saved[uri] = save;
            list.Remove(item.Id);
            if (save && list.Items.Count > 0)
                list.Insert(item);
        }
        finally
        {
            IsSaving = false;
            Changed?.Invoke();
        }
    }
}
