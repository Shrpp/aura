namespace Aura;

internal enum Connection
{
    Fine,
    Offline,
    SpotifyDown,
}

/// <summary>Says in the top bar that this PC has no internet, or that Spotify does not answer.</summary>
internal sealed class ConnectionPill(MainWindow window) : AppScreen(window)
{
    private const int CheckMs = 3000;

    /// <summary>Spotify limits the requests of an app, so it is asked less often.</summary>
    private const int SpotifyCheckMs = 15000;
    private const float Height = 30;

    private long _nextCheckAt;
    private long _nextSpotifyCheckAt;
    private Task _looking = Task.CompletedTask;

    internal Connection State { get; private set; }

    internal void Check(long now)
    {
        // Nobody sees it in a minimised window, and coming back checks at once.
        if (
            IsTestMode
            || !_looking.IsCompleted
            || now < _nextCheckAt
            || !Window.Visible
            || Window.WindowState == FormWindowState.Minimized
        )
            return;
        _nextCheckAt = now + CheckMs;
        RunAndReport(LookNowAsync);
    }

    /// <summary>A request failed, so there is no need to wait for the next turn to know why.</summary>
    internal Task LookNowAsync()
    {
        if (!IsTestMode && _looking.IsCompleted)
            _looking = LookAsync();
        return _looking;
    }

    private async Task LookAsync()
    {
        bool isOnline = await Task.Run(InternetCheck.IsOnlineAsync);
        var state = isOnline ? await LookAtSpotifyAsync() : Connection.Offline;
        if (!IsDisposed)
            Show(state);
    }

    /// <summary>It sends nothing while the usual requests of Aura go well.</summary>
    internal async Task<Connection> LookAtSpotifyAsync()
    {
        if (!Spotify.SeemsDown)
            return Connection.Fine;
        if (NowMs < _nextSpotifyCheckAt)
            return State == Connection.SpotifyDown ? State : Connection.Fine;
        _nextSpotifyCheckAt = NowMs + SpotifyCheckMs;
        return await Spotify.IsStillDownAsync() ? Connection.SpotifyDown : Connection.Fine;
    }

    internal void Show(Connection state)
    {
        if (State == state)
            return;
        State = state;
        if (state == Connection.Fine)
            Window.CatchUp();
        Invalidate();
    }

    /// <summary>Takes the place of an empty page, which will fill when the connection returns.</summary>
    internal bool DrawNotice(float y)
    {
        if (State == Connection.Fine)
            return false;
        Canvas.DrawLabel(Label, ContentLeft, y, ContentWidth, 26, 17, InkColor, 1);
        Canvas.DrawLabel(
            Translate("This page will load by itself."),
            ContentLeft,
            y + 28,
            ContentWidth,
            24,
            14,
            MutedColor
        );
        return true;
    }

    private string Label =>
        State == Connection.Offline
            ? Translate("No connection")
            : Translate("Spotify is having issues");

    /// <returns>The width it used, with the space to the next control.</returns>
    internal float Draw(float right)
    {
        if (State == Connection.Fine)
            return 0;
        const float y = 15;
        bool isOffline = State == Connection.Offline;
        string label = Label;
        float width = Canvas.MeasureText(label, 13, 1) + 46;
        float x = right - width;
        Canvas.FillGlass(x, y, width, Height, .1f, Height / 2);
        Canvas.DrawIcon(
            isOffline ? Icons.Offline : Icons.Warning,
            x + 19,
            y + Height / 2,
            15,
            WaitingColor
        );
        Canvas.DrawLabel(label, x + 32, y, width - 40, Height, 13, InkColor, 1);
        if (new RectangleF(x, y, width, Height).Contains(Widgets.Pointer))
            Widgets.SetTooltip(
                isOffline
                    ? Translate("This PC has no Internet connection")
                    : Translate("Spotify isn't responding. Aura tries again every 15 seconds."),
                x + width / 2,
                30
            );
        return width + 24;
    }
}
