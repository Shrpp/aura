namespace Aura;

/// <summary>
/// Finds songs that the user has not heard, close to the ones they like, and makes sure that they
/// are not in Liked Songs.
/// </summary>
internal sealed partial class Dj
{
    // One search gives ten songs at most, and some are known or by other artists.
    private const int NewTracksPerSearch = 6;
    private const int MaxSearches = 6;

    /// <summary>What Spotify says that the user played, here or on another device.</summary>
    internal void RememberHeard(IEnumerable<(Song Track, DateTimeOffset PlayedAt)> history)
    {
        foreach (var (track, playedAt) in history)
            Taste.RecordHeard(track, playedAt);
        SaveTaste();
    }

    /// <summary>
    /// Adds new songs until there are enough for a whole session. It asks Spotify for nothing when
    /// the mix already has them.
    /// </summary>
    private async Task FindNewTracksAsync(DjMixer mixer, DjLevel level, Song leader, Song seed)
    {
        int wanted = DjMixer.CountWantedNew(level, DjMixer.SessionLength);
        if (wanted == 0)
            return;
        // Part of what Spotify recommends is already in Liked Songs, and only Spotify knows it.
        await LikedSongs.LoadAsync(mixer.GetNewTracks(Taste));
        int missing = wanted - mixer.GetNewTracks(Taste).Count;
        int searches = Math.Min(
            MaxSearches,
            (missing + NewTracksPerSearch - 1) / NewTracksPerSearch
        );
        if (searches <= 0)
            return;
        var found = await SearchNewAsync(mixer, leader, seed, searches);
        await LikedSongs.LoadAsync(found);
        mixer.AddRecommended(found);
    }

    /// <summary>Some of what it finds can be known already.</summary>
    private async Task<List<Song>> SearchNewAsync(
        DjMixer mixer,
        Song leader,
        Song seed,
        int searches
    )
    {
        var artists = mixer.PickNewArtists(Taste, leader, searches);
        if (seed != null)
            artists = artists.Prepend(seed.PrimaryArtist).Take(searches).ToList();
        var found = await SearchArtistsAsync(artists, _ => 0);
        if (artists.Count < searches)
        {
            // Without related artists yet, the least known songs of the favourites. Their first
            // results are the hits, which the user has surely heard.
            var favourites = mixer
                .PickArtists(searches - artists.Count)
                .Select(track => track.PrimaryArtist)
                .ToList();
            found.AddRange(
                await SearchArtistsAsync(favourites, _ => 10 * Random.Shared.Next(1, 4))
            );
        }
        return found;
    }

    private async Task<List<Song>> SearchArtistsAsync(
        List<string> artists,
        Func<string, int> getStart
    )
    {
        var results = await Task.WhenAll(
            artists.Select(artist =>
                Spotify.TrySendAsync(ArtistScreen.BuildArtistTracksPath(artist, getStart(artist)))
            )
        );
        return artists
            .SelectMany(
                (artist, i) =>
                    SpotifyClient
                        .ParseTracks(results[i]?["tracks"])
                        .Where(track =>
                            track.PrimaryArtist.Equals(artist, StringComparison.OrdinalIgnoreCase)
                        )
            )
            .ToList();
    }
}
