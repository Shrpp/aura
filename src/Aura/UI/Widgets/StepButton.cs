namespace Aura;

/// <summary>What a button that asks before acting shows.</summary>
internal enum StepLook
{
    Normal,

    /// <summary>Red: the next press does it.</summary>
    Asking,
    Working,

    /// <summary>Green for a moment.</summary>
    Done,
}

/// <summary>
/// A button that asks for a second press and then tells how it went. It keeps its size through
/// every step, so nothing around it moves.
/// </summary>
/// <param name="isPrimary">Solid at rest. Otherwise it lets the background through.</param>
internal sealed class StepButton(MainWindow window, bool isPrimary)
{
    private const int ConfirmMs = 4000;
    private const int LookChangeMs = 240;
    private const int CheckMs = 520;
    private const float SignSize = 18;

    /// <summary>The clock looks once a second, so it stays between one and two seconds.</summary>
    private const int DoneMs = 1000;

    private StepLook _previousLook;
    private long _changedAt;
    private long _confirmUntil;
    private float _width;

    internal StepLook Look { get; private set; }

    internal void Change(StepLook look)
    {
        _confirmUntil = look == StepLook.Asking ? NowMs + ConfirmMs : 0;
        if (Look == look)
            return;
        _previousLook = Look;
        Look = look;
        _changedAt = NowMs;
        window.Motion.Animate(look == StepLook.Done ? CheckMs : LookChangeMs);
        window.Invalidate();
    }

    /// <summary>The first press only asks.</summary>
    /// <returns>True with the second one. The caller says what the button shows next.</returns>
    internal bool Confirm()
    {
        if (NowMs < _confirmUntil)
        {
            _confirmUntil = 0;
            return true;
        }
        Change(StepLook.Asking);
        return false;
    }

    internal void StopAsking()
    {
        if (Look == StepLook.Asking)
            Change(StepLook.Normal);
    }

    /// <summary>Back to rest at once, for example when another page opens.</summary>
    internal void Reset()
    {
        _confirmUntil = 0;
        _previousLook = StepLook.Normal;
        Look = StepLook.Normal;
        _changedAt = 0;
        _width = 0;
    }

    /// <summary>The question and the green check last only for a while.</summary>
    internal void OnClockTick()
    {
        if (NowMs >= _confirmUntil)
            StopAsking();
        if (Look == StepLook.Done && NowMs - _changedAt >= DoneMs)
            Change(StepLook.Normal);
    }

    /// <summary>The room for both texts, or the one it had while its text can change.</summary>
    internal float GetWidth(string action, float padding)
    {
        if (_width == 0 || Look == StepLook.Normal && action != "")
            _width =
                Math.Max(
                    window.Canvas.MeasureText(action, 14, 1),
                    window.Canvas.MeasureText(Translate("Press again"), 14, 1)
                ) + padding;
        return _width;
    }

    private int GetFill(StepLook look) =>
        look switch
        {
            StepLook.Asking => DangerColor,
            StepLook.Working => DividerColor,
            StepLook.Done => ReadyColor,
            // Close to the transparent one, which cannot be mixed with a colour.
            _ => isPrimary ? InkColor : BlendRgb(BackgroundColor, InkColor, .18f),
        };

    /// <param name="action">Its text at rest, or empty when there is nothing to do.</param>
    /// <returns>Its width, or 0 when it is not there.</returns>
    internal float Draw(
        string action,
        float right,
        float y,
        float height,
        float padding,
        Action press
    )
    {
        var canvas = window.Canvas;
        float progress = window.Motion.GetProgress(_changedAt, LookChangeMs);
        bool canPress = Look is StepLook.Normal or StepLook.Asking;
        bool isLeaving = canPress && action == "" && _previousLook == StepLook.Done && progress < 1;
        if (canPress && action == "" && !isLeaving)
            return 0;

        float width = GetWidth(action, padding);
        float x = right - width;
        float centerX = x + width / 2;
        float centerY = y + height / 2;
        int fill = BlendRgb(GetFill(_previousLook), GetFill(Look), progress);
        if (isLeaving)
        {
            int alpha = (int)(255 * (1 - progress));
            var green = Color.FromArgb(alpha, ToColor(ReadyColor));
            var mark = Color.FromArgb(alpha, ToColor(BackgroundColor));
            canvas.FillShape(x, y, width, height, green, ControlRadius);
            window.Widgets.DrawCheckStroke(centerX, centerY, SignSize, mark, 1);
        }
        else if (canPress)
        {
            bool isAsking = Look == StepLook.Asking;
            bool isAtRest = !isAsking && progress == 1;
            window.Widgets.DrawButton(
                isAsking ? Translate("Press again") : action,
                x,
                y,
                width,
                press,
                isPrimary || !isAtRest,
                height,
                fill: isAtRest ? null : fill,
                ink: isAsking ? OnCoverColor
                    : isPrimary ? null
                    : InkColor
            );
        }
        else
        {
            canvas.FillRoundedRect(x, y, width, height, fill, ControlRadius);
            if (Look == StepLook.Working)
                window.Widgets.DrawSpinner(centerX, centerY, SignSize, InkColor);
            else
                window.Widgets.DrawCheckStroke(
                    centerX,
                    centerY,
                    SignSize,
                    ToColor(BackgroundColor),
                    window.Motion.GetProgress(_changedAt, CheckMs)
                );
        }
        return width;
    }
}
