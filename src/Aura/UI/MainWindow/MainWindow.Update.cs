namespace Aura;

/// <summary>Offers a new version in the top bar and installs it with one click.</summary>
internal sealed partial class MainWindow
{
    private const int UpdateCheckMs = 30000;
    private const int MaxPlayOnStartMs = 45000;

    private const int FeedCheckMs = 6 * 60 * 60 * 1000;

    private readonly UpdateFeed _updateFeed = UpdateFeed.Create();
    private UpdateFeed.Release _release;
    private bool _isDownloadingUpdate;
    private long _nextFeedCheckAt;
    private Version _newVersion;
    private long _nextUpdateCheckAt;
    private long _playOnStartUntil;

    private void CheckForUpdate(long now)
    {
        if (_isTestMode || now < _nextUpdateCheckAt)
            return;
        _nextUpdateCheckAt = now + UpdateCheckMs;
        if (now >= _nextFeedCheckAt)
        {
            _nextFeedCheckAt = now + FeedCheckMs;
            RunAndReport(async () =>
                _release = await _updateFeed.FindNewAsync(AppUpdate.Current) ?? _release
            );
        }
        var found = AppUpdate.FindNew();
        // A version that is already on this PC needs no download.
        if (_release != null && (found == null || _release.Version > found))
            found = _release.Version;
        if (Equals(found, _newVersion))
            return;
        _newVersion = found;
        Invalidate();
    }

    private async Task InstallUpdateAsync()
    {
        if (_isDownloadingUpdate)
            return;
        if (!Equals(AppUpdate.FindNew(), _newVersion) && !await DownloadUpdateAsync())
            return;
        AppUpdate.Start(keepsPlaying: _isPlaying && CanControlLocally);
        ExitCompletely();
    }

    private async Task<bool> DownloadUpdateAsync()
    {
        _isDownloadingUpdate = true;
        ShowToast(
            string.Format(Translate("Downloading Aura {0}…"), _release.Version.ToString(3)),
            60
        );
        try
        {
            await _updateFeed.DownloadAsync(_release, AppUpdate.UpdateFolder);
            if (IsDisposed)
                return false;
            if (Equals(AppUpdate.FindNew(), _release.Version))
                return true;
        }
        catch (Exception ex)
            when (ex
                    is HttpRequestException
                        or OperationCanceledException
                        or IOException
                        or InvalidDataException
                        or UnauthorizedAccessException
            ) { }
        finally
        {
            _isDownloadingUpdate = false;
        }
        if (!IsDisposed)
            ShowToast(Translate("The new version could not be downloaded. Try again later."));
        return false;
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
        DrawButton(label, x, 15, width, () => RunAndReport(InstallUpdateAsync), height: 30);
        if (new RectangleF(x, 15, width, 30).Contains(_pointer))
            SetTooltip(
                string.Format(
                    Translate("Aura {0} is ready. The music stops for a few seconds."),
                    _newVersion.ToString(3)
                ),
                x + width / 2,
                30
            );
        return width + 24;
    }
}
