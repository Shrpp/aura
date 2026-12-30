namespace Aura;

/// <summary>Installs Soloist from Spotify's server, or from a file that the user already has.</summary>
internal sealed partial class SoloistScreen
{
    internal bool IsInstallingReceiver { get; set; }
    private bool _isLookingForSoloist;

    /// <summary>The user went to the page, so the file is installed as soon as it arrives.</summary>
    private bool _awaitsSoloist;
    private string _soloistDownload;
    internal float SoloistProgress { get; set; }
    internal bool ReceiverExpired { get; set; }

    internal bool NeedsSoloist => !ReceiverInstalled || ReceiverExpired;

    internal async void LookForSoloist()
    {
        if (
            IsTestMode
            || Window.Page != Page.LocalAudio
                && !Window.GuideScreen.IsGuideAt(GuideScreen.GuideStep.Player)
            || !NeedsSoloist
            || IsInstallingReceiver
            || _isLookingForSoloist
        )
            return;
        _isLookingForSoloist = true;
        string found = null;
        try
        {
            found = await Task.Run(() =>
                Window.Receiver.FindDownload(SoloistReceiver.DownloadsFolder)
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            // The user can still choose the file.
        }
        finally
        {
            _isLookingForSoloist = false;
        }
        if (IsDisposed || IsInstallingReceiver)
            return;
        if (!ReceiverInstalled && Window.Receiver.Installed)
        {
            // Someone unzipped it by hand.
            ReadReceiverState();
            Layout();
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
        if (IsInstallingReceiver)
            return;
        IsInstallingReceiver = true;
        // After a failure, the next attempt is the user's choice.
        _awaitsSoloist = false;
        // A file that is already here has nothing left to download.
        SoloistProgress = file == null ? 0 : 1;
        Invalidate();
        var progress = new Progress<float>(part =>
        {
            SoloistProgress = part;
            Invalidate();
        });
        try
        {
            if (file == null)
                await DownloadSoloistAsync(progress);
            else
                await Task.Run(() => Window.Receiver.Install(file));
            if (IsDisposed)
                return;
            _soloistDownload = null;
            ReceiverFailed = false;
            // The one that is playing goes on. The new one starts after it.
            bool keepsPlaying = Window.IsPlaying && Window.Receiver.Running;
            if (!keepsPlaying)
            {
                Window.Receiver.Stop();
                ReceiverDeviceId = "";
                IsReceiverLoggedIn = false;
            }
            ReadReceiverState();
            await ReadSoloistExpiryAsync();
            if (IsDisposed)
                return;
            if (ReceiverConfigured)
            {
                ShowToast(Translate("Soloist is up to date."));
                if (PrefersLocalOutput && !Window.Receiver.Running)
                    StartReceiver();
                return;
            }
            ShowToast(Translate("Soloist is installed. Now add your key."));
            Layout();
            if (ReceiverKeyBox.Visible)
                ReceiverKeyBox.Focus();
        }
        finally
        {
            IsInstallingReceiver = false;
        }
    }

    private async Task DownloadSoloistAsync(IProgress<float> progress)
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            await Task.Run(() => Window.Receiver.DownloadAndInstallAsync(handler, progress.Report));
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
        if (dialog.ShowDialog(Window) == DialogResult.OK)
            RunAndReport(() => InstallSoloistAsync(dialog.FileName));
    }

    /// <summary>The page of the settings and the guide of the first day share these controls.</summary>
    internal void DrawSoloistInstallation(float x, float y, float width)
    {
        if (IsInstallingReceiver)
        {
            DrawSoloistProgress(x, y + 6, Math.Min(width, 440));
            return;
        }
        string file = _soloistDownload;
        float right = Window.GuideScreen.DrawGuideAction(Translate("Install Soloist"), x, y, () =>
            RunAndReport(() => InstallSoloistAsync(file))
        );
        if (Window.GuideScreen.IsGuideAt(GuideScreen.GuideStep.Player))
            Widgets.DrawTab(
                Translate("Not now"),
                right,
                y + 5,
                false,
                Window.GuideScreen.LeaveGuide,
                14
            );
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
        Window.GuideScreen.DrawTextLink(page, x, y + 60, OpenSoloistPage);
        Window.GuideScreen.DrawTextLink(
            Translate("Choose the file"),
            x + Canvas.MeasureText(page, 13, 1) + 24,
            y + 60,
            ChooseSoloist
        );
    }

    /// <summary>A bar in the colours of Aura, like the one of the setup.</summary>
    private void DrawSoloistProgress(float x, float y, float width)
    {
        const float height = 6;
        Canvas.FillRoundedRect(x, y, width, height, FieldColor, height / 2);
        // A bar narrower than its own height would not be round.
        float done = Math.Max(height, width * SoloistProgress);
        using var bar = CreateRoundedRect(x, y, done, height, height / 2);
        using var brush = CreateHaloBrush(new(x, y, width, height));
        Canvas.Graphics.FillPath(brush, bar);
        Canvas.DrawLabel(
            SoloistProgress < 1 ? Translate("Downloading…") : Translate("Installing…"),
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
        Canvas.DrawLabel(title, x, y, width, 26, 16, InkColor, 1);
        Canvas.DrawLabel(hint, x, y + 27, width, 22, 14, MutedColor);
    }
}
