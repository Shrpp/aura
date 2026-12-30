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
