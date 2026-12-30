namespace Aura;

/// <summary>
/// Spotify makes each Soloist expire. Aura offers the next one before the music stops.
/// </summary>
internal sealed partial class SoloistScreen
{
    private const int RenewalNoticeDays = 10;
    private const int RenewalCheckMs = 24 * 60 * 60 * 1000;

    /// <summary>Opening Aura already has enough to do.</summary>
    private const int FirstRenewalCheckMs = 60000;
    private long _nextRenewalCheckAt;
    internal DateTime? SoloistExpiresAt { get; set; }

    private bool ShouldRenewSoloist =>
        !NeedsSoloist
        && SoloistExpiresAt is DateTime end
        && end - DateTime.UtcNow < TimeSpan.FromDays(RenewalNoticeDays);

    private string SoloistEndDate =>
        SoloistExpiresAt?.ToLocalTime().ToString("M", CurrentCulture) ?? "";

    /// <summary>Called every second. Asks once a day, and only while someone can see it.</summary>
    internal void CheckRenewal(long now)
    {
        if (_nextRenewalCheckAt == 0)
            _nextRenewalCheckAt = now + FirstRenewalCheckMs;
        if (
            IsTestMode
            || now < _nextRenewalCheckAt
            || !Output.PrefersLocalOutput
            || !ReceiverConfigured
            || NeedsSoloist
            || IsInstallingReceiver
            || Window.IsMiniPlayer
            || !Window.Visible
            || Window.WindowState == FormWindowState.Minimized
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

    internal async Task ReadSoloistExpiryAsync()
    {
        if (!IsTestMode)
            SoloistExpiresAt = await Task.Run(Receiver.ReadExpiry);
    }

    internal void OfferRenewal()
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
        if (IsInstallingReceiver)
        {
            DrawSoloistProgress(ContentLeft, y + 8, Math.Min(ContentWidth, 440));
            return;
        }
        if (SoloistExpiresAt == null)
            return;
        Window.DrawHintText(
            string.Format(Translate("This version of Soloist works until {0}."), SoloistEndDate),
            y
        );
        if (ShouldRenewSoloist)
            Widgets.DrawButton(
                Translate("Renew"),
                ContentLeft,
                y + 38,
                Canvas.MeasureText(Translate("Renew"), 14, 1) + 40,
                RenewSoloist
            );
    }
}
