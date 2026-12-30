using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>The equalizer inside Settings.</summary>
internal sealed partial class SettingsScreen
{
    private const float EqualizerHeight = 190;
    private const float EqualizerHandle = 14;
    internal string EqualizerFolder { get; set; }
    internal SystemEqualizer.Cable InstalledCable { get; set; }
    internal int DraggedBand { get; set; } = -1;
    internal RectangleF EqualizerArea { get; set; }
    private static (string Name, int[] Gains)[] EqualizerPresets =>
        [
            (Translate("Flat"), new int[10]),
            (Translate("Bass"), [6, 5, 4, 2, 0, 0, 0, 0, 0, 0]),
            (Translate("Vocals"), [-3, -2, -1, 1, 3, 4, 4, 2, 0, -1]),
            (Translate("Treble"), [0, 0, 0, 0, 0, 1, 2, 4, 5, 6]),
            (Translate("Night"), [-6, -4, -2, 0, 1, 2, 2, 1, 0, -2]),
        ];

    /// <summary>The saved gains, or a flat line if the file was edited by hand and is wrong.</summary>
    internal int[] EqualizerGains
    {
        get
        {
            var gains = Settings.EqualizerGains;
            if (gains?.Length != SystemEqualizer.Frequencies.Length)
                return Settings.EqualizerGains = new int[SystemEqualizer.Frequencies.Length];
            for (int i = 0; i < gains.Length; i++)
                gains[i] = Math.Clamp(gains[i], -SystemEqualizer.MaxGain, SystemEqualizer.MaxGain);
            return gains;
        }
    }

    private bool IsEqualizerReady => EqualizerFolder != null && InstalledCable is { IsHeard: true };

    private void FindEqualizer()
    {
        EqualizerFolder = SystemEqualizer.FindFolder();
        InstalledCable = SystemEqualizer.FindCable();
    }

    internal void ApplyEqualizer()
    {
        if (IsTestMode)
            return;
        try
        {
            FindEqualizer();
            if (EqualizerFolder != null && InstalledCable != null)
                SystemEqualizer.Apply(
                    EqualizerFolder,
                    InstalledCable.Id,
                    Settings.UsesEqualizer ? EqualizerGains : null
                );
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or System.Security.SecurityException
            )
        {
            ShowToast(Translate("Windows did not allow changing the equalizer."));
        }
        RouteReceiver();
    }

    /// <summary>
    /// Sends Soloist through the cable. Without someone listening to the cable there would be
    /// silence, so any missing piece keeps the usual speakers.
    /// </summary>
    private void RouteReceiver()
    {
        string device =
            Settings.UsesEqualizer && IsEqualizerReady ? InstalledCable.AudioDevice : null;
        if (Window.Receiver.AudioDevice == device)
            return;
        // Once in the cable, turning the equalizer off only needs flat sound.
        if (Window.Receiver.Running && device == null && IsEqualizerReady)
            return;
        Window.Receiver.AudioDevice = device;
        if (!Window.Receiver.Running)
            return;
        // Soloist only chooses its device when it starts, and that would cut the music.
        if (Window.IsPlaying)
        {
            ShowToast(Translate("You will hear the change when you reopen Aura."));
            return;
        }
        Window.Receiver.Stop();
        Window.SoloistScreen.ReceiverDeviceId = "";
        Window.SoloistScreen.IsReceiverLoggedIn = false;
        Window.ExecuteAndReport(Window.SoloistScreen.StartReceiver);
    }

    private void DrawEqualizerSettings(float x, float width)
    {
        if (!IsEqualizerReady)
            DrawEqualizerSteps(x, width);
        else
            DrawSwitchSetting(
                x,
                width,
                Translate("Use equalizer"),
                Translate("Only changes the music from Aura PC"),
                Settings.UsesEqualizer,
                value =>
                {
                    Settings.UsesEqualizer = value;
                    ApplyEqualizer();
                }
            );
        var gains = EqualizerGains;
        var presets = EqualizerPresets;
        DrawChoiceSetting(
            x,
            width,
            Translate("Preset"),
            presets.Select((preset, i) => (preset.Name, i)).ToArray(),
            Array.FindIndex(presets, preset => preset.Gains.SequenceEqual(gains)),
            index =>
            {
                Settings.EqualizerGains = [.. presets[index].Gains];
                ApplyEqualizer();
            }
        );
        DrawSettingCard(x, width, EqualizerHeight + 96);
        DrawEqualizerBands(x, SettingY + 44, width, IsEqualizerReady && Settings.UsesEqualizer);
        SettingY += EqualizerHeight + 96;
        // Once ready, the instructions stay below for when Windows changes something.
        if (IsEqualizerReady)
            DrawEqualizerSteps(x, width);
    }

    private void DrawEqualizerSteps(float x, float width)
    {
        Canvas.DrawLabel(
            Translate("How to set it up"),
            x,
            SettingY + 14,
            width,
            26,
            18,
            InkColor,
            2
        );
        float introduction = Canvas.DrawParagraph(
            Translate(
                "You only do this once. It changes Aura's music and other programs sound the same."
            ),
            x,
            SettingY + 44,
            width,
            13
        );
        SettingY += 44 + introduction + 18;
        DrawEqualizerStep(
            x,
            width,
            1,
            Translate("Install VB-CABLE"),
            Translate(
                "Download the ZIP and extract everything. Right-click VBCABLE_Setup_x64 and choose Run as administrator. Restart the PC. If Windows goes silent, choose your headphones or speakers as the output again."
            ),
            InstalledCable != null,
            Translate("Download"),
            () => OpenUrl(SystemEqualizer.CableUrl)
        );
        DrawEqualizerStep(
            x,
            width,
            2,
            Translate("Install Equalizer APO"),
            Translate("When it asks for devices, tick only CABLE Input. Restart the PC again."),
            EqualizerFolder != null,
            Translate("Download"),
            () => OpenUrl(SystemEqualizer.DownloadUrl)
        );
        DrawEqualizerStep(
            x,
            width,
            3,
            Translate("Listen to the cable"),
            Translate(
                "Open the sound panel and double-click CABLE Output. On the Listen tab, turn on Listen to this device and press OK."
            ),
            InstalledCable is { IsHeard: true },
            Translate("Open"),
            OpenRecordingDevices
        );
        DrawEqualizerStep(
            x,
            width,
            4,
            Translate("Come back to this page"),
            Translate("Aura detects it by itself. Turn on Use equalizer and choose a profile."),
            IsEqualizerReady
        );
    }

    private void DrawEqualizerStep(
        float x,
        float width,
        int number,
        string title,
        string detail,
        bool isDone,
        string action = "",
        Action run = null
    )
    {
        const float numberWidth = 36;
        // Every step keeps the same column, with or without a button.
        const float buttonColumn = 124;
        Canvas.DrawRule(x, SettingY, width);
        if (isDone)
            Canvas.DrawIcon(Icons.CheckMark, x + 9, SettingY + 25, 15);
        else
            Canvas.DrawLabel(
                number.ToString(),
                x,
                SettingY + 13,
                numberWidth,
                24,
                16,
                MutedColor,
                1
            );
        float textWidth = width - numberWidth - buttonColumn;
        Canvas.DrawLabel(title, x + numberWidth, SettingY + 13, textWidth, 24, 16, InkColor, 1);
        float height = Canvas.DrawParagraph(detail, x + numberWidth, SettingY + 41, textWidth, 13);
        if (action != "")
        {
            float buttonWidth = Canvas.MeasureText(action, 14, 1) + 32;
            Widgets.DrawButton(
                action,
                x + width - buttonWidth,
                SettingY + 14,
                buttonWidth,
                run,
                !isDone,
                36
            );
        }
        SettingY += 41 + height + 18;
    }

    private void DrawEqualizerBands(float x, float top, float width, bool isOn)
    {
        const float scaleWidth = 44;
        var gains = EqualizerGains;
        float middle = top + EqualizerHeight / 2;
        float left = x + scaleWidth;
        float step = (width - scaleWidth) / gains.Length;

        foreach (int gain in new[] { SystemEqualizer.MaxGain, 0, -SystemEqualizer.MaxGain })
        {
            float lineY = middle - gain * EqualizerHeight / 2 / SystemEqualizer.MaxGain;
            Canvas.DrawLabel(FormatGain(gain), x, lineY - 12, scaleWidth - 8, 24, 12, MutedColor);
            Canvas.DrawRule(left, lineY, width - scaleWidth, gain == 0 ? .2f : .08f);
        }

        var points = new PointF[gains.Length];
        for (int i = 0; i < gains.Length; i++)
            points[i] = new(
                left + (i + .5f) * step,
                middle - gains[i] * EqualizerHeight / 2 / SystemEqualizer.MaxGain
            );
        var area = new RectangleF(left, top, width - scaleWidth, EqualizerHeight);
        using (var halo = CreateHaloBrush(area))
        using (var muted = new SolidBrush(ToColor(Shade(0x6a6a6a))))
        using (
            var pen = new Pen(isOn ? halo : muted, 3)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            }
        )
            Canvas.Graphics.DrawCurve(pen, points, .4f);

        for (int i = 0; i < gains.Length; i++)
        {
            int band = i;
            bool isHovered = Widgets.AddHitArea(
                points[i].X - step / 2,
                top - 14,
                step,
                EqualizerHeight + 28,
                () => StartBandDrag(band)
            );
            float hover =
                DraggedBand == i ? 1 : Widgets.GetHoverAmount(isHovered && DraggedBand < 0);
            float size = EqualizerHandle + 4 * hover;
            Canvas.FillRoundedRect(
                points[i].X - size / 2,
                points[i].Y - size / 2,
                size,
                size,
                isOn || hover > 0 ? InkColor : Shade(0xa0a0a0),
                size / 2
            );
            int frequency = SystemEqualizer.Frequencies[i];
            string name = frequency < 1000 ? frequency.ToString() : frequency / 1000 + "k";
            // The number replaces the frequency while the band is being changed.
            string text = hover > 0 ? FormatGain(gains[i]) : name;
            int color = BlendRgb(MutedColor, InkColor, hover);
            Canvas.DrawLabel(
                text,
                points[i].X - step / 2,
                top + EqualizerHeight + 18,
                step,
                24,
                13,
                color,
                hover > 0 ? 1 : 0,
                1
            );
        }
        EqualizerArea = area;
    }

    private static string FormatGain(int gain) =>
        gain.ToString("+0;−0;0", CultureInfo.InvariantCulture) + " dB";

    private void StartBandDrag(int band)
    {
        if (Widgets.FocusedArea >= 0)
        {
            // With the keyboard, each press raises the band and the highest goes back to the lowest.
            int gain = EqualizerGains[band];
            EqualizerGains[band] =
                gain == SystemEqualizer.MaxGain ? -SystemEqualizer.MaxGain : gain + 1;
            SaveEqualizer();
            return;
        }
        DraggedBand = band;
        Window.Capture = true;
        DragBand(Widgets.Pointer.Y);
    }

    internal void DragBand(float y)
    {
        float middle = EqualizerArea.Y + EqualizerArea.Height / 2;
        float gain = (middle - y) / (EqualizerArea.Height / 2) * SystemEqualizer.MaxGain;
        EqualizerGains[DraggedBand] = Math.Clamp(
            (int)MathF.Round(gain),
            -SystemEqualizer.MaxGain,
            SystemEqualizer.MaxGain
        );
        Invalidate();
    }

    internal void FinishBandDrag()
    {
        if (DraggedBand < 0)
            return;
        DraggedBand = -1;
        Window.Capture = false;
        SaveEqualizer();
    }

    private void SaveEqualizer() => Window.ChangeSetting(ApplyEqualizer);

    /// <summary>Opens the recording tab of the classic sound panel.</summary>
    private static void OpenRecordingDevices() =>
        Process.Start(
            new ProcessStartInfo("control.exe", "mmsys.cpl,,1") { UseShellExecute = true }
        );
}
