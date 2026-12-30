namespace Aura;

/// <summary>The panel with the credits of a song.</summary>
internal sealed partial class CreditsPanel(MainWindow window) : AppScreen(window)
{
    private const float CreditsLabelWidth = 112;
    private const float CreditsHeaderHeight = 146;
    private const float CreditsFooterHeight = 112;
    private const float CreditsRowGap = 9;
    private const int MaxCreditedArtists = 6;
    private const int MaxRememberedCredits = 60;
    internal Dictionary<string, SongCredits> Credits { get; } = [];
    internal Song CreditedSong { get; set; }
    internal bool IsLoadingCredits { get; set; }

    internal readonly record struct CreditRow(string Label, string Text, Action Open = null);

    internal void Open(Song track)
    {
        CreditedSong = track;
        if (Window.OpenOverlay != MainWindow.Overlay.Credits)
            Window.ToggleOverlay(MainWindow.Overlay.Credits);
        if (!Credits.ContainsKey(track.Id) && IsValidId(track.AlbumId) && Spotify.Connected)
            RunAndReport(() => LoadCreditsAsync(track));
        Invalidate();
    }

    /// <summary>The album brings everything in one request.</summary>
    internal async Task LoadCreditsAsync(Song track)
    {
        IsLoadingCredits = true;
        try
        {
            int sessionEpoch = Spotify.SessionEpoch;
            var album = await Spotify.SendAsync("albums/" + track.AlbumId);
            if (IsDisposed || sessionEpoch != Spotify.SessionEpoch)
                return;
            if (Credits.Count >= MaxRememberedCredits)
                Credits.Clear();
            Credits[track.Id] = SongCredits.Parse(album, track);
        }
        finally
        {
            IsLoadingCredits = false;
            if (!IsDisposed)
                Invalidate();
        }
    }

    internal List<CreditRow> GetCreditRows(Song song)
    {
        var credits = Credits.GetValueOrDefault(song.Id);
        List<CreditRow> rows = [];
        if (credits?.Artists.Count > 0)
            foreach (var artist in credits.Artists.Take(MaxCreditedArtists))
                rows.Add(
                    new(
                        rows.Count == 0 ? Translate("Artists") : "",
                        artist.Name,
                        IsValidId(artist.Id) ? () => Window.OpenArtist(artist) : null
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
        int width = (int)(MainWindow.OverlayWidth - 48 - CreditsLabelWidth);
        return Math.Max(20, Canvas.MeasureParagraph(row.Text, width, 14));
    }

    internal float GetHeight()
    {
        float rows = GetCreditRows(CreditedSong).Sum(row => MeasureCreditRow(row) + CreditsRowGap);
        float height = CreditsHeaderHeight + rows + CreditsFooterHeight;
        return Math.Min(height, PlayerTop - 2 * MainWindow.FloatingMargin);
    }

    internal void Draw(float x, float y, float width, float height)
    {
        var song = CreditedSong;
        float left = x + 24;
        float room = width - 48;
        float bottom = y + height - CreditsFooterHeight;
        Canvas.DrawLabel(Translate("Credits"), left, y + 16, 300, 36, 21, InkColor, 1);
        DrawCover(song.Cover, left, y + 68, 52);
        Canvas.DrawLabel(song.Title, left + 68, y + 71, room - 68, 24, 16, InkColor, 1);
        Canvas.DrawLabel(song.Artist, left + 68, y + 95, room - 68, 20, 13, MutedColor);

        float rowY = y + CreditsHeaderHeight;
        foreach (CreditRow row in GetCreditRows(song))
        {
            float rowHeight = MeasureCreditRow(row);
            // A small window leaves out the last rows before covering the button.
            if (rowY + rowHeight > bottom)
                break;
            Canvas.DrawLabel(row.Label, left, rowY, CreditsLabelWidth, 20, 13, MutedColor);
            DrawCreditText(row, left + CreditsLabelWidth, rowY, room - CreditsLabelWidth);
            rowY += rowHeight + CreditsRowGap;
        }

        Canvas.DrawRule(left, bottom + 4, room);
        string link = "https://open.spotify.com/track/" + song.Id.Split(':')[^1];
        string button = Translate("Open in Spotify");
        float buttonWidth = Canvas.MeasureText(button, 14, 1) + 32;
        Widgets.DrawButton(
            button,
            x + width - 24 - buttonWidth,
            bottom + 36,
            buttonWidth,
            () => OpenUrl(link),
            false
        );
        Canvas.DrawParagraph(
            IsLoadingCredits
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
            Canvas.DrawParagraph(row.Text, x, y, width, 14, InkColor);
            return;
        }
        float textWidth = Math.Min(width, Canvas.MeasureText(row.Text, 14, 1));
        bool isHovered = Widgets.AddHitArea(x - 4, y - 4, textWidth + 8, 28, () =>
        {
            Window.CloseOverlay();
            row.Open();
        });
        Canvas.DrawLabel(row.Text, x, y, width, 20, 14, InkColor, 1);
        if (isHovered)
            Canvas.FillGlass(x, y + 19, textWidth, 1, .8f);
    }
}
