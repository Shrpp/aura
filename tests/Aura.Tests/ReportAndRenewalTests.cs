namespace Aura;

internal sealed partial class MainWindow
{
    private static void SaveReportSnapshot(MainWindow window, string dir, string name, Size size)
    {
        window.ClientSize = size;
        using var image = new Bitmap(size.Width, size.Height);
        using (var graphics = Graphics.FromImage(image))
            window.DrawWindow(graphics);
        image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
    }

    private static void TestRenewalNotice(Action<bool, string> check, string dir)
    {
        check(
            SoloistReceiver.ParseExpiry(
                "soloist 2.1.1.20 build 1798567283 (20261229) (gf827bc67b2) (windows/x86_64)"
            ) == new DateTime(2027, 3, 29, 18, 1, 23, DateTimeKind.Utc)
                && SoloistReceiver.ParseExpiry("soloist 3") == null
                && SoloistReceiver.ParseExpiry("") == null,
            "the end of Soloist is 90 days after its build"
        );
        using var window = new MainWindow(true);
        window._receiverInstalled = window._receiverConfigured = true;
        window._soloistExpiresAt = DateTime.UtcNow.AddDays(30);
        window.OfferRenewal();
        check(window._toast == null, "Soloist is not renewed too early");
        window._soloistExpiresAt = DateTime.UtcNow.AddDays(6);
        window.OfferRenewal();
        check(
            window._toast is { ActionLabel: "Renew", Action: not null },
            "Aura offers the renewal some days before"
        );
        window.Navigate(Page.LocalAudio);
        window._receiverInstalled = window._receiverConfigured = true;
        SaveReportSnapshot(window, dir, "soloist-renewal-compact", new(880, 610));
    }

    private static void SaveVersionCards(string dir)
    {
        using var window = new MainWindow(true);
        window.Navigate(Page.Settings);
        window.OpenSettings(SettingsSection.Data);
        window._updateCheckedAt = new DateTime(2026, 12, 30, 16, 55, 0);
        SaveReportSnapshot(window, dir, "version-latest", new(1170, 758));
        SetLanguage("fr");
        SaveReportSnapshot(window, dir, "version-latest-fr-compact", new(880, 610));
        window._newVersion = new(0, 28, 0, 0);
        SaveReportSnapshot(window, dir, "version-ready-fr-compact", new(880, 610));
        SetLanguage("en");
        SaveReportSnapshot(window, dir, "version-ready", new(1170, 758));
        window._newVersion = null;
        window._isLookingForUpdate = true;
        SaveReportSnapshot(window, dir, "version-looking", new(1170, 758));
        window._isLookingForUpdate = false;
        window._upToDateAt = NowMs - 400;
        SaveReportSnapshot(window, dir, "version-check", new(1170, 758));
        window._upToDateAt = 0;
        window.ChangeSetting(() => window._settings.Theme = Theme.Light);
        SaveReportSnapshot(window, dir, "version-latest-light", new(1170, 758));
        window.ChangeSetting(() => window._settings.Theme = Theme.Dark);
    }

    private static void TestReport(Action<bool, string> check, string dir)
    {
        SaveVersionCards(dir);
        static Exception Fail(Exception error)
        {
            try
            {
                throw error;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }
        string error = ProblemReport.Describe(
            Fail(
                new HttpRequestException(
                    "private name",
                    (Exception)null,
                    System.Net.HttpStatusCode.BadGateway
                )
            )
        );
        check(
            error.StartsWith("HttpRequestException 502 in ") && !error.Contains("private"),
            "an error is described without its message"
        );
        using var window = new MainWindow(true);
        window._outputName = "Private phone";
        window._soundProblem = SoundProblem.Muted;
        window.ShowError(Fail(new FormatException("private name")));
        check(window._toast.ActionLabel == "Report", "an unknown error can be reported");
        string details = string.Join("\n", window.DescribeAura());
        check(
            details.Contains("output: another device")
                && details.Contains("Sound: Muted")
                && details.Contains("FormatException")
                && !details.Contains("rivate"),
            "the details have no names of devices or messages"
        );
        window.HideToast();
        window.OpenReport();
        check(
            window._page == Page.Report && window._reportBox.Multiline,
            "the form opens with room to write"
        );
        window.OpenEmail();
        check(
            window._toast.Message == "Write what happened first.",
            "an empty report opens no email"
        );
        window._reportBox.Text = "Se paró la música & no volvió\r\nLuego sí";
        var (address, fits) = ProblemReport.CreateEmail(window.GetReport());
        string[] parts = Uri.UnescapeDataString(address).Split("&body=");
        check(
            fits
                && parts[0] == "mailto:me@shrpp.dev?subject=Aura: Se paró la música & no volvió"
                && parts[1].StartsWith("Se paró la música & no volvió\r\nLuego sí\r\n\r\nAura ")
                && parts[1].Contains("Sound: Muted")
                && address.Count(letter => letter == '&') == 1,
            "the email carries the text and the details"
        );
        var (shorter, longFits) = ProblemReport.CreateEmail(new string('ñ', 1500));
        check(
            !longFits && shorter.Length <= 2000 && !shorter.Contains("&body="),
            "a long report is left out of the address"
        );
        window.HideToast();
        SaveReportSnapshot(window, dir, "report-compact", new(880, 610));
        SaveReportSnapshot(window, dir, "report", new(1170, 758));
    }
}
