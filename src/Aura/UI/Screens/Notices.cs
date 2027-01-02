namespace Aura;

internal sealed partial class Notices(MainWindow window) : AppScreen(window)
{
    private const float ToastHeight = 64;
    private const float ToastPicture = 48;
    private const float ToastMargin = 14;
    internal Toast Current { get; set; }
    internal long Until { get; set; }
    internal long ShownAt { get; set; }
    internal long LeftAt { get; set; }
    private static readonly StringFormat ToastFormat = new(StringFormat.GenericTypographic)
    {
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisWord,
    };
    private long _nextLimitToastAt;
    internal string Text => Current?.Message ?? "";

    internal void Show(string message, int seconds = 5) => Show(new Toast(message), seconds);

    internal void Show(Toast toast, int seconds = 5)
    {
        Current = toast;
        ShownAt = NowMs;
        LeftAt = 0;
        Until = NowMs + 1000L * seconds;
        Motion.Animate(260);
        Invalidate();
    }

    internal void Hide()
    {
        if (Current == null)
            return;
        if (!Motion.IsEnabled)
            Current = null;
        else if (LeftAt == 0)
        {
            LeftAt = NowMs;
            Motion.Animate(200);
        }
        Invalidate();
    }

    /// <summary>Slab of ink that rises from the player. The pointer keeps it open.</summary>
    internal void Draw()
    {
        bool isLeaving = LeftAt != 0;
        float exit = isLeaving ? Motion.GetProgress(LeftAt, 180) : 0;
        if (exit >= 1)
            Current = null;
        if (Current == null)
            return;
        bool hasCover = Current.Cover != "";
        float pictureWidth = hasCover || Current.IsError ? ToastPicture + 6 : 0;
        float actionWidth =
            Current.Action == null ? 0 : Canvas.MeasureText(Current.ActionLabel, 14, 1) + 34;
        float textWidth = Math.Max(
            Canvas.MeasureText(Current.Message, 14, 1),
            Canvas.MeasureText(Current.Detail, 13)
        );
        float room =
            (
                Window.OpenOverlay
                    is MainWindow.Overlay.None
                        or MainWindow.Overlay.Palette
                        // It covers the whole window, so there is no free side to stay in.
                        or MainWindow.Overlay.Welcome
                    ? Window.WindowWidth
                    : Window.OverlayBounds.X
            )
            - pictureWidth
            - 2 * ToastMargin
            - actionWidth
            - 90;
        textWidth = Math.Min(textWidth + 2, Math.Min(room, 430));
        float width = pictureWidth + 18 + textWidth + actionWidth + 46;
        float rise = Motion.GetProgress(ShownAt, 240) - exit;
        float y = PlayerTop - (ToastHeight + ToastMargin) * rise;
        var state = Canvas.Graphics.Save();
        Canvas.Graphics.SetClip(
            new RectangleF(0, 0, Window.WindowWidth, PlayerTop),
            CombineMode.Intersect
        );
        bool isHovered = !isLeaving && Widgets.AddHitArea(ToastMargin, y, width, ToastHeight, Hide);
        if (isHovered)
            Until = Math.Max(Until, NowMs + 1500);
        Canvas.FillRoundedRect(ToastMargin, y, width, ToastHeight, InkColor, ToastRadius);
        const float pictureInset = (ToastHeight - ToastPicture) / 2;
        const float pictureX = ToastMargin + pictureInset;
        if (hasCover)
            DrawCover(Current.Cover, pictureX, y + pictureInset, ToastPicture);
        else if (Current.IsError)
        {
            Canvas.FillRoundedRect(
                pictureX,
                y + pictureInset,
                ToastPicture,
                ToastPicture,
                DangerColor,
                GetCoverRadius(ToastPicture)
            );
            Canvas.DrawIcon(Icons.Warning, pictureX + ToastPicture / 2, y + ToastHeight / 2, 20);
        }
        float left = ToastMargin + pictureWidth + 18;
        if (Current.Detail != "")
        {
            Canvas.DrawLabel(Current.Message, left, y + 11, textWidth, 22, 14, BackgroundColor, 1);
            Canvas.DrawLabel(Current.Detail, left, y + 32, textWidth, 20, 13, Shade(0x595959));
        }
        else if (Canvas.MeasureText(Current.Message, 14, 1) <= textWidth)
            Canvas.DrawLabel(
                Current.Message,
                left,
                y,
                textWidth,
                ToastHeight,
                14,
                BackgroundColor,
                1
            );
        else
            DrawTwoLines(Current.Message, left, y, textWidth);
        if (Current.Action != null)
        {
            var action = Current.Action;
            float actionX = left + textWidth + 20;
            float labelWidth = actionWidth - 34;
            bool isActionHovered =
                !isLeaving && Widgets.AddHitArea(actionX - 8, y + 12, labelWidth + 16, 40, () =>
                {
                    Hide();
                    action();
                });
            Canvas.DrawLabel(
                Current.ActionLabel,
                actionX,
                y,
                labelWidth + 4,
                ToastHeight,
                14,
                BackgroundColor,
                1
            );
            Canvas.FillRoundedRect(
                actionX,
                y + 41,
                labelWidth,
                isActionHovered ? 2 : 1,
                BackgroundColor
            );
        }
        Canvas.DrawIcon(
            Icons.Close,
            ToastMargin + width - 22,
            y + ToastHeight / 2,
            9,
            isHovered ? BackgroundColor : Shade(0x6a6a6a)
        );
        Canvas.Graphics.Restore(state);
    }

    private void DrawTwoLines(string text, float x, float y, float width)
    {
        using var brush = new SolidBrush(ToColor(BackgroundColor));
        Canvas.DrawText(
            text,
            Canvas.GetFont(13, 1),
            brush,
            new RectangleF(x, y + 4, width, ToastHeight - 8),
            ToastFormat
        );
    }

    /// <summary>What to tell the user about an error.</summary>
    internal static string Describe(Exception ex) =>
        ex switch
        {
            OperationCanceledException => Translate("The request was cancelled or timed out."),
            HttpRequestException => Translate(
                "Couldn't connect to Spotify. Check your Internet connection."
            ),
            InvalidOperationException => ex.Message,
            UnauthorizedAccessException => Translate("Windows didn't allow access to the file."),
            System.Net.Sockets.SocketException => Translate(
                "Port 43821 is in use. Close any other Aura window."
            ),
            JsonException => Translate(
                "Spotify sent an incomplete reply. Aura will check the player again."
            ),
            _ => Translate("Couldn't update Spotify. Choose the song again."),
        };

    /// <summary>What fails without a connection, or while Spotify does not work.</summary>
    private static bool IsConnectionFault(Exception ex) =>
        ex
            is HttpRequestException
                or SpotifyFaultException
                or OperationCanceledException { InnerException: TimeoutException };

    /// <summary>
    /// While the top bar says that there is no connection, only what the user just pressed gets its
    /// own notice. Otherwise every request in the background would repeat the same.
    /// </summary>
    internal async void ShowError(Exception ex)
    {
        if (IsDisposed)
            return;
        if (IsConnectionFault(ex))
        {
            bool isUserWaiting = Window.IsUserWaiting;
            await Window.ConnectionPill.LookNowAsync();
            if (IsDisposed || Window.ConnectionPill.State != Connection.Fine && !isUserWaiting)
                return;
        }
        // Several reads in the background meet the same limit.
        if (ex is RateLimitedException)
        {
            if (NowMs < _nextLimitToastAt)
                return;
            _nextLimitToastAt = NowMs + 30000;
        }
        ProblemReport.Note(ex);
        string message = Describe(ex);
        // An error that Aura does not expect is worth telling.
        bool isUnknown =
            ex
            is not (
                OperationCanceledException
                or HttpRequestException
                or InvalidOperationException
                or UnauthorizedAccessException
                or System.Net.Sockets.SocketException
                or JsonException
            );
        Show(
            new Toast(
                message,
                ActionLabel: isUnknown ? Translate("Report") : "",
                Action: isUnknown ? Window.ReportScreen.Open : null,
                IsError: ex is not OperationCanceledException
            ),
            7
        );
    }
}
