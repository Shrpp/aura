namespace Aura;

// Spotify Connect metadata only, encrypted with DPAPI for the current Windows user.
internal sealed record SavedPlayback(
    Song Track,
    [property: JsonPropertyName("Millis")] int PositionMs,
    Song[] Next,
    string Source,
    string ListPath = null
)
{
    internal const int MaxQueuedTracks = 79;
    internal static string DefaultFile => Path.Combine(DataFolder, "resume.dat");

    internal static bool IsValidTrack(Song track) =>
        track != null
        && Regex.IsMatch(track.Id ?? "", "^spotify:track:[a-zA-Z0-9]{1,64}$")
        && !string.IsNullOrWhiteSpace(track.Title);

    internal static SavedPlayback Create(
        Song track,
        int positionMs,
        IEnumerable<Song> rest,
        string name = "",
        string listPath = null
    )
    {
        if (!IsValidTrack(track))
            return null;
        int position = Math.Clamp(positionMs, 0, Math.Max(0, track.Duration - 1));
        return new(
            track,
            position,
            rest.Where(IsValidTrack).Take(MaxQueuedTracks).ToArray(),
            name ?? "",
            PlaybackSource.IsListPath(listPath) ? listPath : null
        );
    }

    internal void Save(string client, string file)
    {
        var bytes = ProtectedData.Protect(
            JsonSerializer.SerializeToUtf8Bytes(this),
            Encoding.UTF8.GetBytes("Aura/1/" + client),
            DataProtectionScope.CurrentUser
        );
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllBytes(file + ".tmp", bytes);
        File.Move(file + ".tmp", file, true);
    }

    internal static SavedPlayback Load(string client, string file)
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 2000000)
                return null;
            var data = ProtectedData.Unprotect(
                File.ReadAllBytes(file),
                Encoding.UTF8.GetBytes("Aura/1/" + client),
                DataProtectionScope.CurrentUser
            );
            var item = JsonSerializer.Deserialize<SavedPlayback>(data);
            return Create(item.Track, item.PositionMs, item.Next, item.Source, item.ListPath);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
