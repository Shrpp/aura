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
    private bool _isLookingForUpdate;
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
        Invalidate();
        try
        {
            var release = await _updateFeed.FindNewAsync(AppUpdate.Current);
            _hasUpdateFailed = !_updateFeed.HasAnswered;
            if (IsDisposed || release == null || release.Version <= AppUpdate.FindNew())
                return;
            _downloadingVersion = release.Version;
            Invalidate();
            await _updateFeed.DownloadAsync(release, AppUpdate.UpdateFolder);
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
            _isLookingForUpdate = false;
            _downloadingVersion = null;
            _nextFeedCheckAt = NowMs + (_hasUpdateFailed ? FeedRetryMs : FeedCheckMs);
            if (!_hasUpdateFailed)
                _updateCheckedAt = DateTime.Now;
        }
        if (!IsDisposed)
            FindReadyVersion();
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
                _graphics.FillPath(halo, card);
            else
                FillGlass(area.X, area.Y, area.Width, area.Height, .055f, 16);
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
            _graphics.DrawPath(pen, edge);
        }
        float middle = area.Y + height / 2;
        DrawVersionMark(x + 6, middle - markSize / 2, markSize, isReady);

        string action = isReady ? Translate("Update") : Translate("Check");
        float buttonWidth = MeasureText(action, 14, 1) + 44;
        if (!_isLookingForUpdate)
            DrawButton(
                action,
                x + width - buttonWidth,
                middle - buttonHeight / 2,
                buttonWidth,
                isReady ? InstallUpdate : () => RunAndReport(LookForUpdateAsync),
                height: buttonHeight
            );

        float left = x + markSize + 26;
        float room = x + width - buttonWidth - 16 - left;
        int ink = isReady ? 0x000000 : InkColor;
        string name = "Aura " + Application.ProductVersion.Split('+')[0];
        DrawLabel(name, left, middle - 36, room, 38, 28, ink, 2);
        float textLeft = left;
        if (isLatest && _updateCheckedAt != null)
        {
            DrawIcon(Icons.CheckMark, left + 7, middle + 18, 14, ReadyColor);
            textLeft += 23;
        }
        DrawParagraph(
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

    /// <summary>It beats while Aura looks for a new version.</summary>
    private void DrawVersionMark(float x, float y, float size, bool isOnColor)
    {
        if (isOnColor)
        {
            DrawLogo(_graphics, x + 4, y + 4, size - 8, Color.Black);
            return;
        }
        // The mark has a white part, which would be lost on the light theme.
        FillRoundedRect(x, y, size, size, 0x000000, 14);
        float inset = size * .22f;
        if (_isLookingForUpdate && _animationsEnabled)
        {
            inset -= size * .05f * MathF.Sin(NowMs % 900 / 900f * MathF.Tau);
            Animate(60);
        }
        DrawLogo(_graphics, x + inset, y + inset, size - 2 * inset);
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
        float width = MeasureText(label, 13, 1) + 26;
        float x = right - width;
        DrawButton(label, x, 15, width, InstallUpdate, height: 30);
        if (new RectangleF(x, 15, width, 30).Contains(_pointer))
            SetTooltip(DescribeReadyVersion(), x + width / 2, 30);
        return width + 24;
    }
}
