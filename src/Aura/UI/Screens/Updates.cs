namespace Aura;

/// <summary>
/// Looks for new versions and downloads them in the background. The button of the top bar appears
/// when one is ready, so pressing it only closes Aura and opens the new one.
/// </summary>
internal sealed partial class Updates(MainWindow window) : AppScreen(window)
{
    private const int UpdateCheckMs = 30000;
    internal const int MaxPlayOnStartMs = 45000;
    private const int FeedCheckMs = 6 * 60 * 60 * 1000;
    private const int FeedRetryMs = 30 * 60 * 1000;
    internal UpdateFeed Feed { get; set; } = UpdateFeed.Create();

    /// <summary>A shorter turn of the spinner would look like a flicker.</summary>
    private const int MinSpinnerMs = 700;
    private const int UpToDateMs = 2000;
    internal bool IsLookingForUpdate { get; set; }
    internal long UpToDateAt { get; set; }
    private bool _hasUpdateFailed;
    internal DateTime? UpdateCheckedAt { get; set; }
    private Version _downloadingVersion;
    internal long NextFeedCheckAt { get; set; }

    /// <summary>It is on this PC, ready to be installed.</summary>
    internal Version NewVersion { get; set; }
    private long _nextUpdateCheckAt;
    internal long PlayOnStartUntil { get; set; }

    internal void Check(long now)
    {
        if (IsTestMode || now < _nextUpdateCheckAt)
            return;
        _nextUpdateCheckAt = now + UpdateCheckMs;
        FindReadyVersion();
        if (now >= NextFeedCheckAt)
            RunAndReport(LookAsync);
    }

    /// <summary>The scripts of the project can also leave one there.</summary>
    private void FindReadyVersion()
    {
        var found = AppUpdate.FindNew();
        if (Equals(found, NewVersion))
            return;
        NewVersion = found;
        Invalidate();
    }

    internal async Task LookAsync()
    {
        if (IsLookingForUpdate)
            return;
        IsLookingForUpdate = true;
        _hasUpdateFailed = false;
        UpToDateAt = 0;
        var spinner = IsTestMode ? Task.CompletedTask : Task.Delay(MinSpinnerMs);
        Invalidate();
        try
        {
            var release = await Feed.FindNewAsync(AppUpdate.Current);
            _hasUpdateFailed = !Feed.HasAnswered;
            if (!IsDisposed && release != null && !(release.Version <= AppUpdate.FindNew()))
            {
                _downloadingVersion = release.Version;
                Invalidate();
                await Feed.DownloadAsync(release, AppUpdate.UpdateFolder);
            }
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or OperationCanceledException
                        or IOException
                        or InvalidDataException
                        or UnauthorizedAccessException
            )
        {
            _hasUpdateFailed = true;
        }
        finally
        {
            await spinner;
            IsLookingForUpdate = false;
            _downloadingVersion = null;
            NextFeedCheckAt = NowMs + (_hasUpdateFailed ? FeedRetryMs : FeedCheckMs);
            if (!_hasUpdateFailed)
                UpdateCheckedAt = DateTime.Now;
        }
        if (IsDisposed)
            return;
        FindReadyVersion();
        if (_hasUpdateFailed || NewVersion != null)
            return;
        UpToDateAt = NowMs;
        Motion.Animate(260);
        Invalidate();
        // The button goes back to its text, also without animations.
        if (!IsTestMode)
            await Task.Delay(UpToDateMs);
    }

    private void Install()
    {
        // Someone could have deleted it since it was found.
        FindReadyVersion();
        if (NewVersion == null)
            return;
        AppUpdate.Start(keepsPlaying: Window.IsPlaying && Window.CanControlLocally);
        Window.ExitCompletely();
    }

    internal string DescribeUpdate()
    {
        if (NewVersion != null)
            return DescribeReadyVersion();
        if (_downloadingVersion != null)
            return string.Format(
                Translate("Downloading Aura {0}…"),
                _downloadingVersion.ToString(3)
            );
        if (IsLookingForUpdate)
            return Translate("Looking for a new version…");
        if (_hasUpdateFailed)
            return Translate("Couldn't look for a new version. Try again later.");
        return UpdateCheckedAt is DateTime time
            ? string.Format(
                Translate("You have the latest version. Checked at {0}."),
                time.ToString("t", CurrentCulture)
            )
            : Translate("Aura looks for new versions by itself");
    }

    private string DescribeReadyVersion() =>
        string.Format(
            Translate("Aura {0} is ready. The music stops for a few seconds."),
            NewVersion.ToString(3)
        );

    /// <summary>
    /// The version of Aura with its mark. It takes the colours of the mark when a new one waits.
    /// </summary>
    internal void DrawCard(float x, float width)
    {
        const float height = 128;
        const float markSize = 76;
        const float buttonHeight = 44;
        bool isReady = NewVersion != null;
        bool isLatest = !isReady && !IsLookingForUpdate && !_hasUpdateFailed;
        var area = new RectangleF(
            x - SettingsScreen.SettingCardPadding,
            Window.SettingsScreen.SettingY + 3,
            width + 2 * SettingsScreen.SettingCardPadding,
            height
        );
        using (var card = CreateRoundedRect(area.X, area.Y, area.Width, area.Height, 16))
        using (var halo = CreateHaloBrush(area))
        {
            if (isReady)
                Canvas.Graphics.FillPath(halo, card);
            else
                Canvas.FillGlass(area.X, area.Y, area.Width, area.Height, .055f, 16);
        }
        if (!isReady)
        {
            using var edge = CreateRoundedRect(
                area.X + 1,
                area.Y + 1,
                area.Width - 2,
                area.Height - 2,
                15
            );
            using var halo = CreateHaloBrush(area);
            using var pen = new Pen(halo, 2);
            Canvas.Graphics.DrawPath(pen, edge);
        }
        float middle = area.Y + height / 2;
        DrawVersionMark(x + 6, middle - markSize / 2, markSize, isReady);

        string action = isReady ? Translate("Update") : Translate("Check");
        float buttonWidth = Canvas.MeasureText(action, 14, 1) + 44;
        float buttonX = x + width - buttonWidth;
        float buttonY = middle - buttonHeight / 2;
        bool isUpToDate = UpToDateAt != 0 && NowMs - UpToDateAt < UpToDateMs;
        if (!isReady && (IsLookingForUpdate || isUpToDate))
        {
            Canvas.FillGlass(buttonX, buttonY, buttonWidth, buttonHeight, .13f, ControlRadius);
            float center = buttonX + buttonWidth / 2;
            if (IsLookingForUpdate)
                DrawSpinner(center, middle, 18);
            else
                Canvas.DrawIcon(
                    Icons.CheckMark,
                    center,
                    middle,
                    8 + 10 * Motion.GetProgress(UpToDateAt, 240),
                    ReadyColor
                );
        }
        else
            Widgets.DrawButton(
                action,
                buttonX,
                buttonY,
                buttonWidth,
                isReady ? Install : () => RunAndReport(LookAsync),
                height: buttonHeight
            );

        float left = x + markSize + 26;
        float room = x + width - buttonWidth - 16 - left;
        int ink = isReady ? 0x000000 : InkColor;
        string name = "Aura " + Application.ProductVersion.Split('+')[0];
        Canvas.DrawLabel(name, left, middle - 36, room, 38, 28, ink, 2);
        float textLeft = left;
        if (isLatest && UpdateCheckedAt != null)
        {
            Canvas.DrawIcon(Icons.CheckMark, left + 7, middle + 18, 14, ReadyColor);
            textLeft += 23;
        }
        Canvas.DrawParagraph(
            DescribeUpdate(),
            textLeft,
            middle + 8,
            room - (textLeft - left),
            14,
            isReady ? ink : MutedColor,
            isReady ? 1 : 0
        );
        Window.SettingsScreen.SettingY += height + 14;
    }

    private void DrawSpinner(float centerX, float centerY, float size)
    {
        var area = new RectangleF(centerX - size / 2, centerY - size / 2, size, size);
        using var track = new Pen(GetClearInk(.18f), 2.6f);
        Canvas.Graphics.DrawEllipse(track, area);
        using var arc = new Pen(ToColor(InkColor), 2.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        // Without animations it stays still, and the text says what is happening.
        float turn = Motion.IsEnabled ? NowMs % 900 * .4f : 0;
        Canvas.Graphics.DrawArc(arc, area, turn - 90, 100);
        Motion.Animate(60);
    }

    private void DrawVersionMark(float x, float y, float size, bool isOnColor)
    {
        if (isOnColor)
        {
            DrawLogo(Canvas.Graphics, x + 4, y + 4, size - 8, Color.Black);
            return;
        }
        // The mark has a white part, which would be lost on the light theme.
        Canvas.FillRoundedRect(x, y, size, size, 0x000000, 14);
        float inset = size * .22f;
        DrawLogo(Canvas.Graphics, x + inset, y + inset, size - 2 * inset);
    }

    /// <summary>After an update, the music goes on as soon as Aura PC is ready.</summary>
    internal void PlayOnStart(long now)
    {
        if (PlayOnStartUntil == 0)
            return;
        if (now > PlayOnStartUntil || Window.IsPlaying)
        {
            PlayOnStartUntil = 0;
            return;
        }
        if (
            !Window.IsSuspended
            || Window.CurrentTrack == null
            || !Window.SoloistScreen.IsReceiverReady
            || Window.DevicesScreen.IsScanningDevices
        )
            return;
        PlayOnStartUntil = 0;
        RunAndReport(Window.TogglePlaybackAsync);
    }

    /// <returns>The width it used, with the space to the next control.</returns>
    internal float DrawButton(float right)
    {
        if (NewVersion == null)
            return 0;
        string label = Translate("Update");
        float width = Canvas.MeasureText(label, 13, 1) + 26;
        float x = right - width;
        Widgets.DrawButton(label, x, 15, width, Install, height: 30);
        if (new RectangleF(x, 15, width, 30).Contains(Widgets.Pointer))
            Widgets.SetTooltip(DescribeReadyVersion(), x + width / 2, 30);
        return width + 24;
    }
}
