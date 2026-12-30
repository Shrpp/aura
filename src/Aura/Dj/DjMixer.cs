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
internal sealed class DjMixer(Random random)
{
    internal const int SessionLength = 40;
    private const int BlockLength = 5;
    private const int ArtistGap = 3;

    private sealed class Candidate
    {
        internal Song Track;
        internal double Affinity;
        internal bool IsNew;

        internal readonly HashSet<string> Playlists = [];
    }

    private readonly Dictionary<string, Candidate> _candidates = [];
    private readonly Dictionary<string, double> _artistInterest = [];

    internal int Count => _candidates.Count;
    internal bool HasNewTracks => _candidates.Values.Any(candidate => candidate.IsNew);

    /// <summary>Adds tracks from the user's library. Earlier tracks in the list count slightly more.</summary>
    internal void AddKnown(IReadOnlyList<Song> tracks, double affinity, string playlist = null)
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
                _artistInterest.GetValueOrDefault(track.PrimaryArtist) + value;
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
            _candidates[key] = candidate = new() { Track = track };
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
            DjLevel.Balanced => positionInBlock == 2,
            DjLevel.Discover => positionInBlock is 1 or 2 or 4,
            _ => false,
        };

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
            .Where(candidate => level != DjLevel.Familiar || !candidate.IsNew)
            .Select(candidate =>
                (
                    Candidate: candidate,
                    BaseWeight: candidate.Affinity
                        * (1 + Math.Min(1.4, .45 * Math.Log(1 + GetInterest(candidate.Track))))
                        * taste.GetWeight(candidate.Track, now)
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
            double Draw((Candidate Candidate, double BaseWeight) entry)
            {
                string artist = entry.Candidate.Track.PrimaryArtist;
                double kind = entry.Candidate.IsNew == wantsNew ? 1 : .01;
                double cohesion =
                    ListeningTaste.IsBy(entry.Candidate.Track, relatedArtists) ? 10
                    : leaderPlaylists != null && entry.Candidate.Playlists.Overlaps(leaderPlaylists)
                        ? 3
                    : 1;
                double spacing = recentArtists.Contains(artist) ? .02 : 1;
                double variety = 1.0 / (1 + artistCounts.GetValueOrDefault(artist));
                double weight = entry.BaseWeight * kind * cohesion * spacing * variety;
                return -Math.Log(1 - random.NextDouble()) / weight;
            }

            var selected = pool.MinBy(Draw);
            pool.Remove(selected);
            var chosen = selected.Candidate.Track;
            order.Add(chosen);
            artistCounts[chosen.PrimaryArtist] =
                artistCounts.GetValueOrDefault(chosen.PrimaryArtist) + 1;
        }
        return order.Skip(openingLength).ToList();
    }
}
