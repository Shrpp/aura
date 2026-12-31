namespace Aura;

/// <summary>A form that prepares an email for the maintainer.</summary>
internal sealed partial class ReportScreen(MainWindow window) : AppScreen(window)
{
    internal enum ReportTopic
    {
        Problem,
        Idea,
        Other,
    }

    private ReportTopic _topic;

    private const float ReportFieldY = 176;
    private const float ReportFieldHeight = 118;
    internal TextBox Box { get; } =
        new()
        {
            Multiline = true,
            BorderStyle = BorderStyle.None,
            BackColor = ToColor(FieldColor),
            ForeColor = ToColor(InkColor),
            MaxLength = ProblemReport.MaxTextLength,
            Visible = false,
        };
    private float ReportWidth =>
        Math.Min(Window.ClientSize.Width / Canvas.Scale - 2 * MainWindow.PageMargin, 720);

    private string Question =>
        _topic switch
        {
            ReportTopic.Problem => Translate("What happened?"),
            ReportTopic.Idea => Translate("What would you like Aura to do?"),
            _ => Translate("What do you want to say?"),
        };

    internal void Initialize()
    {
        Window.Controls.Add(Box);
        Box.GotFocus += (s, e) => Invalidate();
        Box.LostFocus += (s, e) => Invalidate();
    }

    internal void Layout()
    {
        Box.Visible =
            Window.Page == Page.Report
            && Window.OpenOverlay == MainWindow.Overlay.None
            && !Window.IsMiniPlayer;
        if (!Box.Visible)
            return;
        Box.AccessibleName = Question;
        Window.PlaceField(Box, MainWindow.PageMargin + 14, ReportFieldY, ReportWidth - 28, 40, 15);
        Box.SetBounds(
            0,
            Canvas.ToPixels(ReportFieldY + 11),
            0,
            Canvas.ToPixels(ReportFieldHeight - 20),
            BoundsSpecified.Y | BoundsSpecified.Height
        );
    }

    internal void Open() => Open(ReportTopic.Problem);

    internal void Open(ReportTopic topic)
    {
        _topic = topic;
        if (Window.SoloistScreen.SoloistExpiresAt == null && Window.SoloistScreen.ReceiverInstalled)
            RunAndReport(Window.SoloistScreen.ReadSoloistExpiryAsync);
        Navigate(Page.Report);
        Window.LayoutInputs();
        Box.Focus();
    }

    /// <summary>
    /// What helps to find a fault, without names, songs, devices, keys or account data. Always in
    /// English, for whoever reads it.
    /// </summary>
    internal string[] DescribeAura()
    {
        string output =
            Output.PrefersLocalOutput ? "Aura PC"
            : Output.Name == "" ? "none"
            : "another device";
        string soloist =
            !Window.SoloistScreen.ReceiverInstalled ? "not installed"
            : Window.SoloistScreen.ReceiverExpired ? "expired"
            : Window.SoloistScreen.ReceiverFailed ? "closed by itself"
            : Output.IsReceiverReady ? "linked"
            : Output.ReceiverRunning ? "running, not linked"
            : Window.SoloistScreen.ReceiverConfigured ? "stopped"
            : "without a key";
        if (Window.SoloistScreen.SoloistExpiresAt is DateTime end)
            soloist += $", expires {end:yyyy-MM-dd}";
        return
        [
            $"Aura {Application.ProductVersion.Split('+')[0]}, Windows {Environment.OSVersion.Version}, .NET {Environment.Version}",
            $"Language {Settings.Language}, theme {Settings.Theme}, scale {Canvas.Scale:P0}".Replace(
                '\u00a0',
                ' '
            ),
            $"Spotify {(Spotify.Connected ? "connected" : "not connected")}, output: {output}",
            $"Soloist: {soloist}",
            $"Sound: {(Window.SoloistScreen.SoundProblem == SoundProblem.None ? "no problem seen" : Window.SoloistScreen.SoundProblem)}",
            .. ProblemReport.Errors.Select(error => "Error " + error),
        ];
    }

    internal string GetReport() =>
        string.Join(
            "\r\n\r\n",
            new[]
            {
                Box.Text.Trim(),
                _topic == ReportTopic.Problem ? string.Join("\r\n", DescribeAura()) : "",
            }.Where(part => part != "")
        );

    internal void OpenEmail()
    {
        if (Box.Text.Trim() == "")
        {
            ShowToast(
                _topic == ReportTopic.Problem
                    ? Translate("Write what happened first.")
                    : Translate("Write your message first.")
            );
            Box.Focus();
            return;
        }
        string report = GetReport();
        var (address, fits) = ProblemReport.CreateEmail(report);
        if (!fits)
        {
            Clipboard.SetText(report);
            ShowToast(Translate("The report is long, so it's copied. Paste it in the email."), 12);
        }
        try
        {
            OpenUrl(address);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            ShowToast(Translate("Windows has no email app. Copy the report instead."), 8);
        }
    }

    private void CopyReport()
    {
        Clipboard.SetText(GetReport());
        ShowToast(Translate("Report copied."), 3);
    }

    internal void Draw()
    {
        const float lineHeight = 21;
        Window.DrawPageTitle(
            _topic switch
            {
                ReportTopic.Problem => Translate("Report a problem"),
                ReportTopic.Idea => Translate("Share an idea"),
                _ => Translate("Write to the author"),
            }
        );
        Canvas.DrawLabel(Question, ContentLeft, 140, ReportWidth, 26, 16, InkColor, 1);
        Window.DrawField(Box, ContentLeft, ReportFieldY, ReportWidth, ReportFieldHeight);
        float y = ReportFieldY + ReportFieldHeight + 14;
        string write = Translate("Open the email");
        float width = Canvas.MeasureText(write, 14, 1) + 40;
        Widgets.DrawButton(write, ContentLeft, y, width, OpenEmail);
        string copy = Translate("Copy");
        Widgets.DrawButton(
            copy,
            ContentLeft + width + 10,
            y,
            Canvas.MeasureText(copy, 14, 1) + 40,
            CopyReport,
            false
        );
        Window.DrawHintText(
            Translate("Your email app opens with this written. You only have to send it."),
            y + 48
        );
        if (_topic != ReportTopic.Problem)
            return;
        y += 84;
        Canvas.DrawLabel(
            Translate("Aura adds this"),
            ContentLeft,
            y,
            ReportWidth,
            24,
            14,
            InkColor,
            1
        );
        y += 25;
        foreach (string line in DescribeAura())
        {
            if (y + lineHeight > PlayerTop)
                break;
            Canvas.DrawLabel(line, ContentLeft, y, ContentWidth, lineHeight, 13, MutedColor);
            y += lineHeight;
        }
    }
}
