namespace Aura;

/// <summary>How many tracks outside the user's library the DJ adds. Saved by number.</summary>
internal enum DjLevel
{
    Familiar,
    Balanced,
    Discover,
}

/// <summary>
/// Chooses the DJ's tracks. It draws at random, but the odds depend on what the user plays most,
/// what they skip and how well a track fits with the block being built.
/// </summary>
/// <param name="isKnown">
/// Whether the user already has a song that is not among those added here. Without it, all the
/// recommended ones are new.
/// </param>
internal sealed class DjMixer(Random random, Func<Song, bool> isKnown = null)
{
    internal const int SessionLength = 40;
    private const int BlockLength = 5;
    private const int ArtistGap = 3;

    private sealed class Candidate
    {
        internal Song Track;
        internal double Affinity;
        internal bool IsNew;

        /// <summary>In lower case. Creating it in every draw would be slow with a long list.</summary>
        internal string Artist;

        internal readonly HashSet<string> Playlists = [];
    }

    private readonly Dictionary<string, Candidate> _candidates = [];
    private readonly Dictionary<string, double> _artistInterest = new(
        StringComparer.OrdinalIgnoreCase
    );

    internal int Count => _candidates.Count;

    /// <summary>
    /// Whether the user has not heard it, as far as Aura can tell. It is asked again for each mix,
    /// because a song stops being new when it plays or when the user likes it.
    /// </summary>
    private bool IsNew(Candidate candidate, ListeningTaste taste) =>
        candidate.IsNew
        && !taste.HasPlayed(candidate.Track)
        && isKnown?.Invoke(candidate.Track) != true;

    /// <summary>The same for a song that is not in the mix.</summary>
    internal bool IsNew(Song track, ListeningTaste taste) =>
        _candidates.TryGetValue(ListeningTaste.GetTrackKey(track), out var candidate)
            ? IsNew(candidate, taste)
            : !taste.HasPlayed(track) && isKnown?.Invoke(track) != true;

    internal List<Song> GetNewTracks(ListeningTaste taste) =>
        _candidates
            .Values.Where(candidate => IsNew(candidate, taste))
            .Select(candidate => candidate.Track)
            .ToList();

    /// <summary>
    /// Adds the whole list of Liked Songs. All of them can come out, but together they weigh like
    /// a few hundred, or the songs that the user plays most would hardly sound.
    /// </summary>
    internal void AddLiked(IReadOnlyList<Song> tracks)
    {
        const int recentCount = 50;
        const int olderWeight = 300;
        const double olderAffinity = 1.2;
        AddKnown(tracks.Take(recentCount).ToList(), 1.7);
        // At random, because the earlier ones of a list count more.
        var older = tracks.Skip(recentCount).ToArray();
        random.Shuffle(older);
        double share = Math.Min(1, (double)olderWeight / Math.Max(1, older.Length));
        AddKnown(older, olderAffinity * share, interest: olderAffinity);
    }

    /// <summary>Adds tracks from the user's library. Earlier tracks in the list count slightly more.</summary>
    /// <param name="interest">How much each track says about its artist, if it is not the affinity.</param>
    internal void AddKnown(
        IReadOnlyList<Song> tracks,
        double affinity,
        string playlist = null,
        double? interest = null
    )
    {
        for (int i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            double value = affinity * (1 - .35 * i / tracks.Count);
            var candidate = GetOrAdd(track);
            if (playlist != null)
                candidate.Playlists.Add(playlist);
            candidate.IsNew = false;
            candidate.Affinity = Math.Max(candidate.Affinity, value);
            _artistInterest[track.PrimaryArtist] =
                _artistInterest.GetValueOrDefault(track.PrimaryArtist) + (interest ?? value);
        }
    }

    /// <summary>Adds related tracks. Those already in the library stay known.</summary>
    internal void AddRecommended(IReadOnlyList<Song> tracks)
    {
        for (int i = 0; i < tracks.Count; i++)
        {
            int before = _candidates.Count;
            var candidate = GetOrAdd(tracks[i]);
            if (_candidates.Count == before)
                continue;
            candidate.IsNew = true;
            candidate.Affinity = 1.5 - .5 * i / tracks.Count;
        }
    }

    private Candidate GetOrAdd(Song track)
    {
        string key = ListeningTaste.GetTrackKey(track);
        if (!_candidates.TryGetValue(key, out var candidate))
            _candidates[key] = candidate = new()
            {
                Track = track,
                Artist = track.PrimaryArtist.ToLowerInvariant(),
            };
        return candidate;
    }

    /// <summary>The artists the user cares about most, with some variety between sessions.</summary>
    internal List<Song> PickArtists(int count) =>
        _candidates
            .Values.Where(candidate => candidate.Track.ArtistId != "")
            .DistinctBy(candidate => candidate.Track.ArtistId)
            .OrderByDescending(candidate =>
                random.NextDouble() * Math.Sqrt(GetInterest(candidate.Track))
            )
            .Take(count)
            .Select(candidate => candidate.Track)
            .ToList();

    private double GetInterest(Song track) =>
        _artistInterest.GetValueOrDefault(track.PrimaryArtist);

    private static bool WantsNewTrack(DjLevel level, int positionInBlock) =>
        level switch
        {
            // Three of the user and two new.
            DjLevel.Balanced => positionInBlock is 2 or 4,
            // One of the user, and four new that follow it.
            DjLevel.Discover => positionInBlock != 0,
            _ => false,
        };

    internal static int CountWantedNew(DjLevel level, int count) =>
        Enumerable.Range(0, count).Count(position => WantsNewTrack(level, position % BlockLength));

    /// <summary>
    /// Artists that the user does not have, close to this song first and to the rest of their music
    /// after. Their names are in lower case.
    /// </summary>
    internal List<string> PickNewArtists(ListeningTaste taste, Song leader, int count)
    {
        IEnumerable<string> ShuffleUnknown(IEnumerable<string> names) =>
            names
                .Where(name => !_artistInterest.ContainsKey(name))
                .OrderBy(_ => random.Next())
                .ToList();
        return ShuffleUnknown(taste.GetRelatedArtists(leader))
            .Concat(ShuffleUnknown(taste.AllRelatedArtists))
            .Distinct()
            .Take(count)
            .ToList();
    }

    /// <summary>
    /// Among the songs of the user, those of their favourite artists come first. Among the new
    /// ones it is the opposite: they have surely heard more of an artist they already follow.
    /// </summary>
    private double GetArtistWeight(Song track, bool isNew, DjLevel level)
    {
        double interest = GetInterest(track);
        if (!isNew)
            return 1 + Math.Min(1.4, .45 * Math.Log(1 + interest));
        return interest == 0 ? 1
            : level == DjLevel.Discover ? .2
            : .6;
    }

    /// <param name="opening">Tracks already decided. They count for spacing but are not returned.</param>
    /// <param name="excluded">Other tracks that must not appear.</param>
    internal List<Song> Build(
        DjLevel level,
        ListeningTaste taste,
        int count,
        DateTimeOffset now,
        IEnumerable<Song> opening = null,
        IEnumerable<Song> excluded = null
    )
    {
        var order = (opening ?? []).ToList();
        int openingLength = order.Count;
        var unavailable = order.Concat(excluded ?? []).ToList();
        var unavailableKeys = unavailable.Select(ListeningTaste.GetTrackKey).ToHashSet();
        var unavailableIds = unavailable.Select(track => track.Id).ToHashSet();
        var pool = _candidates
            .Where(pair =>
                !unavailableKeys.Contains(pair.Key) && !unavailableIds.Contains(pair.Value.Track.Id)
            )
            .Select(pair => pair.Value)
            .Select(candidate => (Candidate: candidate, IsNew: IsNew(candidate, taste)))
            // What was recommended and turned out to be heard is not music that the user chose.
            .Where(entry => level != DjLevel.Familiar || !entry.Candidate.IsNew)
            .Select(entry =>
                (
                    entry.Candidate,
                    entry.IsNew,
                    BaseWeight: entry.Candidate.Affinity
                        * GetArtistWeight(entry.Candidate.Track, entry.IsNew, level)
                        * taste.GetWeight(entry.Candidate.Track, now)
                )
            )
            .ToList();
        var artistCounts = order.CountBy(track => track.PrimaryArtist).ToDictionary();
        while (order.Count < openingLength + count && pool.Count > 0)
        {
            int positionInBlock = order.Count % BlockLength;
            bool wantsNew = WantsNewTrack(level, positionInBlock);
            // Each block follows its first track. New blocks lean towards the first of the session,
            // so the mood can change without jumping around.
            var leader =
                positionInBlock > 0 ? order[^positionInBlock]
                : order.Count > 0 ? order[0]
                : null;
            var relatedArtists = leader == null ? [] : taste.GetRelatedArtists(leader);
            var leaderPlaylists =
                leader == null
                    ? null
                    : _candidates.GetValueOrDefault(ListeningTaste.GetTrackKey(leader))?.Playlists;
            var recentArtists = order
                .TakeLast(ArtistGap)
                .Select(track => track.PrimaryArtist)
                .ToHashSet();

            // Weighted random draw: the lowest value wins, and a higher weight lowers it.
            double Draw((Candidate Candidate, bool IsNew, double BaseWeight) entry)
            {
                string artist = entry.Candidate.Track.PrimaryArtist;
                double cohesion =
                    relatedArtists.Contains(entry.Candidate.Artist) ? 10
                    : leaderPlaylists != null && entry.Candidate.Playlists.Overlaps(leaderPlaylists)
                        ? 3
                    : 1;
                double spacing = recentArtists.Contains(artist) ? .02 : 1;
                double variety = 1.0 / (1 + artistCounts.GetValueOrDefault(artist));
                double weight = entry.BaseWeight * cohesion * spacing * variety;
                return -Math.Log(1 - random.NextDouble()) / weight;
            }

            // The level decides the kind of song. The other kind only fills in when it runs out.
            bool hasFitting = pool.Exists(entry => entry.IsNew == wantsNew);
            var selected = pool.Where(entry => !hasFitting || entry.IsNew == wantsNew).MinBy(Draw);
            pool.Remove(selected);
            var chosen = selected.Candidate.Track;
            order.Add(chosen);
            artistCounts[chosen.PrimaryArtist] =
                artistCounts.GetValueOrDefault(chosen.PrimaryArtist) + 1;
        }
        return order.Skip(openingLength).ToList();
    }
}
