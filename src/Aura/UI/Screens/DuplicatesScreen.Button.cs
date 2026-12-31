namespace Aura;

/// <summary>What the button of the repeated songs shows.</summary>
internal enum RemoveButtonLook
{
    Normal,

    /// <summary>Red: the next press removes.</summary>
    Asking,
    Working,

    /// <summary>Green for a moment.</summary>
    Done,
}

/// <summary>
/// The button that removes the copies. It keeps its size while it goes from the question to the
/// answer of Spotify, so nothing around it moves.
/// </summary>
internal sealed partial class DuplicatesScreen
{
    private const int LookChangeMs = 240;
    private const int CheckMs = 520;

    /// <summary>The clock looks once a second, so it stays between one and two seconds.</summary>
    private const int DoneMs = 1000;

    private RemoveButtonLook _previousLook;
    private long _lookChangedAt;
    private float _buttonWidth;

    internal RemoveButtonLook Look { get; private set; }

    private bool HasButtonAction => Remover.Missing.Count > 0 || _marked.Count > 0;

    private void ChangeLook(RemoveButtonLook look)
    {
        if (Look == look)
            return;
        _previousLook = Look;
        Look = look;
        _lookChangedAt = NowMs;
        Motion.Animate(look == RemoveButtonLook.Done ? CheckMs : LookChangeMs);
        Invalidate();
    }

    /// <summary>The question and the green check last only for a while.</summary>
    internal void CheckButton()
    {
        if (_confirmUntil != 0 && NowMs >= _confirmUntil)
            StopAsking();
        if (Look == RemoveButtonLook.Done && NowMs - _lookChangedAt >= DoneMs)
            ChangeLook(RemoveButtonLook.Normal);
    }

    private void StopAsking()
    {
        _confirmUntil = 0;
        if (Look == RemoveButtonLook.Asking)
            ChangeLook(RemoveButtonLook.Normal);
    }

    /// <param name="change">Gives false if nothing changed.</param>
    private async Task<bool> ShowProgressAsync(Func<Task<bool>> change)
    {
        ChangeLook(RemoveButtonLook.Working);
        bool isDone = false;
        try
        {
            isDone = await change();
            return isDone;
        }
        finally
        {
            // An old "Undo" can be refused while another change is still going on.
            ChangeLook(
                isDone ? RemoveButtonLook.Done
                : Remover.IsRemoving ? RemoveButtonLook.Working
                : RemoveButtonLook.Normal
            );
        }
    }

    private static int GetFill(RemoveButtonLook look) =>
        look switch
        {
            RemoveButtonLook.Asking => DangerColor,
            RemoveButtonLook.Working => DividerColor,
            RemoveButtonLook.Done => ReadyColor,
            _ => InkColor,
        };

    /// <returns>The room that it takes, or 0 without a button.</returns>
    private float DrawRemoveButton(float y)
    {
        float progress = Motion.GetProgress(_lookChangedAt, LookChangeMs);
        bool isPressable = Look is RemoveButtonLook.Normal or RemoveButtonLook.Asking;
        bool isLeaving =
            isPressable
            && !HasButtonAction
            && _previousLook == RemoveButtonLook.Done
            && progress < 1;
        if (isPressable && !HasButtonAction && !isLeaving)
            return 0;

        string action =
            Remover.Missing.Count > 0
                ? Translate("Try again")
                : string.Format(Translate("Remove copies ({0})"), _marked.Count);
        string question = Translate("Press again");
        if (_buttonWidth == 0 || Look == RemoveButtonLook.Normal && HasButtonAction)
            _buttonWidth =
                Math.Max(Canvas.MeasureText(action, 14, 1), Canvas.MeasureText(question, 14, 1))
                + 44;
        float x = ContentRight - _buttonWidth;
        float centerX = x + _buttonWidth / 2;
        float centerY = y + ButtonHeight / 2;
        int fill = BlendRgb(GetFill(_previousLook), GetFill(Look), progress);
        if (isLeaving)
        {
            // Nothing is left to remove, so the check fades away.
            int alpha = (int)(255 * (1 - progress));
            var green = Color.FromArgb(alpha, ToColor(ReadyColor));
            var mark = Color.FromArgb(alpha, ToColor(BackgroundColor));
            Canvas.FillShape(x, y, _buttonWidth, ButtonHeight, green, ControlRadius);
            Widgets.DrawCheckStroke(centerX, centerY, 18, mark, 1);
        }
        else if (isPressable)
        {
            bool isAsking = Look == RemoveButtonLook.Asking;
            Widgets.DrawButton(
                isAsking ? question : action,
                x,
                y,
                _buttonWidth,
                Press,
                height: ButtonHeight,
                fill: isAsking || progress < 1 ? fill : null,
                ink: isAsking ? OnCoverColor : null
            );
        }
        else
        {
            Canvas.FillRoundedRect(x, y, _buttonWidth, ButtonHeight, fill, ControlRadius);
            if (Look == RemoveButtonLook.Working)
                Widgets.DrawSpinner(centerX, centerY, 18, InkColor);
            else
                Widgets.DrawCheckStroke(
                    centerX,
                    centerY,
                    18,
                    ToColor(BackgroundColor),
                    Motion.GetProgress(_lookChangedAt, CheckMs)
                );
        }
        return _buttonWidth + 24;
    }

    private void Press()
    {
        if (Remover.Missing.Count > 0)
            RunAndReport(ReturnMissingAsync);
        else
            PressRemove();
    }
}
