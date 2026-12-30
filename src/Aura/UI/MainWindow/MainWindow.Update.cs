namespace Aura;

/// <summary>
/// Looks for new versions and downloads them in the background. The button of the top bar appears
/// when one is ready, so pressing it only closes Aura and opens the new one.
/// </summary>
internal sealed partial class MainWindow
{
    private const int UpdateCheckMs = 30000;
    private const int MaxPlayOnStartMs = 45000;

    private const int FeedCheckMs = 6 * 60 * 60 * 1000;
    private const int FeedRetryMs = 30 * 60 * 1000;

    private UpdateFeed _updateFeed = UpdateFeed.Create();

    /// <summary>A shorter turn of the spinner would look like a flicker.</summary>
    private const int MinSpinnerMs = 700;
    private const int UpToDateMs = 2000;

    private bool _isLookingForUpdate;
    private long _upToDateAt;
    private bool _hasUpdateFailed;
    private DateTime? _updateCheckedAt;
    private Version _downloadingVersion;
    private long _nextFeedCheckAt;

    /// <summary>It is on this PC, ready to be installed.</summary>
    private Version _newVersion;
    private long _nextUpdateCheckAt;
    private long _playOnStartUntil;

    private void CheckForUpdate(long now)
    {
        if (_isTestMode || now < _nextUpdateCheckAt)
            return;
        _nextUpdateCheckAt = now + UpdateCheckMs;
        FindReadyVersion();
        if (now >= _nextFeedCheckAt)
            RunAndReport(LookForUpdateAsync);
    }

    /// <summary>The scripts of the project can also leave one there.</summary>
    private void FindReadyVersion()
    {
        var found = AppUpdate.FindNew();
        if (Equals(found, _newVersion))
            return;
        _newVersion = found;
        Invalidate();
    }

    private async Task LookForUpdateAsync()
    {
        if (_isLookingForUpdate)
            return;
        _isLookingForUpdate = true;
        _hasUpdateFailed = false;
        _upToDateAt = 0;
        var spinner = _isTestMode ? Task.CompletedTask : Task.Delay(MinSpinnerMs);
        Invalidate();
        try
        {
            var release = await _updateFeed.FindNewAsync(AppUpdate.Current);
            _hasUpdateFailed = !_updateFeed.HasAnswered;
            if (!IsDisposed && release != null && !(release.Version <= AppUpdate.FindNew()))
            {
                _downloadingVersion = release.Version;
                Invalidate();
                await _updateFeed.DownloadAsync(release, AppUpdate.UpdateFolder);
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
            _isLookingForUpdate = false;
            _downloadingVersion = null;
            _nextFeedCheckAt = NowMs + (_hasUpdateFailed ? FeedRetryMs : FeedCheckMs);
            if (!_hasUpdateFailed)
                _updateCheckedAt = DateTime.Now;
        }
        if (IsDisposed)
            return;
        FindReadyVersion();
        if (_hasUpdateFailed || _newVersion != null)
            return;
        _upToDateAt = NowMs;
        _motion.Animate(260);
        Invalidate();
        // The button goes back to its text, also without animations.
        if (!_isTestMode)
            await Task.Delay(UpToDateMs);
    }

    private void InstallUpdate()
    {
        // Someone could have deleted it since it was found.
        FindReadyVersion();
        if (_newVersion == null)
            return;
        AppUpdate.Start(keepsPlaying: _isPlaying && CanControlLocally);
        ExitCompletely();
    }

    private string DescribeUpdate()
    {
        if (_newVersion != null)
            return DescribeReadyVersion();
        if (_downloadingVersion != null)
            return string.Format(
                Translate("Downloading Aura {0}…"),
                _downloadingVersion.ToString(3)
            );
        if (_isLookingForUpdate)
            return Translate("Looking for a new version…");
        if (_hasUpdateFailed)
            return Translate("Couldn't look for a new version. Try again later.");
        return _updateCheckedAt is DateTime time
            ? string.Format(
                Translate("You have the latest version. Checked at {0}."),
                time.ToString("t", CurrentCulture)
            )
            : Translate("Aura looks for new versions by itself");
    }

    private string DescribeReadyVersion() =>
        string.Format(
            Translate("Aura {0} is ready. The music stops for a few seconds."),
            _newVersion.ToString(3)
        );

    /// <summary>
    /// The version of Aura with its mark. It takes the colours of the mark when a new one waits.
    /// </summary>
    private void DrawVersionCard(float x, float width)
    {
        const float height = 128;
        const float markSize = 76;
        const float buttonHeight = 44;
        bool isReady = _newVersion != null;
        bool isLatest = !isReady && !_isLookingForUpdate && !_hasUpdateFailed;
        var area = new RectangleF(
            x - SettingCardPadding,
            _settingY + 3,
            width + 2 * SettingCardPadding,
            height
        );
        using (var card = CreateRoundedRect(area.X, area.Y, area.Width, area.Height, 16))
        using (var halo = CreateHaloBrush(area))
        {
            if (isReady)
                _canvas.Graphics.FillPath(halo, card);
            else
                _canvas.FillGlass(area.X, area.Y, area.Width, area.Height, .055f, 16);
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
            _canvas.Graphics.DrawPath(pen, edge);
        }
        float middle = area.Y + height / 2;
        DrawVersionMark(x + 6, middle - markSize / 2, markSize, isReady);

        string action = isReady ? Translate("Update") : Translate("Check");
        float buttonWidth = _canvas.MeasureText(action, 14, 1) + 44;
        float buttonX = x + width - buttonWidth;
        float buttonY = middle - buttonHeight / 2;
        bool isUpToDate = _upToDateAt != 0 && NowMs - _upToDateAt < UpToDateMs;
        if (!isReady && (_isLookingForUpdate || isUpToDate))
        {
            _canvas.FillGlass(buttonX, buttonY, buttonWidth, buttonHeight, .13f, ControlRadius);
            float center = buttonX + buttonWidth / 2;
            if (_isLookingForUpdate)
                DrawSpinner(center, middle, 18);
            else
                _canvas.DrawIcon(
                    Icons.CheckMark,
                    center,
                    middle,
                    8 + 10 * _motion.GetProgress(_upToDateAt, 240),
                    ReadyColor
                );
        }
        else
            _widgets.DrawButton(
                action,
                buttonX,
                buttonY,
                buttonWidth,
                isReady ? InstallUpdate : () => RunAndReport(LookForUpdateAsync),
                height: buttonHeight
            );

        float left = x + markSize + 26;
        float room = x + width - buttonWidth - 16 - left;
        int ink = isReady ? 0x000000 : InkColor;
        string name = "Aura " + Application.ProductVersion.Split('+')[0];
        _canvas.DrawLabel(name, left, middle - 36, room, 38, 28, ink, 2);
        float textLeft = left;
        if (isLatest && _updateCheckedAt != null)
        {
            _canvas.DrawIcon(Icons.CheckMark, left + 7, middle + 18, 14, ReadyColor);
            textLeft += 23;
        }
        _canvas.DrawParagraph(
            DescribeUpdate(),
            textLeft,
            middle + 8,
            room - (textLeft - left),
            14,
            isReady ? ink : MutedColor,
            isReady ? 1 : 0
        );
        _settingY += height + 14;
    }

    private void DrawSpinner(float centerX, float centerY, float size)
    {
        var area = new RectangleF(centerX - size / 2, centerY - size / 2, size, size);
        using var track = new Pen(GetClearInk(.18f), 2.6f);
        _canvas.Graphics.DrawEllipse(track, area);
        using var arc = new Pen(ToColor(InkColor), 2.6f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        // Without animations it stays still, and the text says what is happening.
        float turn = _motion.IsEnabled ? NowMs % 900 * .4f : 0;
        _canvas.Graphics.DrawArc(arc, area, turn - 90, 100);
        _motion.Animate(60);
    }

    private void DrawVersionMark(float x, float y, float size, bool isOnColor)
    {
        if (isOnColor)
        {
            DrawLogo(_canvas.Graphics, x + 4, y + 4, size - 8, Color.Black);
            return;
        }
        // The mark has a white part, which would be lost on the light theme.
        _canvas.FillRoundedRect(x, y, size, size, 0x000000, 14);
        float inset = size * .22f;
        DrawLogo(_canvas.Graphics, x + inset, y + inset, size - 2 * inset);
    }

    /// <summary>After an update, the music goes on as soon as Aura PC is ready.</summary>
    private void PlayOnStart(long now)
    {
        if (_playOnStartUntil == 0)
            return;
        if (now > _playOnStartUntil || _isPlaying)
        {
            _playOnStartUntil = 0;
            return;
        }
        if (!_isSuspended || _currentTrack == null || !IsReceiverReady || _isScanningDevices)
            return;
        _playOnStartUntil = 0;
        RunAndReport(TogglePlaybackAsync);
    }

    /// <returns>The width it used, with the space to the next control.</returns>
    private float DrawUpdateButton(float right)
    {
        if (_newVersion == null)
            return 0;
        string label = Translate("Update");
        float width = _canvas.MeasureText(label, 13, 1) + 26;
        float x = right - width;
        _widgets.DrawButton(label, x, 15, width, InstallUpdate, height: 30);
        if (new RectangleF(x, 15, width, 30).Contains(_widgets.Pointer))
            _widgets.SetTooltip(DescribeReadyVersion(), x + width / 2, 30);
        return width + 24;
    }
}
