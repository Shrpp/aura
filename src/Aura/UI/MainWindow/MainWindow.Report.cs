namespace Aura;

/// <summary>A form that sends a problem to the maintainer by email.</summary>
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

    private bool _isSendingReport;

    /// <summary>Only the tests change it.</summary>
    private HttpMessageHandler _reportServer;

    private float ReportWidth => Math.Min(ClientSize.Width / _uiScale - 2 * PageMargin, 720);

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
            ToPixels(ReportFieldY + 11),
            0,
            ToPixels(ReportFieldHeight - 20),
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
            $"Language {_settings.Language}, theme {_settings.Theme}, scale {_uiScale:P0}".Replace(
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

    private async Task SendReportAsync()
    {
        if (_isSendingReport)
            return;
        if (_reportBox.Text.Trim() == "")
        {
            ShowToast(Translate("Write what happened first."));
            _reportBox.Focus();
            return;
        }
        _isSendingReport = _reportBox.ReadOnly = true;
        Invalidate();
        bool hasArrived;
        try
        {
            hasArrived = await ProblemReport.SendAsync(GetReport(), _reportServer);
        }
        finally
        {
            _isSendingReport = false;
            if (!IsDisposed)
                _reportBox.ReadOnly = false;
        }
        if (IsDisposed)
            return;
        if (hasArrived)
        {
            _reportBox.Clear();
            ShowToast(Translate("Report sent. Thank you."));
        }
        else
            // The text stays, so nobody has to write it again.
            ShowToast(
                new Toast(
                    Translate("The report couldn't be sent"),
                    Translate("Try again later, or copy it."),
                    ActionLabel: Translate("Copy"),
                    Action: CopyReport,
                    IsError: true
                ),
                12
            );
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
        DrawLabel(Translate("What happened?"), _contentLeft, 140, ReportWidth, 26, 16, InkColor, 1);
        DrawField(_reportBox, _contentLeft, ReportFieldY, ReportWidth, ReportFieldHeight);
        float y = ReportFieldY + ReportFieldHeight + 14;
        float x = _contentLeft;
        if (ProblemReport.CanSend || _isTestMode)
        {
            string send = _isSendingReport ? Translate("Sending…") : Translate("Send");
            float width = MeasureText(send, 14, 1) + 40;
            DrawButton(send, x, y, width, () => RunAndReport(SendReportAsync));
            x += width + 10;
        }
        string copy = Translate("Copy");
        DrawButton(copy, x, y, MeasureText(copy, 14, 1) + 40, CopyReport, false);
        DrawHintText(
            Translate("It reaches the author of Aura. Add your email if you want a reply."),
            y + 48
        );
        y += 84;
        DrawLabel(Translate("Aura adds this"), _contentLeft, y, ReportWidth, 24, 14, InkColor, 1);
        y += 25;
        foreach (string line in DescribeAura())
        {
            if (y + lineHeight > _playerTop)
                break;
            DrawLabel(line, _contentLeft, y, _contentWidth, lineHeight, 13, MutedColor);
            y += lineHeight;
        }
    }
}
