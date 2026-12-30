namespace Aura;

internal sealed partial class MainWindow
{
    private string _tooltipText = "";
    private float _tooltipX;
    private float _tooltipY;
    private readonly System.Windows.Forms.Timer _tooltipTimer = new() { Interval = 390 };

    private void SetTooltip(string text, float x, float y)
    {
        _tooltipText = text;
        _tooltipX = x;
        _tooltipY = y;
    }

    private void SetTooltipForIcon(string icon, float x, float y) =>
        SetTooltip(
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
            },
            x,
            y
        );

    private void DrawTooltip()
    {
        if (
            _tooltipText == ""
            || _isMiniPlayer
            || _activeSliderAction != null
            || NowMs - _hoverChangedAt < 380
            || _focusedHitArea >= 0
        )
            return;
        float width = _canvas.MeasureText(_tooltipText, 13) + 22;
        float x = Math.Clamp(_tooltipX - width / 2, 8, Math.Max(8, _windowWidth - width - 8));
        float y = _tooltipY < 80 ? _tooltipY + 24 : _tooltipY - 52;
        _canvas.FillRoundedRect(x, y, width, 28, Shade(0x2b2b2b), 8);
        _canvas.DrawLabel(_tooltipText, x, y, width, 28, 13, InkColor, 0, 1);
    }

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

    private void DrawSlider(
        float x,
        float y,
        float width,
        float value,
        Action<float> callback,
        bool time = false,
        Action<float> preview = null
    )
    {
        bool isHovered = AddHitArea(x - 3, y - 11, width + 6, 22, () =>
            callback(Math.Clamp((_pointer.X - x) / width, 0, 1))
        );
        _sliders.Add((_hitAreas[^1].Bounds, x, width, callback, preview));
        bool drag = _activeSliderAction != null && _dragLeft == x;
        if (drag)
            value = _dragValue;
        float thickness = drag ? 1 : GetHoverAmount(isHovered);
        float height = 2 + 3 * thickness;
        _canvas.FillRoundedRect(x, y - height / 2, width, height, Shade(0x333333), height / 2);
        _canvas.FillRoundedRect(
            x,
            y - height / 2,
            width * value,
            height,
            time ? AccentColor : InkColor,
            height / 2
        );
        if (thickness > 0.01f)
        {
            float radius = 6 * thickness;
            _canvas.FillRoundedRect(
                x + width * value - radius,
                y - radius,
                2 * radius,
                2 * radius,
                InkColor,
                radius
            );
        }
        if (
            (drag || isHovered && _activeSliderAction == null)
            && (!time || _currentTrack?.Duration > 0)
        )
        {
            float fraction = drag ? _dragValue : Math.Clamp((_pointer.X - x) / width, 0, 1);
            string label = time
                ? FormatClock((int)(_currentTrack.Duration * fraction))
                : $"{Math.Round(fraction * 100)}%";
            float bubbleLeft = Math.Clamp(x + fraction * width - 27, 5, _windowWidth - 59);
            _canvas.FillRoundedRect(bubbleLeft, y - 40, 54, 26, Shade(0x2b2b2b), 8);
            _canvas.DrawLabel(label, bubbleLeft, y - 40, 54, 26, 13, InkColor, 1, 1);
        }
    }

    /// <summary>Three bars that move while the music plays.</summary>
    private void DrawEqualizer(float x, float y, float height = 12, bool isOnCover = false)
    {
        bool isMoving = _isPlaying && _animationsEnabled;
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

    private void DrawButton(
        string label,
        float x,
        float y,
        float width,
        Action action,
        bool isPrimary = true,
        float height = 40,
        bool showsPlay = false
    )
    {
        bool isHovered = AddHitArea(x, y, width, height, action);
        float hover = GetHoverAmount(isHovered);
        float push = GetPressAmount();
        float inset = 1.6f * push;
        x += inset;
        y += inset;
        width -= 2 * inset;
        height -= 2 * inset;
        if (isPrimary)
            _canvas.FillRoundedRect(
                x,
                y,
                width,
                height,
                BlendRgb(InkColor, Shade(0xd4d4d4), hover),
                ControlRadius
            );
        else
            _canvas.FillGlass(x, y, width, height, .13f + .09f * hover, ControlRadius);
        int color = isPrimary ? BackgroundColor : InkColor;
        if (!showsPlay)
        {
            _canvas.DrawLabel(label, x + 4, y, width - 8, height, 14, color, 1, 1);
            return;
        }
        float textWidth = _canvas.MeasureText(label, 14, 1);
        float left = x + (width - textWidth - 21) / 2;
        _canvas.DrawPlayPauseIcon(left + 5, y + height / 2, false, color, .72f);
        _canvas.DrawLabel(label, left + 21, y, textWidth + 4, height, 14, color, 1);
    }

    private void DrawIconButton(
        string icon,
        float x,
        float y,
        Action action,
        float size = 18,
        bool isActive = false,
        float hitSize = 35
    )
    {
        bool isHovered = AddHitArea(x - hitSize / 2, y - hitSize / 2, hitSize, hitSize, action);
        if (isHovered)
            SetTooltipForIcon(icon, x, y);
        float hover = GetHoverAmount(isHovered);
        float centerY = y + GetPressAmount() * 1.5f;
        _canvas.DrawIcon(
            icon,
            x,
            centerY,
            size,
            isActive ? AccentColor : BlendRgb(Shade(0xc4c4c4), InkColor, hover)
        );
        // Colour alone would not tell every user that the option is on.
        if (isActive)
            _canvas.FillRoundedRect(x - 1.5f, y + size * .5f + 5, 3, 3, AccentColor, 1.5f);
    }

    /// <summary>Text that works as a tab or as one of several options.</summary>
    /// <returns>Where the next one goes.</returns>
    private float DrawTab(
        string label,
        float x,
        float y,
        bool isSelected,
        Action action,
        float size = 15,
        float gap = 26
    )
    {
        float width = _canvas.MeasureText(label, size, 1);
        bool isHovered = AddHitArea(x - 6, y, width + 12, 36, action);
        _canvas.DrawLabel(
            label,
            x,
            y,
            width + 6,
            32,
            size,
            BlendRgb(isSelected ? InkColor : MutedColor, InkColor, GetHoverAmount(isHovered)),
            1
        );
        if (isSelected)
            _canvas.FillRoundedRect(x, y + 32, width, 2, InkColor, 1);
        return x + width + gap;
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
            DrawButton(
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
        float cycle = _animationsEnabled ? (NowMs - _loadingStartedAt) % 1100 / 1100f : .5f;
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
