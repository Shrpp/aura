namespace Aura;

internal sealed partial class MainWindow
{
    private readonly System.Windows.Forms.Timer _tooltipTimer = new() { Interval = 390 };

    /// <summary>What an icon does now. Some change with the music.</summary>
    internal string DescribeIcon(string icon) =>
        icon switch
        {
            Icons.Back => Translate("Back   ·   Esc"),
            Icons.Shuffle => Player.SpotifyShuffle || Player.IsQueueShuffled
                ? Translate("Create another queue")
                : Translate("Shuffle queue"),
            Icons.Previous => Translate("Previous   ·   Ctrl ←"),
            Icons.Next => Translate("Next   ·   Ctrl →"),
            Icons.RepeatOne => Translate("Repeat one"),
            Icons.Repeat => Player.RepeatMode == 0 ? Translate("Repeat") : Translate("Repeat all"),
            Icons.Microphone => Translate("Now playing   ·   Ctrl L"),
            Icons.Devices => Translate("Devices"),
            Icons.MiniPlayer => IsMiniPlayer ? Translate("Expand") : Translate("Mini   ·   Ctrl M"),
            Icons.FullScreen => Translate("Full screen   ·   F11"),
            Icons.ExitFullScreen => Translate("Leave full screen   ·   Esc"),
            Icons.Muted => Translate("Unmute"),
            Icons.Volume => Translate("Mute"),
            Icons.Add => Translate("Add to queue"),
            Icons.Refresh => Translate("Refresh"),
            Icons.Search => Translate("Search in this list"),
            Icons.Heart => Page == Page.Playlist
                ? Translate("Save to your collection")
                : Translate("Save the album"),
            Icons.HeartFilled => Page == Page.Playlist
                ? Translate("Remove from your collection")
                : Translate("Remove the album from your collection"),
            Icons.SaveList => Translate("Save as a playlist"),
            Icons.Grid => Translate("Show covers"),
            Icons.List => Translate("Show names"),
            Icons.Locate => Translate("Go to the current song   ·   Ctrl J"),
            Icons.More => Translate("More options"),
            Icons.Edit => Translate("Edit details"),
            Icons.Queue => Translate("Queue   ·   Ctrl Q"),
            "play" => Player.IsSuspended ? Translate("Resume last session")
            : Player.IsPlaying ? Translate("Pause   ·   Space")
            : Translate("Play   ·   Space"),
            _ => "",
        };

    internal void DrawField(
        TextBox field,
        float x,
        float y,
        float width,
        float height,
        Canvas canvas = null
    )
    {
        canvas ??= Canvas;
        canvas.FillRoundedRect(x, y, width, height, FieldColor, ControlRadius);
        canvas.DrawOutline(x, y, width, height, field.Focused ? .2f : .12f, ControlRadius);
    }

    /// <summary>Places a text box inside the frame that DrawField paints.</summary>
    internal void PlaceField(
        TextBox field,
        float x,
        float y,
        float width,
        float height,
        float size,
        Canvas canvas = null
    )
    {
        canvas ??= Canvas;
        float fontSize = size * canvas.Scale;
        if (Math.Abs(field.Font.Size - fontSize) > .01)
            field.Font = canvas.GetFont(fontSize, 0);
        // The height that Windows prefers cuts the lower part of letters such as "y" in this font.
        field.AutoSize = false;
        int fieldHeight = (int)MathF.Ceiling(fontSize * 1.45f);
        // Windows leaves empty space above the text, so the box goes a little higher.
        int centredHeight = (int)(fontSize * 1.65f);
        field.SetBounds(
            canvas.ToPixels(x),
            canvas.ToPixels(y) + (canvas.ToPixels(height) - centredHeight) / 2,
            canvas.ToPixels(width),
            fieldHeight
        );
    }

    /// <summary>Three bars that move while the music plays.</summary>
    internal void DrawEqualizer(float x, float y, float height = 12, bool isOnCover = false)
    {
        bool isMoving = Player.IsPlaying && Motion.IsEnabled;
        for (int i = 0; i < 3; i++)
        {
            float level = isMoving
                ? .3f + .7f * Math.Abs(MathF.Sin(NowMs / 330f + i * 1.9f))
                : .35f + i % 2 * .4f;
            Canvas.FillRoundedRect(
                x + 4 * i,
                y - height * level,
                2,
                height * level,
                isOnCover && IsLight ? OnCoverColor : Backdrop.AccentColor,
                1
            );
        }
        if (isMoving)
            RequestRepaint(new RectangleF(x - 1, y - height - 1, 14, height + 2), 120);
    }

    /// <summary>Darkens a cover and shows the play symbol over it.</summary>
    internal void DrawPlayOverlay(float x, float y, float size)
    {
        Canvas.FillShape(x, y, size, size, Color.FromArgb(150, Color.Black), GetCoverRadius(size));
        Canvas.DrawPlayPauseIcon(x + size / 2, y + size / 2, false, OnCoverColor);
    }

    /// <summary>Darkens the cover of the current song and shows the moving bars over it.</summary>
    internal void DrawCurrentOverlay(float x, float y, float size)
    {
        Canvas.FillShape(x, y, size, size, Color.FromArgb(150, Color.Black), GetCoverRadius(size));
        DrawEqualizer(x + size / 2 - 5, y + size / 2 + 6, isOnCover: true);
    }

    internal void DrawPageTitle(string text) =>
        Canvas.DrawTitle(text, ContentLeft, 72, ContentWidth, 52, 38);

    internal void DrawHintText(string text, float y) =>
        Canvas.DrawLabel(text, ContentLeft, y, ContentWidth, 29, 15, MutedColor);

    internal void DrawEmptyState(
        string title,
        string hint,
        string action,
        Action click,
        float start = 152
    )
    {
        float y = start + (PlayerTop - start) / 2 - 78;
        Canvas.DrawLabel(title, ContentLeft, y, ContentWidth, 48, 34, InkColor, 2);
        Canvas.DrawLabel(hint, ContentLeft, y + 52, ContentWidth, 28, 15, MutedColor);
        if (click != null)
            Widgets.DrawButton(
                action,
                ContentLeft,
                y + 100,
                Canvas.MeasureText(action, 14, 1) + 44,
                click
            );
    }

    /// <summary>A dot that goes and comes back along a thin line while Spotify answers.</summary>
    internal void DrawLoadingIndicator(float x, float y, float width)
    {
        const int crossingMs = 1100;
        const float radius = 3.5f;
        float cycle = Motion.IsEnabled
            ? (NowMs - _loadingStartedAt) % (2 * crossingMs) / (float)crossingMs
            : .5f;
        if (cycle > 1)
            cycle = 2 - cycle;
        // It asks for the next frame, so it moves for as long as somebody draws it.
        Motion.Animate();
        float eased = cycle * cycle * (3 - 2 * cycle);
        Canvas.FillGlass(x, y - .5f, width, 1, .2f);
        Canvas.FillRoundedRect(
            x + (width - 2 * radius) * eased,
            y - radius,
            2 * radius,
            2 * radius,
            Backdrop.AccentColor,
            radius
        );
    }

    internal void DrawSkeletonRows(float top, int count)
    {
        for (int i = 0; i < count && top + 52 < PlayerTop; i++, top += ScrollStep)
        {
            float title = Math.Min(ContentWidth * .3f, 154 + i % 3 * 41);
            Canvas.FillGlass(ContentLeft + 44, top + 17, title, 9, .09f, 4);
            Canvas.FillGlass(ContentLeft + 44, top + 34, title * .6f, 7, .06f, 3);
        }
    }
}
