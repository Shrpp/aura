namespace Aura;

/// <summary>
/// The names of the artists that this PC already knows, to correct what the user types without
/// asking Spotify.
/// </summary>
internal sealed class KnownMusic(LikedSongs likedSongs, Library library)
{
    /// <summary>From the name without case or accents to the real one.</summary>
    internal Dictionary<string, string> Artists { get; private set; } = [];

    private bool _hasRead;

    /// <summary>Replaces the list on this PC in the tests.</summary>
    internal Func<List<Song>> ReadLikedTracks { get; set; }

    internal void Forget()
    {
        Artists = [];
        _hasRead = false;
    }

    internal async Task LoadAsync()
    {
        if (!_hasRead)
        {
            _hasRead = true;
            var names = await Task.Run(() =>
            {
                var found = new Dictionary<string, string>();
                var mixed = Dj.ReadSavedMusic()?.Groups.SelectMany(group => group.Tracks) ?? [];
                foreach (var track in ReadLiked().Concat(mixed))
                    Add(found, track.PrimaryArtist);
                return found;
            });
            // The user signed out meanwhile.
            if (!_hasRead)
                return;
            Artists = names;
        }
        foreach (var artist in library.Artists.Items)
            Add(Artists, artist.Name);
    }

    private static void Add(Dictionary<string, string> names, string name)
    {
        string normalized = NameMatch.Normalize(name);
        if (normalized != "")
            names.TryAdd(normalized, name);
    }

    internal string FindArtist(string name)
    {
        string normalized = NameMatch.Normalize(name);
        return Artists.GetValueOrDefault(normalized) ?? NameMatch.Correct(name, Artists);
    }

    /// <summary>The Liked Songs saved on this PC. They are not kept in memory.</summary>
    internal List<Song> ReadLiked() =>
        ReadLikedTracks?.Invoke() ?? likedSongs.ReadSaved()?.Tracks ?? [];
}
