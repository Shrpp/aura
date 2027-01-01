namespace Aura;

/// <summary>Says in the top bar that this PC has no internet.</summary>
internal sealed class ConnectionPill(MainWindow window) : AppScreen(window)
{
    private const int CheckMs = 3000;
    private const float Height = 30;

    private long _nextCheckAt;
    private bool _isChecking;

    internal bool IsOffline { get; private set; }

    internal void Check(long now)
    {
        // Nobody sees it in a minimised window, and coming back checks at once.
        if (
            IsTestMode
            || _isChecking
            || now < _nextCheckAt
            || !Window.Visible
            || Window.WindowState == FormWindowState.Minimized
        )
            return;
        _nextCheckAt = now + CheckMs;
        RunAndReport(LookAsync);
    }

    private async Task LookAsync()
    {
        _isChecking = true;
        try
        {
            bool isOnline = await Task.Run(InternetCheck.IsOnlineAsync);
            if (!IsDisposed)
                Show(isOnline);
        }
        finally
        {
            _isChecking = false;
        }
    }

    internal void Show(bool isOnline)
    {
        if (IsOffline == !isOnline)
            return;
        IsOffline = !isOnline;
        if (isOnline)
            Window.CatchUp();
        Invalidate();
    }

    /// <returns>The width it used, with the space to the next control.</returns>
    internal float Draw(float right)
    {
        if (!IsOffline)
            return 0;
        const float y = 15;
        string label = Translate("No connection");
        float width = Canvas.MeasureText(label, 13, 1) + 46;
        float x = right - width;
        Canvas.FillGlass(x, y, width, Height, .1f, Height / 2);
        Canvas.DrawIcon(Icons.Offline, x + 19, y + Height / 2, 15, WaitingColor);
        Canvas.DrawLabel(label, x + 32, y, width - 40, Height, 13, InkColor, 1);
        if (new RectangleF(x, y, width, Height).Contains(Widgets.Pointer))
            Widgets.SetTooltip(Translate("This PC has no Internet connection"), x + width / 2, 30);
        return width + 24;
    }
}
