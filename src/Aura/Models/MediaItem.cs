namespace Aura;

/// <param name="IsPublic">Whether a playlist shows on the profile, or null if it is not known.</param>
/// <param name="Version">Spotify gives another one each time a playlist changes.</param>
internal record MediaItem(
    string Id,
    string Name,
    string Cover = "",
    string Info = "",
    int Count = 0,
    string OwnerId = "",
    bool IsCollaborative = false,
    string Description = "",
    bool? IsPublic = null,
    string Version = ""
);

/// <summary>A device where Spotify can play.</summary>
internal sealed record OutputDevice(string Id, string Name, string Info, bool IsPhone)
    : MediaItem(Id, Name, Info: Info);
