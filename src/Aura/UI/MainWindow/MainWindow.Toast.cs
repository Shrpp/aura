namespace Aura;

internal sealed partial class MainWindow
{
    private const float ToastHeight = 64;
    private const float ToastPicture = 48;
    private const float ToastMargin = 14;

    private sealed record Toast(
        string Message,
        string Detail = "",
        string Cover = "",
        string ActionLabel = "",
        Action Action = null,
        bool IsError = false
    );

    private Toast _toast;
    private long _toastUntil;
    private long _toastLeftAt;

    private string ToastText => _toast?.Message ?? "";

    private void ShowToast(string message, int seconds = 5) =>
        ShowToast(new Toast(message), seconds);

    private void ShowToast(Toast toast, int seconds = 5)
    {
        _toast = toast;
        _toastShownAt = NowMs;
        _toastLeftAt = 0;
        _toastUntil = NowMs + 1000L * seconds;
        _motion.Animate(260);
        Invalidate();
    }

    private void HideToast()
    {
        if (_toast == null)
            return;
        if (!_motion.IsEnabled)
            _toast = null;
        else if (_toastLeftAt == 0)
        {
            _toastLeftAt = NowMs;
            _motion.Animate(200);
        }
        Invalidate();
    }

    /// <summary>Slab of ink that rises from the player. The pointer keeps it open.</summary>
    private void DrawToast()
    {
        bool isLeaving = _toastLeftAt != 0;
        float exit = isLeaving ? _motion.GetProgress(_toastLeftAt, 180) : 0;
        if (exit >= 1)
            _toast = null;
        if (_toast == null)
            return;
        bool hasCover = _toast.Cover != "";
        float pictureWidth = hasCover || _toast.IsError ? ToastPicture + 6 : 0;
        float actionWidth =
            _toast.Action == null ? 0 : _canvas.MeasureText(_toast.ActionLabel, 14, 1) + 34;
        float textWidth = Math.Max(
            _canvas.MeasureText(_toast.Message, 14, 1),
            _canvas.MeasureText(_toast.Detail, 13)
        );
        float room =
            (_overlay is Overlay.None or Overlay.Palette ? _windowWidth : _overlayBounds.X)
            - pictureWidth
            - 2 * ToastMargin
            - actionWidth
            - 90;
        textWidth = Math.Min(textWidth + 2, Math.Min(room, 430));
        float width = pictureWidth + 18 + textWidth + actionWidth + 46;
        float rise = _motion.GetProgress(_toastShownAt, 240) - exit;
        float y = _playerTop - (ToastHeight + ToastMargin) * rise;
        var state = _canvas.Graphics.Save();
        _canvas.Graphics.SetClip(
            new RectangleF(0, 0, _windowWidth, _playerTop),
            CombineMode.Intersect
        );
        bool isHovered =
            !isLeaving && _widgets.AddHitArea(ToastMargin, y, width, ToastHeight, HideToast);
        if (isHovered)
            _toastUntil = Math.Max(_toastUntil, NowMs + 1500);
        _canvas.FillRoundedRect(ToastMargin, y, width, ToastHeight, InkColor, ToastRadius);
        const float pictureInset = (ToastHeight - ToastPicture) / 2;
        const float pictureX = ToastMargin + pictureInset;
        if (hasCover)
            DrawCover(_toast.Cover, pictureX, y + pictureInset, ToastPicture);
        else if (_toast.IsError)
        {
            _canvas.FillRoundedRect(
                pictureX,
                y + pictureInset,
                ToastPicture,
                ToastPicture,
                0xd93a2b,
                GetCoverRadius(ToastPicture)
            );
            _canvas.DrawIcon(Icons.Warning, pictureX + ToastPicture / 2, y + ToastHeight / 2, 20);
        }
        float left = ToastMargin + pictureWidth + 18;
        if (_toast.Detail != "")
        {
            _canvas.DrawLabel(_toast.Message, left, y + 11, textWidth, 22, 14, BackgroundColor, 1);
            _canvas.DrawLabel(_toast.Detail, left, y + 32, textWidth, 20, 13, Shade(0x595959));
        }
        else if (_canvas.MeasureText(_toast.Message, 14, 1) <= textWidth)
            _canvas.DrawLabel(
                _toast.Message,
                left,
                y,
                textWidth,
                ToastHeight,
                14,
                BackgroundColor,
                1
            );
        else
            DrawTwoLines(_toast.Message, left, y, textWidth);
        if (_toast.Action != null)
        {
            var action = _toast.Action;
            float actionX = left + textWidth + 20;
            float labelWidth = actionWidth - 34;
            bool isActionHovered =
                !isLeaving && _widgets.AddHitArea(actionX - 8, y + 12, labelWidth + 16, 40, () =>
                {
                    HideToast();
                    action();
                });
            _canvas.DrawLabel(
                _toast.ActionLabel,
                actionX,
                y,
                labelWidth + 4,
                ToastHeight,
                14,
                BackgroundColor,
                1
            );
            _canvas.FillRoundedRect(
                actionX,
                y + 41,
                labelWidth,
                isActionHovered ? 2 : 1,
                BackgroundColor
            );
        }
        _canvas.DrawIcon(
            Icons.Close,
            ToastMargin + width - 22,
            y + ToastHeight / 2,
            9,
            isHovered ? BackgroundColor : Shade(0x6a6a6a)
        );
        _canvas.Graphics.Restore(state);
    }

    private static readonly StringFormat ToastFormat = new(StringFormat.GenericTypographic)
    {
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisWord,
    };

    private void DrawTwoLines(string text, float x, float y, float width)
    {
        using var brush = new SolidBrush(ToColor(BackgroundColor));
        _canvas.DrawText(
            text,
            _canvas.GetFont(13, 1),
            brush,
            new RectangleF(x, y + 4, width, ToastHeight - 8),
            ToastFormat
        );
    }

    private long _nextLimitToastAt;

    private void ShowError(Exception ex)
    {
        if (IsDisposed)
            return;
        // Several reads in the background meet the same limit.
        if (ex is RateLimitedException)
        {
            if (NowMs < _nextLimitToastAt)
                return;
            _nextLimitToastAt = NowMs + 30000;
        }
        ProblemReport.Note(ex);
        string message = ex switch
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
        ShowToast(
            new Toast(
                message,
                ActionLabel: isUnknown ? Translate("Report") : "",
                Action: isUnknown ? OpenReport : null,
                IsError: ex is not OperationCanceledException
            ),
            7
        );
    }
}
