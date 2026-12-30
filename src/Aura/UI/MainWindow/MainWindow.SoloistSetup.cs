namespace Aura;

/// <summary>Installs Soloist from Spotify's server, or from a file that the user already has.</summary>
internal sealed partial class MainWindow
{
    private bool _receiverExpired;
    private bool _isInstallingReceiver;
    private bool _isLookingForSoloist;

    /// <summary>The user went to the page, so the file is installed as soon as it arrives.</summary>
    private bool _awaitsSoloist;
    private string _soloistDownload;
    private float _soloistProgress;

    private bool NeedsSoloist => !_receiverInstalled || _receiverExpired;

    private async void LookForSoloist()
    {
        if (
            _isTestMode
            || _page != Page.LocalAudio && !IsGuideAt(GuideStep.Player)
            || !NeedsSoloist
            || _isInstallingReceiver
            || _isLookingForSoloist
        )
            return;
        _isLookingForSoloist = true;
        string found = null;
        try
        {
            found = await Task.Run(() => _receiver.FindDownload(SoloistReceiver.DownloadsFolder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            // The user can still choose the file.
        }
        finally
        {
            _isLookingForSoloist = false;
        }
        if (IsDisposed || _isInstallingReceiver)
            return;
        if (!_receiverInstalled && _receiver.Installed)
        {
            // Someone unzipped it by hand.
            ReadReceiverState();
            LayoutReceiverKey();
            Invalidate();
            return;
        }
        if (found != _soloistDownload)
        {
            _soloistDownload = found;
            Invalidate();
        }
        if (found != null && _awaitsSoloist)
            RunAndReport(() => InstallSoloistAsync(found));
    }

    /// <param name="file">Null to take it from Spotify.</param>
    private async Task InstallSoloistAsync(string file)
    {
        if (_isInstallingReceiver)
            return;
        _isInstallingReceiver = true;
        // After a failure, the next attempt is the user's choice.
        _awaitsSoloist = false;
        // A file that is already here has nothing left to download.
        _soloistProgress = file == null ? 0 : 1;
        Invalidate();
        var progress = new Progress<float>(part =>
        {
            _soloistProgress = part;
            Invalidate();
        });
        try
        {
            if (file == null)
                await DownloadSoloistAsync(progress);
            else
                await Task.Run(() => _receiver.Install(file));
            if (IsDisposed)
                return;
            _soloistDownload = null;
            _receiverFailed = false;
            // The one that is playing goes on. The new one starts after it.
            bool keepsPlaying = _isPlaying && _receiver.Running;
            if (!keepsPlaying)
            {
                _receiver.Stop();
                _receiverDeviceId = "";
                _isReceiverLoggedIn = false;
            }
            ReadReceiverState();
            await ReadSoloistExpiryAsync();
            if (IsDisposed)
                return;
            if (_receiverConfigured)
            {
                ShowToast(Translate("Soloist is up to date."));
                if (_prefersLocalOutput && !_receiver.Running)
                    StartReceiver();
                return;
            }
            ShowToast(Translate("Soloist is installed. Now add your key."));
            LayoutReceiverKey();
            if (_receiverKeyBox.Visible)
                _receiverKeyBox.Focus();
        }
        finally
        {
            _isInstallingReceiver = false;
        }
    }

    private async Task DownloadSoloistAsync(IProgress<float> progress)
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            await Task.Run(() => _receiver.DownloadAndInstallAsync(handler, progress.Report));
        }
        catch (Exception ex)
            when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            throw new InvalidOperationException(
                Translate("Soloist couldn't be downloaded. Try again or use Spotify's page.")
            );
        }
    }

    private void OpenSoloistPage()
    {
        _awaitsSoloist = true;
        OpenUrl(SoloistReceiver.DownloadsUrl);
    }

    private void ChooseSoloist()
    {
        using var dialog = new OpenFileDialog
        {
            Title = Translate("Choose the Soloist file"),
            Filter = "Soloist|*.zip;*.exe",
            InitialDirectory = SoloistReceiver.DownloadsFolder,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            RunAndReport(() => InstallSoloistAsync(dialog.FileName));
    }

    /// <summary>The page of the settings and the guide of the first day share these controls.</summary>
    private void DrawSoloistInstallation(float x, float y, float width)
    {
        if (_isInstallingReceiver)
        {
            DrawSoloistProgress(x, y + 6, Math.Min(width, 440));
            return;
        }
        string file = _soloistDownload;
        float right = DrawGuideAction(Translate("Install Soloist"), x, y, () =>
            RunAndReport(() => InstallSoloistAsync(file))
        );
        if (IsGuideAt(GuideStep.Player))
            _widgets.DrawTab(Translate("Not now"), right, y + 5, false, LeaveGuide, 14);
        y += 76;
        DrawStep(
            _awaitsSoloist
                ? Translate("Waiting for the download…")
                : Translate("Or do it from Spotify's page"),
            Translate("Choose x86_64 Windows and return. Aura finds it in Downloads."),
            x,
            y,
            width
        );
        string page = Translate("Open the page");
        DrawTextLink(page, x, y + 60, OpenSoloistPage);
        DrawTextLink(
            Translate("Choose the file"),
            x + _canvas.MeasureText(page, 13, 1) + 24,
            y + 60,
            ChooseSoloist
        );
    }

    /// <summary>A bar in the colours of Aura, like the one of the setup.</summary>
    private void DrawSoloistProgress(float x, float y, float width)
    {
        const float height = 6;
        _canvas.FillRoundedRect(x, y, width, height, FieldColor, height / 2);
        // A bar narrower than its own height would not be round.
        float done = Math.Max(height, width * _soloistProgress);
        using var bar = CreateRoundedRect(x, y, done, height, height / 2);
        using var brush = CreateHaloBrush(new(x, y, width, height));
        _canvas.Graphics.FillPath(brush, bar);
        _canvas.DrawLabel(
            _soloistProgress < 1 ? Translate("Downloading…") : Translate("Installing…"),
            x,
            y + 16,
            width,
            24,
            14,
            MutedColor
        );
    }

    private void DrawStep(string title, string hint, float x, float y, float width)
    {
        _canvas.DrawLabel(title, x, y, width, 26, 16, InkColor, 1);
        _canvas.DrawLabel(hint, x, y + 27, width, 22, 14, MutedColor);
    }
}
