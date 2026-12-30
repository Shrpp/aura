namespace Aura;

internal sealed partial class MainWindow
{
    private CancellationTokenSource _loginRequest;

    private async Task SignInAsync()
    {
        if (_loginRequest != null)
        {
            _loginRequest.Cancel();
            return;
        }
        _loginRequest = new(TimeSpan.FromMinutes(4));
        Invalidate();
        bool isFirstTime = !_spotify.Connected;
        try
        {
            await _spotify.LoginAsync(_inputBox.Text.Trim(), _loginRequest.Token);
            if (IsDisposed)
                return;
            _loginRequest.Dispose();
            _loginRequest = null;
            if (_overlay != Overlay.None)
                CloseOverlay();
            ResetHome();
            Navigate(Page.Home);
            ReadReceiverState();
            if (isFirstTime && FindGuideStep() is GuideStep.Player or GuideStep.Key)
            {
                // The panel closed with the change of page, and the guide goes on in it.
                ChangeSetting(() => _settings.IsGuidePending = true);
                OpenWelcome();
            }
            ShowToast(
                _spotify.MissingPermissions.Length == 0
                    ? Translate("Spotify connected.")
                    : Translate("Spotify connected, but a permission is missing.")
            );
            if (!IsReceiverRunning)
                RestoreReceiver();
            RunAndReport(LoadLibraryAsync);
            await SyncPlaybackAsync(true);
        }
        finally
        {
            _loginRequest?.Dispose();
            _loginRequest = null;
        }
    }

    private async Task LoadLibraryAsync()
    {
        await ReloadPlaylistsAsync();
        if (!_isTestMode)
            await ReadOwnUserAsync();
        RefreshHome();
    }

    private void SignOut()
    {
        _searchText = "";
        ClearSearch();
        ForgetSearches();
        ForgetSession();
        _likeLogin?.Cancel();
        ResetLikes();
        _activeDeviceId = "";
        ForgetDj();
        _playbackSource = null;
        StopReceiver();
        ClearLyrics();
        _spotify.Forget();
        ResetPlayback();
        DisableStreamCounts();
        ResetPlaylists();
        ResetHome();
        _savedItems.Clear();
        _ownUserId = "";
        _accountName = _accountPhoto = "";
        _savedAlbums.Clear();
        _followedArtists.Clear();
        _devices.Clear();
        _upcoming.Clear();
        _outputName = "";
        _currentTrack = null;
        _isPlaying = false;
        _lyrics = new();
        foreach (var bitmap in _covers.Values)
            bitmap?.Dispose();
        _covers.Clear();
        _coverUsage.Clear();
        _coverRetryAt.Clear();
        Navigate(Page.Home);
        ShowToast(Translate("Session removed from this PC."));
    }
}
