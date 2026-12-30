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

    private static void TestReport(Action<bool, string> check, string dir)
    {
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
        var server = new FakeReports();
        window._reportServer = server;
        void Send()
        {
            // The text box belongs to this thread.
            var sending = window.SendReportAsync();
            while (!sending.IsCompleted)
                Application.DoEvents();
            sending.GetAwaiter().GetResult();
        }
        Send();
        check(server.Received == null, "an empty report is not sent");
        window._reportBox.Text = "Se paró la música\r\nLuego volvió";
        server.Answer = "<html>";
        Send();
        check(
            window._reportBox.Text != "" && window._toast is { IsError: true, ActionLabel: "Copy" },
            "a report that does not arrive keeps its text"
        );
        server.Answer = "sent";
        Send();
        check(
            server.Received.StartsWith(
                "Aura report\nSe paró la música\r\nLuego volvió\r\n\r\nAura "
            )
                && server.Received.Contains("Sound: Muted")
                && window._reportBox.Text == "",
            "the report carries the text and the details"
        );
        window.HideToast();
        SaveReportSnapshot(window, dir, "report-compact", new(880, 610));
        SaveReportSnapshot(window, dir, "report", new(1170, 758));
    }

    /// <summary>Stands for the script that sends the emails.</summary>
    private sealed class FakeReports : HttpMessageHandler
    {
        public string Received;
        public string Answer = "sent";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Received = await request.Content.ReadAsStringAsync(cancellationToken);
            return new() { Content = new StringContent(Answer) };
        }

        /// <summary>The window closes its connection after each report. This one goes on.</summary>
        protected override void Dispose(bool disposing) { }
    }
}
