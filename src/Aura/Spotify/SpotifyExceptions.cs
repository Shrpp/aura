namespace Aura;

internal sealed class PlaylistAccessException : InvalidOperationException
{
    internal PlaylistAccessException()
        : base(Translate("Spotify doesn't allow viewing this playlist.")) { }
}

internal sealed class PlaybackDeniedException : InvalidOperationException
{
    internal PlaybackDeniedException(string message)
        : base(message) { }
}

internal sealed class NoOutputException : InvalidOperationException
{
    internal NoOutputException()
        : base(Translate("Choose an output in Devices.")) { }
}

/// <summary>Spotify answers that it is the one that fails.</summary>
internal sealed class SpotifyFaultException : InvalidOperationException
{
    internal SpotifyFaultException(int status)
        : base(Translate("Spotify couldn't complete the request (") + status + ").") { }
}

/// <summary>Spotify refuses one kind of request until a given time.</summary>
internal sealed class RateLimitedException : InvalidOperationException
{
    internal RateLimitedException(string path, DateTime until)
        : base(Describe(path, until)) => Until = until;

    internal DateTime Until { get; }

    private static string Describe(string path, DateTime until) =>
        string.Format(
            Translate("Spotify has limited {0}. Back {1}."),
            GetContentName(SpotifyClient.GetRequestKind(path)),
            DescribeWait(until)
        );

    /// <summary>For example "a las 15:32, en 2 h 5 min".</summary>
    internal static string DescribeWait(DateTime until)
    {
        var remaining = until - DateTime.UtcNow;
        if (remaining.TotalSeconds < 90)
            return string.Format(
                Translate("in {0} s"),
                Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds))
            );
        int minutes = (int)Math.Ceiling(remaining.TotalMinutes);
        string wait = minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
        string format = remaining.TotalHours < 20 ? "t" : "g";
        return string.Format(
            Translate("at {0}, in {1}"),
            until.ToLocalTime().ToString(format, CurrentCulture),
            wait
        );
    }

    /// <summary>What the user knows each kind of request by.</summary>
    internal static string GetContentName(string kind) =>
        kind switch
        {
            "me/tracks" => Translate("your liked songs"),
            "me/library/contains" => Translate("the hearts"),
            "me/library" => Translate("changes to your liked songs"),
            "me/playlists" => Translate("your playlists"),
            "me/albums" => Translate("your albums"),
            "me/following" => Translate("the artists you follow"),
            "me/player" => Translate("the player"),
            "me/player/recently-played" => Translate("what you played recently"),
            "me/top/tracks" or "me/top/artists" => Translate("your most played"),
            "artists/*/albums" => Translate("discographies"),
            "albums/*/tracks" => Translate("album songs"),
            "playlists/*/items" => Translate("playlist songs"),
            "search" => Translate("searches"),
            _ => Translate("this request"),
        };
}

/// <summary>Soloist is linked, but Spotify does not list it yet.</summary>
internal sealed class ReceiverNotListedException : InvalidOperationException
{
    internal ReceiverNotListedException()
        : base(Translate("Spotify does not show Aura PC yet. Try again in a few seconds.")) { }
}
