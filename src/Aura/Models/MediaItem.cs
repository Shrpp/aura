namespace Aura;

internal record MediaItem(
    string Id,
    string Name,
    string Cover = "",
    string Info = "",
    int Count = 0,
    string OwnerId = "",
    bool IsCollaborative = false
);

/// <summary>A device where Spotify can play.</summary>
internal sealed record OutputDevice(string Id, string Name, string Info, bool IsPhone)
    : MediaItem(Id, Name, Info: Info);
