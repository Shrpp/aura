namespace Aura;

/// <summary>Global play counts, which need a key of another service.</summary>
internal sealed partial class StreamCountsScreen(MainWindow window) : AppScreen(window)
{
    internal const string Service = "spotontrack";
    internal TextBox KeyBox { get; } =
        new()
        {
            UseSystemPasswordChar = true,
            BorderStyle = BorderStyle.None,
            BackColor = ToColor(FieldColor),
            ForeColor = ToColor(InkColor),
            MaxLength = 1024,
            Visible = false,
        };
    private readonly Dictionary<string, long?> _streamTotals = new();
    internal System.Windows.Forms.Timer Timer { get; } = new() { Interval = 640 };
    private static readonly HttpClient Http = new(
        new HttpClientHandler { AllowAutoRedirect = false }
    )
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 1024 * 1024,
    };
    internal string ApiKey { get; set; } = "";
    private int _observedRowCount;
    private int _observedGeneration = -1;
    private int _streamVersion;
    private bool _isLoadingStreams;
    private CancellationTokenSource _streamRequest;
    internal bool IsEnabled => ApiKey != "";

    internal void Initialize()
    {
        Window.Controls.Add(KeyBox);
        KeyBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Enable();
            }
        };
        Timer.Tick += (s, e) =>
        {
            Timer.Stop();
            if (!_isLoadingStreams)
                RunAndReport(LoadStreamTotalsAsync);
        };
        KeyBox.GotFocus += (s, e) => Invalidate();
        KeyBox.LostFocus += (s, e) => Invalidate();
    }

    internal void Layout()
    {
        KeyBox.Visible =
            Window.Page == Page.StreamCounts
            && Window.OpenOverlay == MainWindow.Overlay.None
            && !Window.IsMiniPlayer
            && !IsEnabled;
        if (Window.Page != Page.StreamCounts || IsEnabled)
            return;
        Window.PlaceField(KeyBox, MainWindow.PageMargin + 14, 278, StreamFieldWidth - 28, 43, 16);
    }

    private float StreamFieldWidth =>
        Math.Min(Window.ClientSize.Width / Canvas.Scale - 2 * MainWindow.PageMargin - 130, 480);

    internal void ClearKeyField()
    {
        KeyBox.Clear();
        KeyBox.ClearUndo();
    }

    internal void Disable()
    {
        Timer.Stop();
        _streamVersion++;
        _observedGeneration = -1;
        _streamRequest?.Cancel();
        ApiKey = "";
        _streamTotals.Clear();
        ClearKeyField();
    }

    private void Enable()
    {
        string key = KeyBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Any(c => c < 33 || c > 126))
        {
            ShowToast(Translate("Check the Spotontrack key."));
            return;
        }
        Disable();
        ApiKey = key;
        if (!IsTestMode)
            ServiceSecret.Save(ServiceSecret.GetFile(Service), key);
        Window.LayoutInputs();
        ShowToast(Translate("Key saved. The totals appear on the artist page."));
    }

    private void ForgetKey()
    {
        Disable();
        if (!IsTestMode)
            ServiceSecret.Delete(ServiceSecret.GetFile(Service));
        Window.LayoutInputs();
    }

    internal void Draw()
    {
        Window.DrawPageTitle(Translate("Play counts"));
        Canvas.DrawParagraph(
            Translate(
                "Shows the global total of each song on the artist page. It needs a Spotontrack API plan, separate from Spotify Premium, and each visible song can use up your quota."
            ),
            ContentLeft,
            140,
            Math.Min(ContentWidth, 680),
            15
        );
        float width = ContentWidth;
        if (IsEnabled)
        {
            string saved = Translate("Key stored and encrypted on this PC");
            Canvas.DrawLabel(saved, ContentLeft, 240, width, 30, 16, InkColor, 1);
            string delete = Translate("Delete key");
            Widgets.DrawButton(delete, ContentLeft, 286, 150, ForgetKey, false);
            return;
        }
        string label = Translate("Spotontrack API key");
        Canvas.DrawLabel(label, ContentLeft, 244, width, 26, 14, MutedColor);
        float field = StreamFieldWidth;
        Window.DrawField(KeyBox, ContentLeft, 278, field, 44);
        Widgets.DrawButton(
            Translate("Save"),
            ContentLeft + field + 10,
            278,
            110,
            Enable,
            height: 44
        );
        Widgets.DrawButton(
            Translate("View documentation"),
            ContentLeft,
            344,
            182,
            () => OpenUrl("https://www.spotontrack.com/api-documentation"),
            false
        );
    }

    internal void Observe()
    {
        if (
            !IsEnabled
            || IsTestMode
            || Window.OpenOverlay != MainWindow.Overlay.None
            || Window.WindowState == FormWindowState.Minimized
        )
            return;
        int rows = Window.Tracks.Count;
        if (rows == 0 || _observedRowCount == rows && Window.PageGeneration == _observedGeneration)
            return;
        _observedRowCount = rows;
        _observedGeneration = Window.PageGeneration;
        Timer.Stop();
        Timer.Start();
    }

    internal static bool IsValidIsrc(string code) =>
        Regex.IsMatch(code, "^[A-Z]{2}[A-Z0-9]{3}[0-9]{7}$");

    internal string GetLabel(Song track) =>
        !IsValidIsrc(track.Isrc) ? "—"
        : !_streamTotals.TryGetValue(track.Isrc, out var total) ? "…"
        : total?.ToString("N0", CurrentCulture) ?? "—";

    internal static long? ParseLatestTotal(JsonNode node)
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
            || !IsEnabled
            || Window.Page != Page.Artist
            || Window.OpenOverlay != MainWindow.Overlay.None
            || _observedGeneration != Window.PageGeneration
        )
            return;
        int version = _streamVersion;
        int requestGeneration = Window.PageGeneration;
        int rows = _observedRowCount;
        bool Active() =>
            !IsDisposed
            && version == _streamVersion
            && Window.Page == Page.Artist
            && requestGeneration == Window.PageGeneration
            && Window.OpenOverlay == MainWindow.Overlay.None
            && !Window.IsMiniPlayer
            && Window.WindowState != FormWindowState.Minimized;
        _isLoadingStreams = true;
        using var cancel = _streamRequest = new CancellationTokenSource();
        try
        {
            var codes = Window
                .Tracks.Take(_observedRowCount)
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
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ApiKey);
                using var result = await Http.SendAsync(request, cancel.Token);
                if (IsDisposed || _streamVersion != version)
                    break;
                if ((int)result.StatusCode == 404)
                    _streamTotals[code] = null;
                else if (!result.IsSuccessStatusCode)
                {
                    Disable();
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
            Disable();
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
                && IsEnabled
                && Window.Page == Page.Artist
                && (requestGeneration != Window.PageGeneration || rows != _observedRowCount)
            )
            {
                Timer.Stop();
                Timer.Start();
            }
        }
    }
}
