using System.Drawing.Drawing2D;

namespace Aura;

/// <summary>The equalizer inside Settings.</summary>
internal sealed partial class MainWindow
{
    private const float EqualizerHeight = 190;
    private const float EqualizerHandle = 14;

    private string _equalizerFolder;
    private SystemEqualizer.Cable _cable;
    private int _draggedBand = -1;

    private static (string Name, int[] Gains)[] EqualizerPresets =>
        [
            (Translate("Flat"), new int[10]),
            (Translate("Bass"), [6, 5, 4, 2, 0, 0, 0, 0, 0, 0]),
            (Translate("Vocals"), [-3, -2, -1, 1, 3, 4, 4, 2, 0, -1]),
            (Translate("Treble"), [0, 0, 0, 0, 0, 1, 2, 4, 5, 6]),
            (Translate("Night"), [-6, -4, -2, 0, 1, 2, 2, 1, 0, -2]),
        ];

    /// <summary>The saved gains, or a flat line if the file was edited by hand and is wrong.</summary>
    private int[] EqualizerGains
    {
        get
        {
            var gains = _settings.EqualizerGains;
            if (gains?.Length != SystemEqualizer.Frequencies.Length)
                return _settings.EqualizerGains = new int[SystemEqualizer.Frequencies.Length];
            for (int i = 0; i < gains.Length; i++)
                gains[i] = Math.Clamp(gains[i], -SystemEqualizer.MaxGain, SystemEqualizer.MaxGain);
            return gains;
        }
    }

    private bool IsEqualizerReady => _equalizerFolder != null && _cable is { IsHeard: true };

    private void FindEqualizer()
    {
        _equalizerFolder = SystemEqualizer.FindFolder();
        _cable = SystemEqualizer.FindCable();
    }

    private void ApplyEqualizer()
    {
        if (_isTestMode)
            return;
        try
        {
            FindEqualizer();
            if (_equalizerFolder != null && _cable != null)
                SystemEqualizer.Apply(
                    _equalizerFolder,
                    _cable.Id,
                    _settings.UsesEqualizer ? EqualizerGains : null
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
        string device = _settings.UsesEqualizer && IsEqualizerReady ? _cable.AudioDevice : null;
        if (_receiver.AudioDevice == device)
            return;
        // Once in the cable, turning the equalizer off only needs flat sound.
        if (_receiver.Running && device == null && IsEqualizerReady)
            return;
        _receiver.AudioDevice = device;
        if (!_receiver.Running)
            return;
        // Soloist only chooses its device when it starts, and that would cut the music.
        if (_isPlaying)
        {
            ShowToast(Translate("You will hear the change when you reopen Aura."));
            return;
        }
        _receiver.Stop();
        _receiverDeviceId = "";
        _isReceiverLoggedIn = false;
        ExecuteAndReport(StartReceiver);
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
                _settings.UsesEqualizer,
                value =>
                {
                    _settings.UsesEqualizer = value;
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
                _settings.EqualizerGains = [.. presets[index].Gains];
                ApplyEqualizer();
            }
        );
        DrawSettingCard(x, width, EqualizerHeight + 96);
        DrawEqualizerBands(x, _settingY + 44, width, IsEqualizerReady && _settings.UsesEqualizer);
        _settingY += EqualizerHeight + 96;
        // Once ready, the instructions stay below for when Windows changes something.
        if (IsEqualizerReady)
            DrawEqualizerSteps(x, width);
    }

    private void DrawEqualizerSteps(float x, float width)
    {
        _canvas.DrawLabel(
            Translate("How to set it up"),
            x,
            _settingY + 14,
            width,
            26,
            18,
            InkColor,
            2
        );
        float introduction = _canvas.DrawParagraph(
            Translate(
                "You only do this once. It changes Aura's music and other programs sound the same."
            ),
            x,
            _settingY + 44,
            width,
            13
        );
        _settingY += 44 + introduction + 18;
        DrawEqualizerStep(
            x,
            width,
            1,
            Translate("Install VB-CABLE"),
            Translate(
                "Download the ZIP and extract everything. Right-click VBCABLE_Setup_x64 and choose Run as administrator. Restart the PC. If Windows goes silent, choose your headphones or speakers as the output again."
            ),
            _cable != null,
            Translate("Download"),
            () => OpenUrl(SystemEqualizer.CableUrl)
        );
        DrawEqualizerStep(
            x,
            width,
            2,
            Translate("Install Equalizer APO"),
            Translate("When it asks for devices, tick only CABLE Input. Restart the PC again."),
            _equalizerFolder != null,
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
            _cable is { IsHeard: true },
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
        _canvas.DrawRule(x, _settingY, width);
        if (isDone)
            _canvas.DrawIcon(Icons.CheckMark, x + 9, _settingY + 25, 15);
        else
            _canvas.DrawLabel(
                number.ToString(),
                x,
                _settingY + 13,
                numberWidth,
                24,
                16,
                MutedColor,
                1
            );
        float textWidth = width - numberWidth - buttonColumn;
        _canvas.DrawLabel(title, x + numberWidth, _settingY + 13, textWidth, 24, 16, InkColor, 1);
        float height = _canvas.DrawParagraph(
            detail,
            x + numberWidth,
            _settingY + 41,
            textWidth,
            13
        );
        if (action != "")
        {
            float buttonWidth = _canvas.MeasureText(action, 14, 1) + 32;
            _widgets.DrawButton(
                action,
                x + width - buttonWidth,
                _settingY + 14,
                buttonWidth,
                run,
                !isDone,
                36
            );
        }
        _settingY += 41 + height + 18;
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
            _canvas.DrawLabel(FormatGain(gain), x, lineY - 12, scaleWidth - 8, 24, 12, MutedColor);
            _canvas.DrawRule(left, lineY, width - scaleWidth, gain == 0 ? .2f : .08f);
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
            _canvas.Graphics.DrawCurve(pen, points, .4f);

        for (int i = 0; i < gains.Length; i++)
        {
            int band = i;
            bool isHovered = _widgets.AddHitArea(
                points[i].X - step / 2,
                top - 14,
                step,
                EqualizerHeight + 28,
                () => StartBandDrag(band)
            );
            float hover =
                _draggedBand == i ? 1 : _widgets.GetHoverAmount(isHovered && _draggedBand < 0);
            float size = EqualizerHandle + 4 * hover;
            _canvas.FillRoundedRect(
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
            _canvas.DrawLabel(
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
        _equalizerArea = area;
    }

    private RectangleF _equalizerArea;

    private static string FormatGain(int gain) =>
        gain.ToString("+0;−0;0", CultureInfo.InvariantCulture) + " dB";

    private void StartBandDrag(int band)
    {
        if (_widgets.FocusedArea >= 0)
        {
            // With the keyboard, each press raises the band and the highest goes back to the lowest.
            int gain = EqualizerGains[band];
            EqualizerGains[band] =
                gain == SystemEqualizer.MaxGain ? -SystemEqualizer.MaxGain : gain + 1;
            SaveEqualizer();
            return;
        }
        _draggedBand = band;
        Capture = true;
        DragBand(_widgets.Pointer.Y);
    }

    private void DragBand(float y)
    {
        float middle = _equalizerArea.Y + _equalizerArea.Height / 2;
        float gain = (middle - y) / (_equalizerArea.Height / 2) * SystemEqualizer.MaxGain;
        EqualizerGains[_draggedBand] = Math.Clamp(
            (int)MathF.Round(gain),
            -SystemEqualizer.MaxGain,
            SystemEqualizer.MaxGain
        );
        Invalidate();
    }

    private void FinishBandDrag()
    {
        if (_draggedBand < 0)
            return;
        _draggedBand = -1;
        Capture = false;
        SaveEqualizer();
    }

    private void SaveEqualizer() => ChangeSetting(ApplyEqualizer);

    /// <summary>Opens the recording tab of the classic sound panel.</summary>
    private static void OpenRecordingDevices() =>
        Process.Start(
            new ProcessStartInfo("control.exe", "mmsys.cpl,,1") { UseShellExecute = true }
        );

    /// <summary>The steps are done in other windows, so look again when the user returns.</summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (_isTestMode || _page != Page.Settings || _settingsSection != SettingsSection.Equalizer)
            return;
        ApplyEqualizer();
        Invalidate();
    }
}
