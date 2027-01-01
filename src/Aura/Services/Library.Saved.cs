namespace Aura;

/// <summary>The collection as Spotify gave it last, to show it without a connection.</summary>
internal sealed partial class Library
{
    internal sealed record SavedItems(int Total, List<MediaItem> Items);

    /// <param name="UserId">Tells the playlists of the user from those of others.</param>
    internal sealed record SavedCollection(
        string UserId,
        SavedItems Playlists,
        SavedItems Albums,
        SavedItems Artists
    );

    private SavedCollection _saved;

    private static string SavedFile => ServiceSecret.GetFile("collection");

    private string _userId = "";

    /// <summary>The account in Spotify, or an empty text until it is known.</summary>
    internal string UserId
    {
        get => _userId;
        set
        {
            bool isNew = value != "" && value != _userId;
            _userId = value;
            if (isNew)
                Save();
        }
    }

    internal void ReadSaved()
    {
        _saved = SavedJson.Read<SavedCollection>(SavedFile);
        if (_saved == null)
            return;
        _userId = _saved.UserId ?? "";
        foreach (var (list, saved) in Pair(_saved))
            if (saved?.Items != null)
                list.Restore(saved.Items, saved.Total);
    }

    private (ItemList List, SavedItems Saved)[] Pair(SavedCollection saved) =>
        [(Playlists, saved?.Playlists), (Albums, saved?.Albums), (Artists, saved?.Artists)];

    private void Save()
    {
        var parts = Pair(_saved).Select(part => Join(part.List, part.Saved)).ToArray();
        _saved = new(UserId, parts[0], parts[1], parts[2]);
        try
        {
            SavedJson.Save(SavedFile, _saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the file, the collection is empty until Spotify answers.
        }
    }

    /// <summary>Spotify gives the first page alone, so the others stay as they were.</summary>
    internal static SavedItems Join(ItemList list, SavedItems earlier)
    {
        if (!list.IsFresh)
            return earlier;
        var known = list.Items.Select(item => item.Id).ToHashSet();
        var others = list.HasMore ? earlier?.Items ?? [] : [];
        return new(
            list.Total,
            [
                .. list.Items,
                .. others
                    .Where(item => !known.Contains(item.Id))
                    .Take(Math.Max(0, list.Total - list.Items.Count)),
            ]
        );
    }

    private void ForgetSaved()
    {
        _saved = null;
        _userId = "";
        ServiceSecret.Delete(SavedFile);
    }
}
