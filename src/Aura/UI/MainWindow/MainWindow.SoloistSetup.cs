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
            || _page != Page.LocalAudio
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
        _soloistProgress = 0;
        Invalidate();
        var progress = new Progress<float>(part =>
        {
            _soloistProgress = part;
            Invalidate();
        });
        try
        {
            _receiver.Stop();
            if (file == null)
                await DownloadSoloistAsync(progress);
            else
                await Task.Run(() => _receiver.Install(file));
            if (IsDisposed)
                return;
            _soloistDownload = null;
            _receiverFailed = false;
            ReadReceiverState();
            if (_receiverConfigured)
            {
                ShowToast(Translate("Soloist is up to date."));
                if (_prefersLocalOutput)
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

    private void DrawSoloistInstallation()
    {
        DrawStep(
            Translate("Install it with one click"),
            Translate(
                "Aura takes Soloist from Spotify and checks its signature. It's about 10 MB."
            ),
            188
        );
        if (_isInstallingReceiver)
        {
            string progress = _soloistProgress is > 0 and < 1
                ? string.Format(Translate("Downloading… {0}%"), (int)(_soloistProgress * 100))
                : Translate("Installing…");
            DrawReceiverButton(progress, _contentLeft, () => { }, false);
            return;
        }
        string file = _soloistDownload;
        DrawReceiverButton(
            Translate("Install Soloist"),
            _contentLeft,
            () => RunAndReport(() => InstallSoloistAsync(file)),
            true
        );
        DrawStep(
            _awaitsSoloist
                ? Translate("Waiting for the download…")
                : Translate("Or do it from Spotify's page"),
            Translate("Choose x86_64 Windows and return. Aura finds it in Downloads."),
            342
        );
        string page = Translate("Open the page");
        DrawTextLink(page, _contentLeft, 416, OpenSoloistPage);
        DrawTextLink(
            Translate("Choose the file"),
            _contentLeft + MeasureText(page, 13, 1) + 24,
            416,
            ChooseSoloist
        );
    }

    private void DrawStep(string title, string hint, float y)
    {
        DrawLabel(title, _contentLeft, y, _contentWidth, 30, 17, InkColor, 1);
        DrawHintText(hint, y + 32);
    }
}
