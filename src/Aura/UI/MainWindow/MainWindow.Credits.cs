namespace Aura;

/// <summary>The panel with the credits of a song.</summary>
internal sealed partial class MainWindow
{
    private const float CreditsLabelWidth = 112;
    private const float CreditsHeaderHeight = 146;
    private const float CreditsFooterHeight = 112;
    private const float CreditsRowGap = 9;
    private const int MaxCreditedArtists = 6;
    private const int MaxRememberedCredits = 60;

    private readonly Dictionary<string, SongCredits> _credits = [];
    private Song _creditedSong;
    private bool _isLoadingCredits;

    private readonly record struct CreditRow(string Label, string Text, Action Open = null);

    private void OpenCredits(Song track)
    {
        _creditedSong = track;
        if (_overlay != Overlay.Credits)
            ToggleOverlay(Overlay.Credits);
        if (!_credits.ContainsKey(track.Id) && IsValidId(track.AlbumId) && _spotify.Connected)
            RunAndReport(() => LoadCreditsAsync(track));
        Invalidate();
    }

    /// <summary>The album brings everything in one request.</summary>
    private async Task LoadCreditsAsync(Song track)
    {
        _isLoadingCredits = true;
        try
        {
            int sessionEpoch = _spotify.SessionEpoch;
            var album = await _spotify.SendAsync("albums/" + track.AlbumId);
            if (IsDisposed || sessionEpoch != _spotify.SessionEpoch)
                return;
            if (_credits.Count >= MaxRememberedCredits)
                _credits.Clear();
            _credits[track.Id] = SongCredits.Parse(album, track);
        }
        finally
        {
            _isLoadingCredits = false;
            if (!IsDisposed)
                Invalidate();
        }
    }

    private List<CreditRow> GetCreditRows(Song song)
    {
        var credits = _credits.GetValueOrDefault(song.Id);
        List<CreditRow> rows = [];
        if (credits?.Artists.Count > 0)
            foreach (var artist in credits.Artists.Take(MaxCreditedArtists))
                rows.Add(
                    new(
                        rows.Count == 0 ? Translate("Artists") : "",
                        artist.Name,
                        IsValidId(artist.Id) ? () => OpenArtist(artist) : null
                    )
                );
        else
            rows.Add(new(Translate("Artists"), song.Artist));
        if (song.Album != "")
            rows.Add(
                new(
                    Translate("Album"),
                    song.Album,
                    IsValidId(song.AlbumId)
                        ? () =>
                            Navigate(
                                Page.Album,
                                new(song.AlbumId, song.Album, song.Cover, song.Artist)
                            )
                        : null
                )
            );
        string released =
            credits == null
                ? song.Year > 0
                    ? song.Year.ToString()
                    : ""
                : SongCredits.FormatDate(credits.Released, CurrentCulture);
        (string Label, string Text)[] details =
        [
            (Translate("Released"), released),
            (Translate("Label"), credits?.Label ?? ""),
            (Translate("Copyright ©"), credits?.Copyright ?? ""),
            (Translate("Recording ℗"), credits?.Recording ?? ""),
            ("ISRC", song.Isrc),
        ];
        rows.AddRange(
            details.Where(row => row.Text != "").Select(row => new CreditRow(row.Label, row.Text))
        );
        return rows;
    }

    private float MeasureCreditRow(CreditRow row)
    {
        int width = (int)(OverlayWidth - 48 - CreditsLabelWidth);
        return Math.Max(20, _canvas.MeasureParagraph(row.Text, width, 14));
    }

    private float GetCreditsHeight()
    {
        float rows = GetCreditRows(_creditedSong).Sum(row => MeasureCreditRow(row) + CreditsRowGap);
        float height = CreditsHeaderHeight + rows + CreditsFooterHeight;
        return Math.Min(height, _playerTop - 2 * FloatingMargin);
    }

    private void DrawCreditsOverlay(float x, float y, float width, float height)
    {
        var song = _creditedSong;
        float left = x + 24;
        float room = width - 48;
        float bottom = y + height - CreditsFooterHeight;
        _canvas.DrawLabel(Translate("Credits"), left, y + 16, 300, 36, 21, InkColor, 1);
        DrawCover(song.Cover, left, y + 68, 52);
        _canvas.DrawLabel(song.Title, left + 68, y + 71, room - 68, 24, 16, InkColor, 1);
        _canvas.DrawLabel(song.Artist, left + 68, y + 95, room - 68, 20, 13, MutedColor);

        float rowY = y + CreditsHeaderHeight;
        foreach (var row in GetCreditRows(song))
        {
            float rowHeight = MeasureCreditRow(row);
            // A small window leaves out the last rows before covering the button.
            if (rowY + rowHeight > bottom)
                break;
            _canvas.DrawLabel(row.Label, left, rowY, CreditsLabelWidth, 20, 13, MutedColor);
            DrawCreditText(row, left + CreditsLabelWidth, rowY, room - CreditsLabelWidth);
            rowY += rowHeight + CreditsRowGap;
        }

        _canvas.DrawRule(left, bottom + 4, room);
        string link = "https://open.spotify.com/track/" + song.Id.Split(':')[^1];
        string button = Translate("Open in Spotify");
        float buttonWidth = _canvas.MeasureText(button, 14, 1) + 32;
        _widgets.DrawButton(
            button,
            x + width - 24 - buttonWidth,
            bottom + 36,
            buttonWidth,
            () => OpenUrl(link),
            false
        );
        _canvas.DrawParagraph(
            _isLoadingCredits
                ? Translate("Asking Spotify…")
                : Translate(
                    "Writers and producers are only shown in Spotify, which does not share them with other apps."
                ),
            left,
            bottom + 22,
            room - buttonWidth - 24,
            13
        );
    }

    private void DrawCreditText(CreditRow row, float x, float y, float width)
    {
        if (row.Open == null)
        {
            _canvas.DrawParagraph(row.Text, x, y, width, 14, InkColor);
            return;
        }
        float textWidth = Math.Min(width, _canvas.MeasureText(row.Text, 14, 1));
        bool isHovered = _widgets.AddHitArea(x - 4, y - 4, textWidth + 8, 28, () =>
        {
            CloseOverlay();
            row.Open();
        });
        _canvas.DrawLabel(row.Text, x, y, width, 20, 14, InkColor, 1);
        if (isHovered)
            _canvas.FillGlass(x, y + 19, textWidth, 1, .8f);
    }
}
