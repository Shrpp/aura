namespace Aura;

internal sealed partial class MainWindow
{
    private readonly TextBox _streamKeyBox = new()
    {
        UseSystemPasswordChar = true,
        BorderStyle = BorderStyle.None,
        BackColor = ToColor(FieldColor),
        ForeColor = ToColor(InkColor),
        MaxLength = 1024,
        Visible = false,
    };
    private readonly Dictionary<string, long?> _streamTotals = new();
    private readonly System.Windows.Forms.Timer _streamTimer = new() { Interval = 640 };
    private static readonly HttpClient StreamCountsHttp = new(
        new HttpClientHandler { AllowAutoRedirect = false }
    )
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 1024 * 1024,
    };
    private string _streamApiKey = "";
    private int _observedRowCount;
    private int _observedGeneration = -1;
    private int _streamVersion;
    private bool _isLoadingStreams;
    private CancellationTokenSource _streamRequest;

    private bool StreamCountsEnabled => _streamApiKey != "";

    private void InitializeStreamCounts()
    {
        Controls.Add(_streamKeyBox);
        _streamKeyBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                EnableStreamCounts();
            }
        };
        _streamTimer.Tick += (s, e) =>
        {
            _streamTimer.Stop();
            if (!_isLoadingStreams)
                RunAndReport(LoadStreamTotalsAsync);
        };
        _streamKeyBox.GotFocus += (s, e) => Invalidate();
        _streamKeyBox.LostFocus += (s, e) => Invalidate();
    }

    private void LayoutStreamKey()
    {
        _streamKeyBox.Visible =
            _page == Page.StreamCounts
            && _overlay == Overlay.None
            && !_isMiniPlayer
            && !StreamCountsEnabled;
        if (_page != Page.StreamCounts || StreamCountsEnabled)
            return;
        PlaceField(_streamKeyBox, PageMargin + 14, 278, StreamFieldWidth - 28, 43, 16);
    }

    private float StreamFieldWidth =>
        Math.Min(ClientSize.Width / _canvas.Scale - 2 * PageMargin - 130, 480);

    private void ClearStreamKeyField()
    {
        _streamKeyBox.Clear();
        _streamKeyBox.ClearUndo();
    }

    private void DisableStreamCounts()
    {
        _streamTimer.Stop();
        _streamVersion++;
        _observedGeneration = -1;
        _streamRequest?.Cancel();
        _streamApiKey = "";
        _streamTotals.Clear();
        ClearStreamKeyField();
    }

    private void EnableStreamCounts()
    {
        string key = _streamKeyBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Any(c => c < 33 || c > 126))
        {
            ShowToast(Translate("Check the Spotontrack key."));
            return;
        }
        DisableStreamCounts();
        _streamApiKey = key;
        if (!_isTestMode)
            ServiceSecret.Save(ServiceSecret.GetFile(StreamCountsService), key);
        LayoutInputs();
        ShowToast(Translate("Key saved. The totals appear on the artist page."));
    }

    private void ForgetStreamKey()
    {
        DisableStreamCounts();
        if (!_isTestMode)
            ServiceSecret.Delete(ServiceSecret.GetFile(StreamCountsService));
        LayoutInputs();
    }

    private void DrawStreamCountsPage()
    {
        DrawPageTitle(Translate("Play counts"));
        _canvas.DrawParagraph(
            Translate(
                "Shows the global total of each song on the artist page. It needs a Spotontrack API plan, separate from Spotify Premium, and each visible song can use up your quota."
            ),
            _contentLeft,
            140,
            Math.Min(_contentWidth, 680),
            15
        );
        float width = _contentWidth;
        if (StreamCountsEnabled)
        {
            string saved = Translate("Key stored and encrypted on this PC");
            _canvas.DrawLabel(saved, _contentLeft, 240, width, 30, 16, InkColor, 1);
            string delete = Translate("Delete key");
            _widgets.DrawButton(delete, _contentLeft, 286, 150, ForgetStreamKey, false);
            return;
        }
        string label = Translate("Spotontrack API key");
        _canvas.DrawLabel(label, _contentLeft, 244, width, 26, 14, MutedColor);
        float field = StreamFieldWidth;
        DrawField(_streamKeyBox, _contentLeft, 278, field, 44);
        _widgets.DrawButton(
            Translate("Save"),
            _contentLeft + field + 10,
            278,
            110,
            EnableStreamCounts,
            height: 44
        );
        _widgets.DrawButton(
            Translate("View documentation"),
            _contentLeft,
            344,
            182,
            () => OpenUrl("https://www.spotontrack.com/api-documentation"),
            false
        );
    }

    private void ObserveStreamTotals()
    {
        if (
            !StreamCountsEnabled
            || _isTestMode
            || _overlay != Overlay.None
            || WindowState == FormWindowState.Minimized
        )
            return;
        int rows = _tracks.Count;
        if (rows == 0 || _observedRowCount == rows && _pageGeneration == _observedGeneration)
            return;
        _observedRowCount = rows;
        _observedGeneration = _pageGeneration;
        _streamTimer.Stop();
        _streamTimer.Start();
    }

    private static bool IsValidIsrc(string code) =>
        Regex.IsMatch(code, "^[A-Z]{2}[A-Z0-9]{3}[0-9]{7}$");

    private string GetStreamLabel(Song track) =>
        !IsValidIsrc(track.Isrc) ? "—"
        : !_streamTotals.TryGetValue(track.Isrc, out var total) ? "…"
        : total?.ToString("N0", CurrentCulture) ?? "—";

    private static long? ParseLatestTotal(JsonNode node)
    {
        if (node is not JsonArray data)
            return null;
        string latest = "";
        long? result = null;
        foreach (var row in data)
        {
            string date = GetText(row, "date");
            if (
                string.CompareOrdinal(date, latest) <= 0
                || !DateOnly.TryParseExact(
                    date,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out _
                )
            )
                continue;
            if (!long.TryParse(GetText(row, "total"), out long value) || value < 0)
                continue;
            latest = date;
            result = value;
        }
        return result;
    }

    private async Task LoadStreamTotalsAsync()
    {
        if (
            _isLoadingStreams
            || !StreamCountsEnabled
            || _page != Page.Artist
            || _overlay != Overlay.None
            || _observedGeneration != _pageGeneration
        )
            return;
        int version = _streamVersion;
        int requestGeneration = _pageGeneration;
        int rows = _observedRowCount;
        bool Active() =>
            !IsDisposed
            && version == _streamVersion
            && _page == Page.Artist
            && requestGeneration == _pageGeneration
            && _overlay == Overlay.None
            && !_isMiniPlayer
            && WindowState != FormWindowState.Minimized;
        _isLoadingStreams = true;
        using var cancel = _streamRequest = new CancellationTokenSource();
        try
        {
            var codes = _tracks
                .Take(_observedRowCount)
                .Select(track => track.Isrc)
                .Where(IsValidIsrc)
                .Distinct()
                .ToArray();
            foreach (var code in codes)
            {
                if (!Active())
                {
                    _observedGeneration = -1;
                    break;
                }
                if (_streamTotals.ContainsKey(code))
                    continue;
                using var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    "https://www.spotontrack.com/api/v1/tracks/" + code + "/spotify/streams"
                );
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _streamApiKey);
                using var result = await StreamCountsHttp.SendAsync(request, cancel.Token);
                if (IsDisposed || _streamVersion != version)
                    break;
                if ((int)result.StatusCode == 404)
                    _streamTotals[code] = null;
                else if (!result.IsSuccessStatusCode)
                {
                    DisableStreamCounts();
                    ShowToast(
                        Translate(
                            "Spotontrack isn't available. Check the key or quota in Settings."
                        )
                    );
                    break;
                }
                else
                    _streamTotals[code] = ParseLatestTotal(
                        JsonNode.Parse(await result.Content.ReadAsStringAsync(cancel.Token))
                    );
                if (Active())
                    Invalidate();
            }
        }
        catch (Exception) when (!IsDisposed && _streamVersion == version)
        {
            DisableStreamCounts();
            ShowToast(
                Translate("Couldn't reach Spotontrack. Aura will try again next time it opens.")
            );
        }
        catch (OperationCanceledException) { }
        finally
        {
            _isLoadingStreams = false;
            _streamRequest = null;
            if (
                !IsDisposed
                && StreamCountsEnabled
                && _page == Page.Artist
                && (requestGeneration != _pageGeneration || rows != _observedRowCount)
            )
            {
                _streamTimer.Stop();
                _streamTimer.Start();
            }
        }
    }
}
