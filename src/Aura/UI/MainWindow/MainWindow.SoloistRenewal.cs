namespace Aura;

/// <summary>Spotify makes each Soloist expire. Aura offers the next one before the music stops.</summary>
internal sealed partial class MainWindow
{
    private const int RenewalNoticeDays = 10;
    private const int RenewalCheckMs = 24 * 60 * 60 * 1000;

    /// <summary>Opening Aura already has enough to do.</summary>
    private const int FirstRenewalCheckMs = 60000;

    private DateTime? _soloistExpiresAt;
    private long _nextRenewalCheckAt;

    private bool ShouldRenewSoloist =>
        !NeedsSoloist
        && _soloistExpiresAt is DateTime end
        && end - DateTime.UtcNow < TimeSpan.FromDays(RenewalNoticeDays);

    private string SoloistEndDate =>
        _soloistExpiresAt?.ToLocalTime().ToString("M", CurrentCulture) ?? "";

    /// <summary>Called every second. Asks once a day, and only while someone can see it.</summary>
    private void CheckRenewal(long now)
    {
        if (_nextRenewalCheckAt == 0)
            _nextRenewalCheckAt = now + FirstRenewalCheckMs;
        if (
            _isTestMode
            || now < _nextRenewalCheckAt
            || !_prefersLocalOutput
            || !_receiverConfigured
            || NeedsSoloist
            || _isInstallingReceiver
            || _isMiniPlayer
            || !Visible
            || WindowState == FormWindowState.Minimized
        )
            return;
        _nextRenewalCheckAt = now + RenewalCheckMs;
        RunAndReport(async () =>
        {
            await ReadSoloistExpiryAsync();
            if (!IsDisposed)
                OfferRenewal();
        });
    }

    private async Task ReadSoloistExpiryAsync()
    {
        if (!_isTestMode)
            _soloistExpiresAt = await Task.Run(_receiver.ReadExpiry);
    }

    private void OfferRenewal()
    {
        if (!ShouldRenewSoloist)
            return;
        ShowToast(
            new Toast(
                string.Format(Translate("Soloist stops working on {0}"), SoloistEndDate),
                Translate("Renew it now. It doesn't cut the music."),
                ActionLabel: Translate("Renew"),
                Action: RenewSoloist
            ),
            20
        );
    }

    private void RenewSoloist()
    {
        ShowToast(Translate("Renewing Soloist…"), 60);
        RunAndReport(() => InstallSoloistAsync(null));
    }

    private void DrawRenewal(float y)
    {
        if (_isInstallingReceiver)
        {
            DrawSoloistProgress(_contentLeft, y + 8, Math.Min(_contentWidth, 440));
            return;
        }
        if (_soloistExpiresAt == null)
            return;
        DrawHintText(
            string.Format(Translate("This version of Soloist works until {0}."), SoloistEndDate),
            y
        );
        if (ShouldRenewSoloist)
            _widgets.DrawButton(
                Translate("Renew"),
                _contentLeft,
                y + 38,
                _canvas.MeasureText(Translate("Renew"), 14, 1) + 40,
                RenewSoloist
            );
    }
}
