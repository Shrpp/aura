namespace Aura;

/// <summary>A form that prepares an email about a problem for the maintainer.</summary>
internal sealed partial class MainWindow
{
    private const float ReportFieldY = 176;
    private const float ReportFieldHeight = 118;

    private readonly TextBox _reportBox = new()
    {
        Multiline = true,
        BorderStyle = BorderStyle.None,
        BackColor = ToColor(FieldColor),
        ForeColor = ToColor(InkColor),
        MaxLength = ProblemReport.MaxTextLength,
        Visible = false,
    };

    /// <summary>The keys that control the music or move the page belong to the text meanwhile.</summary>
    private bool IsTyping =>
        _inputBox.Focused || _receiverKeyBox.Focused || _streamKeyBox.Focused || _reportBox.Focused;

    private float ReportWidth => Math.Min(ClientSize.Width / _canvas.Scale - 2 * PageMargin, 720);

    private void InitializeReport()
    {
        Controls.Add(_reportBox);
        _reportBox.GotFocus += (s, e) => Invalidate();
        _reportBox.LostFocus += (s, e) => Invalidate();
    }

    private void LayoutReport()
    {
        _reportBox.Visible = _page == Page.Report && _overlay == Overlay.None && !_isMiniPlayer;
        if (!_reportBox.Visible)
            return;
        _reportBox.AccessibleName = Translate("What happened?");
        PlaceField(_reportBox, PageMargin + 14, ReportFieldY, ReportWidth - 28, 40, 15);
        _reportBox.SetBounds(
            0,
            _canvas.ToPixels(ReportFieldY + 11),
            0,
            _canvas.ToPixels(ReportFieldHeight - 20),
            BoundsSpecified.Y | BoundsSpecified.Height
        );
    }

    private void OpenReport()
    {
        if (_soloistExpiresAt == null && _receiverInstalled)
            RunAndReport(ReadSoloistExpiryAsync);
        Navigate(Page.Report);
        LayoutInputs();
        _reportBox.Focus();
    }

    /// <summary>
    /// What helps to find a fault, without names, songs, devices, keys or account data. Always in
    /// English, for whoever reads it.
    /// </summary>
    private string[] DescribeAura()
    {
        string output =
            _prefersLocalOutput ? "Aura PC"
            : _outputName == "" ? "none"
            : "another device";
        string soloist =
            !_receiverInstalled ? "not installed"
            : _receiverExpired ? "expired"
            : _receiverFailed ? "closed by itself"
            : IsReceiverReady ? "linked"
            : _receiverRunning ? "running, not linked"
            : _receiverConfigured ? "stopped"
            : "without a key";
        if (_soloistExpiresAt is DateTime end)
            soloist += $", expires {end:yyyy-MM-dd}";
        return
        [
            $"Aura {Application.ProductVersion.Split('+')[0]}, Windows {Environment.OSVersion.Version}, .NET {Environment.Version}",
            $"Language {_settings.Language}, theme {_settings.Theme}, scale {_canvas.Scale:P0}".Replace(
                '\u00a0',
                ' '
            ),
            $"Spotify {(_spotify.Connected ? "connected" : "not connected")}, output: {output}",
            $"Soloist: {soloist}",
            $"Sound: {(_soundProblem == SoundProblem.None ? "no problem seen" : _soundProblem)}",
            .. ProblemReport.Errors.Select(error => "Error " + error),
        ];
    }

    private string GetReport() =>
        string.Join(
            "\r\n\r\n",
            new[] { _reportBox.Text.Trim(), string.Join("\r\n", DescribeAura()) }.Where(part =>
                part != ""
            )
        );

    private void OpenEmail()
    {
        if (_reportBox.Text.Trim() == "")
        {
            ShowToast(Translate("Write what happened first."));
            _reportBox.Focus();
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

    private void DrawReportPage()
    {
        const float lineHeight = 21;
        DrawPageTitle(Translate("Report a problem"));
        _canvas.DrawLabel(
            Translate("What happened?"),
            _contentLeft,
            140,
            ReportWidth,
            26,
            16,
            InkColor,
            1
        );
        DrawField(_reportBox, _contentLeft, ReportFieldY, ReportWidth, ReportFieldHeight);
        float y = ReportFieldY + ReportFieldHeight + 14;
        string write = Translate("Open the email");
        float width = _canvas.MeasureText(write, 14, 1) + 40;
        _widgets.DrawButton(write, _contentLeft, y, width, OpenEmail);
        string copy = Translate("Copy");
        _widgets.DrawButton(
            copy,
            _contentLeft + width + 10,
            y,
            _canvas.MeasureText(copy, 14, 1) + 40,
            CopyReport,
            false
        );
        DrawHintText(
            Translate("Your email app opens with this written. You only have to send it."),
            y + 48
        );
        y += 84;
        _canvas.DrawLabel(
            Translate("Aura adds this"),
            _contentLeft,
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
            if (y + lineHeight > _playerTop)
                break;
            _canvas.DrawLabel(line, _contentLeft, y, _contentWidth, lineHeight, 13, MutedColor);
            y += lineHeight;
        }
    }
}
