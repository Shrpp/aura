namespace Aura;

/// <summary>Installs Soloist from the file that the user downloads from Spotify's page.</summary>
internal sealed partial class MainWindow
{
    private bool _receiverExpired;
    private bool _isInstallingReceiver;
    private bool _isLookingForSoloist;

    /// <summary>The user went to the page, so the file is installed as soon as it arrives.</summary>
    private bool _awaitsSoloist;
    private string _soloistDownload;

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

    private async Task InstallSoloistAsync(string file)
    {
        if (_isInstallingReceiver)
            return;
        _isInstallingReceiver = true;
        // After a failure, the next attempt is the user's choice.
        _awaitsSoloist = false;
        Invalidate();
        try
        {
            _receiver.Stop();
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

    private void DownloadSoloist()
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
        string file = _soloistDownload;
        bool isFound = file != null || _isInstallingReceiver;
        DrawStep(
            isFound
                ? Translate("Soloist is in your Downloads")
                : Translate("1. Download it from Spotify's page"),
            isFound
                ? Translate("Aura checks that it comes from Spotify and installs it.")
                : Translate("On the page that opens, choose x86_64 Windows."),
            188
        );
        if (_isInstallingReceiver)
        {
            DrawReceiverButton(Translate("Installing…"), _contentLeft, () => { }, false);
            return;
        }
        float x = isFound
            ? DrawReceiverButton(
                Translate("Install Soloist"),
                _contentLeft,
                () => RunAndReport(() => InstallSoloistAsync(file)),
                true
            )
            : DrawReceiverButton(
                Translate("Download Soloist"),
                _contentLeft,
                DownloadSoloist,
                true
            );
        DrawReceiverButton(Translate("Choose the file"), x, ChooseSoloist, false);
        if (!isFound)
            DrawStep(
                _awaitsSoloist
                    ? Translate("2. Waiting for the download…")
                    : Translate("2. Come back to Aura"),
                Translate("It finds the file in Downloads and installs it. Don't unzip it."),
                342
            );
    }

    private void DrawStep(string title, string hint, float y)
    {
        DrawLabel(title, _contentLeft, y, _contentWidth, 30, 17, InkColor, 1);
        DrawHintText(hint, y + 32);
    }
}
