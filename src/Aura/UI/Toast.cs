namespace Aura;

/// <summary>A short notice, with a picture and something to do about it if it helps.</summary>
internal sealed record Toast(
    string Message,
    string Detail = "",
    string Cover = "",
    string ActionLabel = "",
    Action Action = null,
    bool IsError = false
);
