namespace Aura;

internal sealed partial class MainWindow
{
    private readonly System.Windows.Forms.Timer _tooltipTimer = new() { Interval = 390 };

    /// <summary>What an icon does now. Some change with the music.</summary>
    private string DescribeIcon(string icon) =>
        icon switch
        {
            Icons.Back => Translate("Back   ·   Esc"),
            Icons.Shuffle => _spotifyShuffle || IsQueueShuffled
                ? Translate("Create another queue")
                : Translate("Shuffle queue"),
            Icons.Previous => Translate("Previous   ·   Ctrl ←"),
            Icons.Next => Translate("Next   ·   Ctrl →"),
            Icons.RepeatOne => Translate("Repeat one"),
            Icons.Repeat => _repeatMode == 0 ? Translate("Repeat") : Translate("Repeat all"),
            Icons.Microphone => Translate("Now playing   ·   Ctrl L"),
            Icons.Devices => Translate("Devices"),
            Icons.MiniPlayer => _isMiniPlayer
                ? Translate("Expand")
                : Translate("Mini   ·   Ctrl M"),
            Icons.FullScreen => Translate("Full screen   ·   F11"),
            Icons.ExitFullScreen => Translate("Leave full screen   ·   Esc"),
            Icons.Muted => Translate("Unmute"),
            Icons.Volume => Translate("Mute"),
            Icons.Add => Translate("Add to queue"),
            Icons.Refresh => Translate("Refresh"),
            Icons.Search => Translate("Search in this list"),
            Icons.Heart => Translate("Save the album"),
            Icons.HeartFilled => Translate("Remove the album from your collection"),
            Icons.SaveList => Translate("Save as a playlist"),
            Icons.Grid => Translate("Show covers"),
            Icons.List => Translate("Show names"),
            Icons.Locate => Translate("Go to the current song   ·   Ctrl J"),
            Icons.Queue => Translate("Queue   ·   Ctrl Q"),
            "play" => _isSuspended ? Translate("Resume last session")
            : _isPlaying ? Translate("Pause   ·   Space")
            : Translate("Play   ·   Space"),
            _ => "",
        };

    private void DrawField(TextBox field, float x, float y, float width, float height)
    {
        _canvas.FillRoundedRect(x, y, width, height, FieldColor, ControlRadius);
        _canvas.DrawOutline(x, y, width, height, field.Focused ? .2f : .12f, ControlRadius);
    }

    /// <summary>Places a text box inside the frame that DrawField paints.</summary>
    private void PlaceField(TextBox field, float x, float y, float width, float height, float size)
    {
        float fontSize = size * _canvas.Scale;
        if (Math.Abs(field.Font.Size - fontSize) > .01)
            field.Font = _canvas.GetFont(fontSize, 0);
        // The height that Windows prefers cuts the lower part of letters such as "y" in this font.
        field.AutoSize = false;
        int fieldHeight = (int)MathF.Ceiling(fontSize * 1.45f);
        // Windows leaves empty space above the text, so the box goes a little higher.
        int centredHeight = (int)(fontSize * 1.65f);
        field.SetBounds(
            _canvas.ToPixels(x),
            _canvas.ToPixels(y) + (_canvas.ToPixels(height) - centredHeight) / 2,
            _canvas.ToPixels(width),
            fieldHeight
        );
    }

    /// <summary>Three bars that move while the music plays.</summary>
    private void DrawEqualizer(float x, float y, float height = 12, bool isOnCover = false)
    {
        bool isMoving = _isPlaying && _motion.IsEnabled;
        for (int i = 0; i < 3; i++)
        {
            float level = isMoving
                ? .3f + .7f * Math.Abs(MathF.Sin(NowMs / 330f + i * 1.9f))
                : .35f + i % 2 * .4f;
            _canvas.FillRoundedRect(
                x + 4 * i,
                y - height * level,
                2,
                height * level,
                isOnCover && IsLight ? OnCoverColor : AccentColor,
                1
            );
        }
        if (isMoving)
            RequestRepaint(new RectangleF(x - 1, y - height - 1, 14, height + 2), 120);
    }

    /// <summary>Darkens a cover and shows the play symbol over it.</summary>
    private void DrawPlayOverlay(float x, float y, float size)
    {
        _canvas.FillShape(x, y, size, size, Color.FromArgb(150, Color.Black), GetCoverRadius(size));
        _canvas.DrawPlayPauseIcon(x + size / 2, y + size / 2, false, OnCoverColor);
    }

    private void DrawPageTitle(string text) =>
        _canvas.DrawTitle(text, _contentLeft, 72, _contentWidth, 52, 38);

    private void DrawHintText(string text, float y) =>
        _canvas.DrawLabel(text, _contentLeft, y, _contentWidth, 29, 15, MutedColor);

    private void DrawEmptyState(
        string title,
        string hint,
        string action,
        Action click,
        float start = 152
    )
    {
        float y = start + (_playerTop - start) / 2 - 78;
        _canvas.DrawLabel(title, _contentLeft, y, _contentWidth, 48, 34, InkColor, 2);
        _canvas.DrawLabel(hint, _contentLeft, y + 52, _contentWidth, 28, 15, MutedColor);
        if (click != null)
            _widgets.DrawButton(
                action,
                _contentLeft,
                y + 100,
                _canvas.MeasureText(action, 14, 1) + 44,
                click
            );
    }

    /// <summary>A dot that crosses a thin line from left to right while Spotify answers.</summary>
    private void DrawLoadingIndicator(float y)
    {
        const float width = 128;
        float x = _contentLeft + (_contentWidth - width) / 2;
        float cycle = _motion.IsEnabled ? (NowMs - _loadingStartedAt) % 1100 / 1100f : .5f;
        float eased = cycle * cycle * (3 - 2 * cycle);
        _canvas.FillGlass(x, y - .5f, width, 1, .2f);
        float radius = 3.5f * Math.Min(1, 6 * Math.Min(cycle, 1 - cycle));
        _canvas.FillRoundedRect(
            x + width * eased - radius,
            y - radius,
            2 * radius,
            2 * radius,
            AccentColor,
            radius
        );
    }

    private void DrawSkeletonRows(float top, int count)
    {
        for (int i = 0; i < count && top + 52 < _playerTop; i++, top += ScrollStep)
        {
            float title = Math.Min(_contentWidth * .3f, 154 + i % 3 * 41);
            _canvas.FillGlass(_contentLeft + 44, top + 17, title, 9, .09f, 4);
            _canvas.FillGlass(_contentLeft + 44, top + 34, title * .6f, 7, .06f, 3);
        }
    }
}
