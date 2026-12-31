namespace Aura;

/// <summary>
/// What the DJ learns on this PC: skipped, finished and liked tracks. Old signals fade away.
/// The file is encrypted with DPAPI for the current Windows user.
/// </summary>
internal sealed class ListeningTaste
{
    internal const int EarlySkipMs = 30000;
    private const double FinishedFraction = .8;
    private const double HalfLifeDays = 30;
    private const double MaxScore = 4;
    private const double ArtistShare = .4;
    private const int MaxEntries = 4000;
    private const int MaxRelatedLists = 300;

    /// <summary>Score above zero means liked. Times are Unix seconds, zero when unknown.</summary>
    internal readonly record struct Entry(double Score, long UpdatedAt, long PlayedAt);

    public Dictionary<string, Entry> Entries { get; init; } = [];

    /// <summary>
    /// Artists that Spotify recommended together, by the artist that led to them. Spotify no
    /// longer shares genres, so this is what tells the DJ which artists fit together.
    /// </summary>
    public Dictionary<string, HashSet<string>> RelatedArtists { get; init; } = [];
    public DjLevel Level { get; set; } = DjLevel.Balanced;

    internal static string DefaultFile => Path.Combine(DataFolder, "taste.dat");

    internal static string GetTrackKey(Song track) =>
        (track.Title + "|" + track.PrimaryArtist).ToLowerInvariant();

    private static string GetArtistName(Song track) => track.PrimaryArtist.ToLowerInvariant();

    private static string GetArtistKey(Song track) => "artist:" + GetArtistName(track);

    internal void RecordRelated(Song track, IEnumerable<Song> recommended)
    {
        var artists = recommended.Select(GetArtistName).Append(GetArtistName(track)).ToHashSet();
        if (artists.Count < 2)
            return;
        // Dictionaries keep insertion order while nothing is removed, so this drops an old one.
        if (RelatedArtists.Count >= MaxRelatedLists)
            RelatedArtists.Remove(RelatedArtists.Keys.First());
        RelatedArtists[GetArtistName(track)] = artists;
    }

    /// <summary>Every artist that shares a recommendation list with this one.</summary>
    internal HashSet<string> GetRelatedArtists(Song track)
    {
        string name = GetArtistName(track);
        return RelatedArtists
            .Values.Where(artists => artists.Contains(name))
            .SelectMany(artists => artists)
            .ToHashSet();
    }

    internal static bool IsBy(Song track, HashSet<string> artists) =>
        artists.Contains(GetArtistName(track));

    internal void RecordSkip(Song track, int positionMs, DateTimeOffset now)
    {
        if (positionMs < EarlySkipMs)
            Learn(track, -1, now);
        else
            RecordEnd(track, positionMs, now);
        MarkPlayed(track, now);
    }

    /// <summary>It says nothing about whether the user liked it, only that it is not new.</summary>
    internal void RecordHeard(Song track, DateTimeOffset playedAt)
    {
        string key = GetTrackKey(track);
        long time = playedAt.ToUnixTimeSeconds();
        var entry = Entries.GetValueOrDefault(key);
        if (entry.PlayedAt < time)
            Entries[key] = entry with
            {
                UpdatedAt = Math.Max(entry.UpdatedAt, time),
                PlayedAt = time,
                Score = entry.UpdatedAt == 0 ? 0 : GetScore(key, playedAt),
            };
    }

    internal bool HasPlayed(Song track) =>
        Entries.TryGetValue(GetTrackKey(track), out var entry) && entry.PlayedAt > 0;

    /// <summary>The user finishes it or likes it more than they skip it.</summary>
    internal bool IsFavourite(Song track, DateTimeOffset now) =>
        GetScore(GetTrackKey(track), now) > 0;

    internal bool WasPlayedSince(Song track, DateTimeOffset time) =>
        Entries.TryGetValue(GetTrackKey(track), out var entry)
        && entry.PlayedAt > time.ToUnixTimeSeconds();

    /// <summary>
    /// The same number for every edition of a song by an artist, because a remaster is not new.
    /// </summary>
    internal static long GetRecordingNumber(Song track) =>
        BitConverter.ToInt64(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    (
                        LyricsMatch.GetBaseTitle(track.Title) + "|" + track.PrimaryArtist
                    ).ToLowerInvariant()
                )
            )
        );

    /// <summary>Artists that Spotify recommended after the music of the user.</summary>
    internal IEnumerable<string> AllRelatedArtists =>
        RelatedArtists.Values.SelectMany(artists => artists).Distinct();

    internal void RecordEnd(Song track, int positionMs, DateTimeOffset now)
    {
        if (track.Duration > 0 && positionMs >= track.Duration * FinishedFraction)
            Learn(track, .5, now);
        if (positionMs >= EarlySkipMs)
            MarkPlayed(track, now);
    }

    internal void RecordLike(Song track, bool liked, DateTimeOffset now) =>
        Learn(track, liked ? 1.5 : -1.5, now);

    /// <summary>How much more or less likely a track should be, where 1 is neutral.</summary>
    internal double GetWeight(Song track, DateTimeOffset now)
    {
        double score = GetScore(GetTrackKey(track), now) + GetScore(GetArtistKey(track), now);
        double hoursSincePlayed =
            Entries.TryGetValue(GetTrackKey(track), out var entry) && entry.PlayedAt > 0
                ? (now.ToUnixTimeSeconds() - entry.PlayedAt) / 3600.0
                : double.MaxValue;
        double freshness =
            hoursSincePlayed < 12 ? .02
            : hoursSincePlayed < 72 ? .4
            : 1;
        return Math.Exp(Math.Clamp(score * .6, -3, 1.2)) * freshness;
    }

    private double GetScore(string key, DateTimeOffset now)
    {
        if (!Entries.TryGetValue(key, out var entry))
            return 0;
        double days = Math.Max(0, now.ToUnixTimeSeconds() - entry.UpdatedAt) / 86400.0;
        return entry.Score * Math.Pow(.5, days / HalfLifeDays);
    }

    private void Learn(Song track, double change, DateTimeOffset now)
    {
        Add(GetTrackKey(track), change);
        Add(GetArtistKey(track), change * ArtistShare);

        void Add(string key, double amount)
        {
            double score = Math.Clamp(GetScore(key, now) + amount, -MaxScore, MaxScore);
            long playedAt = Entries.GetValueOrDefault(key).PlayedAt;
            Entries[key] = new(score, now.ToUnixTimeSeconds(), playedAt);
        }
    }

    private void MarkPlayed(Song track, DateTimeOffset now)
    {
        string key = GetTrackKey(track);
        long time = now.ToUnixTimeSeconds();
        Entries[key] = new(GetScore(key, now), time, time);
    }

    private static byte[] GetEntropy(string client) =>
        Encoding.UTF8.GetBytes("Aura/taste/" + client);

    internal void Save(string client, string file)
    {
        foreach (
            string key in Entries
                .OrderByDescending(pair => pair.Value.UpdatedAt)
                .Skip(MaxEntries)
                .Select(pair => pair.Key)
                .ToArray()
        )
            Entries.Remove(key);
        var bytes = ProtectedData.Protect(
            JsonSerializer.SerializeToUtf8Bytes(this),
            GetEntropy(client),
            DataProtectionScope.CurrentUser
        );
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllBytes(file + ".tmp", bytes);
        File.Move(file + ".tmp", file, true);
    }

    /// <summary>Starts from scratch when the file is missing, damaged or from another account.</summary>
    internal static ListeningTaste Load(string client, string file)
    {
        try
        {
            var bytes = ProtectedData.Unprotect(
                File.ReadAllBytes(file),
                GetEntropy(client),
                DataProtectionScope.CurrentUser
            );
            return JsonSerializer.Deserialize<ListeningTaste>(bytes) ?? new();
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or CryptographicException
                        or JsonException
            )
        {
            return new();
        }
    }
}
