namespace Aura;

/// <summary>How the music sounds and stops, and the timing of the lyrics.</summary>
internal sealed partial class SettingsScreen
{
    private const int MaxFadeSeconds = 8;
    private const int LyricsOffsetStepMs = 100;
    private const int MaxLyricsOffsetMs = 3000;

    /// <summary>Stops of the sleep timer. The first one turns it off.</summary>
    private static readonly int[] SleepStops = [0, 5, 10, 15, 20, 30, 45, 60, 90, 120];

    /// <summary>Where the bar of the sleep timer is while it moves, before it starts to count.</summary>
    private int? _sleepPreview;

    private void DrawPlaybackSettings()
    {
        DrawGroup(
            Translate("Where it sounds"),
            CreateActionRow(
                Translate("Output"),
                Translate("Where the music plays"),
                Window.DevicesScreen.OutputLabel,
                () => Navigate(Page.Devices)
            ),
            CreateActionRow(
                Translate("Audio on this PC"),
                Output.ReceiverRunning
                    ? Translate("Soloist is running")
                    : Translate("Soloist is stopped"),
                Translate("Set up"),
                Window.SoloistScreen.Open
            )
        );
        DrawGroup(
            Translate("Between songs"),
            CreateFadeRow(),
            Reveal(
                "albums",
                Settings.FadeSeconds > 0,
                CreateSwitchRow(
                    Translate("Fade in albums too"),
                    Translate("Turn it off to hear continuous albums without gaps"),
                    Settings.FadesAlbums,
                    value => Settings.FadesAlbums = value
                )
            ),
            CreateSwitchRow(
                Translate("Continue with recommendations"),
                Translate("After a song from Search or an artist, on Aura PC"),
                Settings.ContinuesWithRecommendations,
                value => Settings.ContinuesWithRecommendations = value
            )
        );
        DrawGroup(
            Translate("Headphones"),
            CreateSwitchRow(
                Translate("Pause without headphones"),
                Translate("When they are unplugged or turn off, on Aura PC"),
                Settings.PausesOnUnplug,
                value => Settings.PausesOnUnplug = value
            ),
            Reveal(
                "return",
                Settings.PausesOnUnplug,
                CreateSwitchRow(
                    Translate("Continue when they return"),
                    Translate("Only what Aura paused, in the next 30 minutes"),
                    Settings.ResumesOnReconnect,
                    value => Settings.ResumesOnReconnect = value
                )
            )
        );
        DrawGroup(Translate("Sleep timer"), CreateSleepRow(), CreateSleepAfterSongRow());
    }

    private Row CreateFadeRow()
    {
        int seconds = Math.Clamp(Settings.FadeSeconds, 0, MaxFadeSeconds);
        return CreateSliderRow(
            Translate("Fade between songs"),
            Translate("One song goes down before the next one comes up"),
            new(
                seconds == 0 ? Translate("Off") : seconds + " s",
                MaxFadeSeconds,
                seconds,
                value => Settings.FadeSeconds = value,
                value => Window.ChangeSetting(() => Settings.FadeSeconds = value)
            ),
            64,
            DrawFadePicture
        );
    }

    /// <summary>The sound of two songs in a row, as high as the volume of each moment.</summary>
    private void DrawFadePicture(RectangleF area)
    {
        const float step = 6;
        const float barWidth = 3;
        // The picture lasts for 16 seconds before the change and 16 after it.
        float fade = Widgets.GlideTo("fade", Settings.FadeSeconds) / 16 * area.Width / 2;
        float change = area.X + area.Width / 2;
        float middle = area.Y + area.Height / 2;
        using var halo = CreateHaloBrush(area);
        using var next = new SolidBrush(GetClearInk(.55f));
        for (int i = 0; i * step < area.Width; i++)
        {
            float x = area.X + i * step;
            float distance = Math.Abs(x + barWidth / 2 - change);
            float volume = fade < 1 ? 1 : Math.Clamp(distance / fade, 0, 1);
            float wave =
                .35f + .3f * MathF.Abs(MathF.Sin(i * .9f)) + .35f * MathF.Abs(MathF.Sin(i * .37f));
            float height = Math.Max(barWidth, area.Height * wave * volume);
            using var bar = CreateRoundedRect(
                x,
                middle - height / 2,
                barWidth,
                height,
                barWidth / 2
            );
            Canvas.Graphics.FillPath(x < change ? halo : next, bar);
        }
    }

    private Row CreateSleepRow()
    {
        int minutes = _sleepPreview ?? Math.Max(0, Player.SleepMinutes);
        int selected = Math.Max(0, Array.IndexOf(SleepStops, minutes));
        long remainingMs = _sleepPreview == null ? Player.SleepAt - NowMs : minutes * 60000L;
        string value = minutes == 0 ? Translate("Off") : minutes + " min";
        string detail =
            minutes == 0
                ? Translate("Pauses the music when you fall asleep")
                : string.Format(
                    Translate("The music stops at {0}"),
                    DateTime.Now.AddMilliseconds(remainingMs).ToString("t", CurrentCulture)
                );
        return CreateSliderRow(
            Translate("Turn music off after"),
            detail,
            new(
                value,
                SleepStops.Length - 1,
                selected,
                stop => _sleepPreview = SleepStops[stop],
                stop =>
                {
                    _sleepPreview = null;
                    Player.SetSleepTimer(SleepStops[stop]);
                }
            )
        );
    }

    private Row CreateSleepAfterSongRow()
    {
        bool isOn = Player.SleepMinutes == Player.SleepAfterTrack;
        return CreateSwitchRow(
            Translate("When this song ends"),
            Translate("Only this time, without counting minutes"),
            isOn,
            value => Player.SetSleepTimer(value ? Player.SleepAfterTrack : 0)
        );
    }

    private void DrawLyricsSettings()
    {
        DrawGroup(Translate("Timing"), CreateLyricsTimingRow());
        DrawGroup(
            Translate("Which ones and where"),
            CreateSwitchRow(
                Translate("Accept other editions"),
                Translate("Uses the lyrics of another edition of the same length"),
                Settings.AcceptsOtherLyricVersions,
                value => Settings.AcceptsOtherLyricVersions = value
            ),
            CreateSwitchRow(
                Translate("Lyrics in the mini player"),
                Translate("Shows the line that is sung until the pointer comes in"),
                Settings.ShowsMiniLyrics,
                value => Settings.ShowsMiniLyrics = value
            )
        );
    }

    /// <summary>The bar for large changes, and a button on each side for a tenth of a second.</summary>
    private Row CreateLyricsTimingRow()
    {
        const int stops = 2 * MaxLyricsOffsetMs / LyricsOffsetStepMs;
        const float buttonSize = 38;
        int ToOffset(int stop) => stop * LyricsOffsetStepMs - MaxLyricsOffsetMs;
        return CreateSliderRow(
            Translate("Timing adjustment"),
            Translate("If the lyrics arrive late, move it to the left. If early, to the right."),
            new(
                GetLyricsOffsetText(),
                stops,
                (Settings.LyricsOffsetMs + MaxLyricsOffsetMs) / LyricsOffsetStepMs,
                stop => Settings.LyricsOffsetMs = ToOffset(stop),
                stop => Window.ChangeSetting(() => Settings.LyricsOffsetMs = ToOffset(stop)),
                .5f
            ),
            ends: buttonSize + 12,
            drawEnds: middle =>
            {
                Widgets.DrawButton(
                    "−",
                    _left,
                    middle - 17,
                    buttonSize,
                    () => ShiftLyrics(-LyricsOffsetStepMs),
                    false,
                    34
                );
                Widgets.DrawButton(
                    "+",
                    _left + _width - buttonSize,
                    middle - 17,
                    buttonSize,
                    () => ShiftLyrics(LyricsOffsetStepMs),
                    false,
                    34
                );
            }
        );
    }

    /// <summary>
    /// Says it in words, because a sign alone does not tell which way the lyrics move.
    /// </summary>
    internal string GetLyricsOffsetText()
    {
        int offset = Settings.LyricsOffsetMs;
        if (offset == 0)
            return Translate("On time");
        string seconds = (Math.Abs(offset) / 1000f).ToString("0.0", CurrentCulture);
        return string.Format(
            offset > 0 ? Translate("{0} s later") : Translate("{0} s earlier"),
            seconds
        );
    }

    internal void ShiftLyrics(int change)
    {
        int offset = Settings.LyricsOffsetMs + change;
        Window.ChangeSetting(() =>
            Settings.LyricsOffsetMs = Math.Clamp(offset, -MaxLyricsOffsetMs, MaxLyricsOffsetMs)
        );
    }
}
