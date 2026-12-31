namespace Aura;

/// <summary>
/// The moving picture beside each step. It shows what the user will see in the browser or in
/// Spotify, one scene for each row of the step.
/// </summary>
internal sealed partial class GuideScreen
{
    // The pictures are drawn on a sheet of this size and then made to fit.
    private const float SheetWidth = 360;
    private const float SheetHeight = 250;
    private const int SceneMs = 3600;

    /// <summary>What the pages of Spotify look like. They only exist in English.</summary>
    private const string CreateAppName = "Create app";
    private const string RedirectName = "Redirect URIs";
    private const string ClientIdName = "Client ID";
    private const string SampleClientId = "4f1c 9ae2 07bd";

    private const int PictureFrameMs = 30;
    private System.Windows.Forms.Timer _pictureTimer;
    private long _scenesStartedAt = NowMs;

    /// <summary>How many scenes had started when the window was last drawn whole.</summary>
    private long _drawnTurn;

    /// <summary>The row that the user chose to look at, or -1 to show them in turn.</summary>
    private int _chosenScene = -1;
    private GuideStep _pictureStep;

    /// <summary>Tests stop the picture at one moment.</summary>
    internal (int Scene, float Moment)? StoppedPicture { get; set; }

    /// <summary>The scene that is shown, and how much of it has passed, from 0 to 1.</summary>
    private (int Scene, float Moment) GetPicture(int scenes)
    {
        if (StoppedPicture is { } stopped)
            return (Math.Min(stopped.Scene, scenes - 1), stopped.Moment);
        if (_pictureStep != Step)
        {
            _pictureStep = Step;
            ShowScenesInTurn();
        }
        // Without animations each scene shows its end, and pressing a row changes it.
        if (!Motion.IsEnabled)
            return (Math.Max(0, _chosenScene), 1);
        KeepMoving();
        long passed = NowMs - _scenesStartedAt;
        float moment = passed % SceneMs / (float)SceneMs;
        return (_chosenScene >= 0 ? _chosenScene : (int)(passed / SceneMs % scenes), moment);
    }

    /// <summary>
    /// Draws only the panel of the picture, about 30 times a second. The clock of the other
    /// animations draws the whole window at the pace of the screen, which is too much for
    /// something that moves for minutes.
    /// </summary>
    private void KeepMoving()
    {
        if (_pictureTimer == null)
        {
            _pictureTimer = new() { Interval = PictureFrameMs };
            _pictureTimer.Tick += (s, e) => OnPictureTick();
            Window.Disposed += (s, e) => _pictureTimer.Dispose();
        }
        _pictureTimer.Start();
    }

    private void OnPictureTick()
    {
        bool isSeen =
            IsGuideOpen
            && Window.OpenOverlay == MainWindow.Overlay.Welcome
            && Window.WindowState != FormWindowState.Minimized;
        if (!isSeen || !Motion.IsEnabled || IsDisposed)
        {
            _pictureTimer.Stop();
            return;
        }
        long turn = (NowMs - _scenesStartedAt) / SceneMs;
        bool changesRow = turn != _drawnTurn && Step != GuideStep.Welcome;
        _drawnTurn = turn;
        if (changesRow)
            Invalidate();
        else
            Window.Invalidate(
                new Rectangle(0, 0, Canvas.ToPixels(PictureWidth), Window.ClientSize.Height)
            );
    }

    private void ShowScenesInTurn()
    {
        _chosenScene = -1;
        _scenesStartedAt = NowMs;
    }

    private void ChooseScene(int scene)
    {
        _chosenScene = scene;
        _scenesStartedAt = NowMs;
        Invalidate();
    }

    private int CountScenes() =>
        Step switch
        {
            GuideStep.Account => 4,
            GuideStep.Key => 2,
            GuideStep.Connect => 3,
            _ => 1,
        };

    /// <summary>Part of the scene between two moments, starting fast and arriving slowly.</summary>
    private static float Between(float moment, float start, float end) =>
        EaseOut((moment - start) / (end - start));

    private void DrawGuidePicture(float panelWidth)
    {
        Canvas.FillRoundedRect(0, 0, panelWidth, Window.WindowHeight, Shade(0x0d0d0d));
        DrawWordmark(Canvas.Graphics, 36, 34, 18, ToColor(InkColor));
        var (scene, moment) = GetPicture(CountScenes());
        float scale = Math.Min((panelWidth - 72) / SheetWidth, 1.25f);
        var state = Canvas.Graphics.Save();
        Canvas.Graphics.TranslateTransform(
            (panelWidth - SheetWidth * scale) / 2,
            (Window.WindowHeight - SheetHeight * scale) / 2 - 10
        );
        Canvas.Graphics.ScaleTransform(scale, scale);
        switch (Step)
        {
            case GuideStep.Account:
                DrawAccountPicture(scene, moment);
                break;
            case GuideStep.Player:
                DrawPlayerPicture();
                break;
            case GuideStep.Key:
                DrawKeyPicture(scene, moment);
                break;
            case GuideStep.Connect when IsLinkingFromPhone:
                DrawPhonePicture(scene, moment);
                break;
            case GuideStep.Connect:
                DrawSpotifyPicture(scene, moment);
                break;
            default:
                DrawReadyPicture();
                break;
        }
        Canvas.Graphics.Restore(state);
        DrawGuideProgress(panelWidth);
    }

    /// <summary>One bar for each step, along the bottom.</summary>
    private void DrawGuideProgress(float panelWidth)
    {
        const float left = 36;
        const float gap = 6;
        string[] names =
        [
            Translate("Your Spotify"),
            Translate("The player"),
            Translate("Your key"),
            Translate("Connect"),
        ];
        int current = Step - GuideStep.Account;
        float y = Window.WindowHeight - 44;
        float width = (panelWidth - 2 * left - (names.Length - 1) * gap) / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            float x = left + i * (width + gap);
            Canvas.FillGlass(x, y, width, 4, .14f, 2);
            float done = width * Widgets.GlideTo("guide-bar-" + i, i <= current ? 1 : 0);
            // A bar narrower than its own height would not be round.
            if (done < 4)
                continue;
            if (i == current)
            {
                Canvas.FillRoundedRect(x, y, done, 4, InkColor, 2);
                continue;
            }
            using var bar = CreateRoundedRect(x, y, done, 4, 2);
            using var brush = CreateHaloBrush(new(left, y, panelWidth - 2 * left, 4));
            Canvas.Graphics.FillPath(brush, bar);
        }
        string text =
            current >= names.Length
                ? Translate("All done")
                : string.Format(
                    Translate("Step {0} of {1}: {2}"),
                    current + 1,
                    names.Length,
                    names[current]
                );
        Canvas.DrawLabel(text, left, y - 32, panelWidth - 2 * left, 24, 13, MutedColor, 1);
    }

    private void DrawBrowser(string address)
    {
        Canvas.FillRoundedRect(0, 0, SheetWidth, SheetHeight, Shade(0x191919), 14);
        Canvas.DrawOutline(0, 0, SheetWidth, SheetHeight, .12f, 14);
        for (int i = 0; i < 3; i++)
            Canvas.FillGlass(16 + i * 13, 15, 7, 7, .22f, 3.5f);
        Canvas.FillGlass(66, 9, SheetWidth - 82, 20, .07f, 10);
        Canvas.DrawLabel(address, 78, 9, SheetWidth - 100, 20, 10.5f, MutedColor);
        Canvas.DrawRule(0, 38, SheetWidth, .08f);
    }

    /// <summary>Grey bars in the place of texts that do not matter here.</summary>
    private void DrawWords(float x, float y, params float[] widths)
    {
        foreach (float width in widths)
        {
            Canvas.FillGlass(x, y, width, 7, .12f, 3.5f);
            y += 15;
        }
    }

    private void DrawPageButton(string label, float x, float y, float width, float pressed)
    {
        float inset = 2 * pressed;
        Canvas.FillRoundedRect(
            x + inset,
            y + inset,
            width - 2 * inset,
            28 - 2 * inset,
            InkColor,
            14 - inset
        );
        Canvas.DrawLabel(label, x, y, width, 28, 12, BackgroundColor, 1, 1);
    }

    private void DrawPageField(string label, string text, float y, bool isActive = false)
    {
        Canvas.DrawLabel(label, 28, y, 240, 16, 11, MutedColor, 1);
        Canvas.FillGlass(28, y + 18, SheetWidth - 56, 28, .07f, 6);
        if (isActive)
            Canvas.DrawOutline(28, y + 18, SheetWidth - 56, 28, .75f, 6);
        Canvas.DrawLabel(text, 38, y + 18, SheetWidth - 76, 28, 12, InkColor);
    }

    /// <summary>Goes to a point and presses there.</summary>
    /// <param name="arrival">Moment of the scene when it presses.</param>
    private void DrawPointer(
        float fromX,
        float fromY,
        float toX,
        float toY,
        float moment,
        float arrival
    )
    {
        float way = Between(moment, arrival - .35f, arrival);
        float x = fromX + (toX - fromX) * way;
        float y = fromY + (toY - fromY) * way;
        float ring = (moment - arrival) / .22f;
        if (ring is > 0 and < 1)
        {
            float radius = 6 + 20 * EaseOut(ring);
            using var circle = new Pen(GetClearInk(.7f * (1 - ring)), 2);
            Canvas.Graphics.DrawEllipse(circle, x - radius, y - radius, 2 * radius, 2 * radius);
        }
        PointF[] arrow =
        [
            new(x, y),
            new(x, y + 17),
            new(x + 4.5f, y + 13),
            new(x + 7.5f, y + 19.5f),
            new(x + 10.5f, y + 18),
            new(x + 7.6f, y + 11.8f),
            new(x + 13, y + 11.8f),
        ];
        using var edge = new Pen(Color.Black, 2.4f) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(Color.White);
        Canvas.Graphics.DrawPolygon(edge, arrow);
        Canvas.Graphics.FillPolygon(fill, arrow);
    }

    private static string TypeText(string text, float amount) =>
        text[..(int)Math.Round(text.Length * Math.Clamp(amount, 0, 1))];

    /// <summary>How far down a button is, just after somebody presses it.</summary>
    private static float PressAt(float moment, float arrival)
    {
        float passed = (moment - arrival) / .1f;
        return passed is > 0 and < 1 ? MathF.Sin(passed * MathF.PI) : 0;
    }

    private void DrawAccountPicture(int scene, float moment)
    {
        if (scene == 3)
        {
            DrawCopiedId(moment);
            return;
        }
        DrawBrowser("developer.spotify.com/dashboard");
        if (scene == 0)
        {
            Canvas.DrawLabel("Dashboard", 28, 56, 200, 28, 20, InkColor, 2);
            DrawWords(28, 100, 190, 150, 170);
            DrawPageButton(CreateAppName, 230, 56, 102, PressAt(moment, .6f));
            DrawPointer(150, 215, 280, 72, moment, .6f);
            return;
        }
        if (scene == 1)
        {
            string typed = TypeText(SpotifyClient.RedirectUri, (moment - .2f) / .35f);
            DrawPageField("App name", "Aura", 54);
            DrawPageField(RedirectName, typed, 112, isActive: true);
            DrawWords(28, 184, 210, 160);
            return;
        }
        DrawPageField(RedirectName, SpotifyClient.RedirectUri, 54);
        DrawPageCheck("Web API", 118, Between(moment, .3f, .45f));
        DrawPageCheck("Web Playback SDK", 146, 0);
        DrawPageButton("Save", 28, 192, 84, PressAt(moment, .8f));
        if (moment < .45f)
            DrawPointer(210, 225, 39, 128, moment, .3f);
        else
            DrawPointer(39, 128, 78, 208, moment, .8f);
    }

    private void DrawPageCheck(string label, float y, float amount)
    {
        Canvas.DrawOutline(28, y, 18, 18, .5f, 5);
        if (amount > 0)
        {
            Canvas.FillRoundedRect(28, y, 18, 18, InkColor, 5);
            Widgets.DrawCheckStroke(37, y + 9, 10, ToColor(BackgroundColor), amount);
        }
        Canvas.DrawLabel(label, 56, y, 220, 18, 12, InkColor);
    }

    /// <summary>The number leaves the page and lands in Aura.</summary>
    private void DrawCopiedId(float moment)
    {
        const float pageHeight = 118;
        const float boxY = 152;
        const float boxHeight = 84;
        Canvas.FillRoundedRect(0, 0, SheetWidth, pageHeight, Shade(0x191919), 14);
        Canvas.DrawOutline(0, 0, SheetWidth, pageHeight, .12f, 14);
        DrawPageField(ClientIdName, SampleClientId, 34, isActive: moment > .25f);
        Canvas.FillRoundedRect(0, boxY, SheetWidth, boxHeight, BackgroundColor, 14);
        Canvas.DrawOutline(0, boxY, SheetWidth, boxHeight, .3f, 14);
        DrawLogo(Canvas.Graphics, 26, boxY + 27, 30, ToColor(InkColor));
        Canvas.FillGlass(78, boxY + 23, SheetWidth - 104, 38, .1f, 9);
        float way = Between(moment, .4f, .75f);
        if (way > 0)
        {
            float width = Canvas.MeasureText(SampleClientId, 12, 1) + 22;
            float x = 30 + 54 * way;
            float y = 54 + (boxY + 29 - 54) * way;
            Canvas.FillRoundedRect(x, y, width, 26, InkColor, 7);
            Canvas.DrawLabel(SampleClientId, x, y, width, 26, 12, BackgroundColor, 1, 1);
        }
        float written = Between(moment, .75f, .9f);
        Widgets.DrawCheckStroke(312, boxY + 42, 15, ToColor(ReadyColor), written);
        if (moment < .4f)
            DrawPointer(270, 140, 120, 68, moment, .25f);
    }

    /// <summary>A computer that sounds.</summary>
    private void DrawPlayerPicture()
    {
        const float x = 50;
        const float y = 20;
        const float width = 260;
        const float height = 164;
        Canvas.FillRoundedRect(x, y, width, height, Shade(0x191919), 16);
        Canvas.DrawOutline(x, y, width, height, .3f, 16);
        Canvas.FillGlass(x + width / 2 - 14, y + height, 28, 26, .16f);
        Canvas.FillGlass(x + width / 2 - 52, y + height + 26, 104, 8, .24f, 4);
        DrawMovingBars(x + width / 2, y + height / 2, 1.2f);
    }

    /// <summary>The sound of Aura. It is still when nothing may move.</summary>
    private void DrawMovingBars(float centerX, float centerY, float scale)
    {
        const int bars = 7;
        float step = 20 * scale;
        float width = 10 * scale;
        float areaWidth = bars * step;
        float areaHeight = 72 * scale;
        using var brush = CreateHaloBrush(
            new(centerX - areaWidth / 2, centerY - areaHeight / 2, areaWidth, areaHeight)
        );
        float seconds = Motion.IsEnabled ? NowMs % 100000 / 1000f : 0;
        for (int i = 0; i < bars; i++)
        {
            float wave = MathF.Sin(seconds * (3.1f + i % 3) + i * 1.7f);
            float height = scale * (36 + 22 * wave);
            using var bar = CreateRoundedRect(
                centerX + (i - bars / 2) * step - width / 2,
                centerY - height / 2,
                width,
                height,
                width / 2
            );
            Canvas.Graphics.FillPath(brush, bar);
        }
    }

    private void DrawKeyPicture(int scene, float moment)
    {
        const string dots = "• • • • • • • • • •";
        if (scene == 0)
        {
            DrawBrowser("developer.spotify.com/dashboard/soloist");
            Canvas.DrawLabel("Soloist", 28, 56, 200, 28, 20, InkColor, 2);
            DrawWords(28, 98, 220, 180);
            Canvas.FillGlass(28, 142, SheetWidth - 56, 40, .07f, 8);
            string shown = TypeText(dots, Between(moment, .6f, .75f));
            Canvas.DrawLabel(shown, 44, 142, 200, 40, 14, InkColor, 1);
            DrawPageButton("API key", 28, 200, 96, PressAt(moment, .55f));
            DrawPointer(280, 110, 80, 214, moment, .55f);
            return;
        }
        Canvas.FillRoundedRect(0, 65, SheetWidth, 120, BackgroundColor, 16);
        Canvas.DrawOutline(0, 65, SheetWidth, 120, .3f, 16);
        DrawLogo(Canvas.Graphics, 28, 107, 36, ToColor(InkColor));
        Canvas.FillGlass(90, 103, 244, 44, .1f, 10);
        string pasted = TypeText(dots, (moment - .15f) / .35f);
        Canvas.DrawLabel(pasted, 106, 103, 184, 44, 14, InkColor, 1);
        float written = Between(moment, .55f, .72f);
        Widgets.DrawCheckStroke(308, 125, 18, ToColor(ReadyColor), written);
    }

    /// <summary>Spotify for Windows: a song, the devices icon and the list with Aura PC.</summary>
    private void DrawSpotifyPicture(int scene, float moment)
    {
        const float barTop = SheetHeight - 46;
        const float iconX = 292;
        Canvas.FillRoundedRect(0, 0, SheetWidth, SheetHeight, Shade(0x141414), 14);
        Canvas.DrawOutline(0, 0, SheetWidth, SheetHeight, .12f, 14);
        Canvas.DrawLabel("Spotify", 18, 10, 120, 22, 13, InkColor, 2);
        Canvas.FillGlass(14, 42, 72, barTop - 54, .06f, 8);
        for (int i = 0; i < 3; i++)
        {
            float x = 100 + i * 84;
            Canvas.FillGlass(x, 42, 74, 74, .1f, 8);
            DrawWords(x, 126, 56, 38);
        }
        bool isPlaying = scene > 0 || moment > .6f;
        Canvas.DrawRule(0, barTop, SheetWidth);
        Canvas.FillGlass(14, barTop + 9, 28, 28, isPlaying ? .3f : .1f, 5);
        if (isPlaying)
            DrawWords(50, barTop + 13, 62, 40);
        Canvas.DrawPlayPauseIcon(180, barTop + 23, isPlaying, InkColor, .8f);
        int iconColor = scene == 0 ? MutedColor : InkColor;
        Canvas.DrawIcon(Icons.Devices, iconX, barTop + 23, 17, iconColor);
        Canvas.DrawIcon(Icons.Volume, iconX + 30, barTop + 23, 15, MutedColor);
        DrawDevicesScene(scene, moment, iconX, barTop + 23, iconX - 122, barTop - 114);
        if (scene == 0)
            DrawPointer(250, 190, 137, 80, moment, .6f);
        else if (scene == 1)
            DrawPointer(150, 110, iconX, barTop + 23, moment, .6f);
        else
            DrawPointer(iconX, barTop + 23, iconX - 30, barTop - 38, moment, .5f);
    }

    private void DrawPhonePicture(int scene, float moment)
    {
        const float width = 150;
        const float height = SheetHeight;
        const float x = 30;
        const float barTop = height - 56;
        const float iconX = x + width - 54;
        Canvas.FillRoundedRect(x, 0, width, height, Shade(0x141414), 24);
        Canvas.DrawOutline(x, 0, width, height, .3f, 24);
        Canvas.FillGlass(x + width / 2 - 18, 9, 36, 5, .2f, 2.5f);
        for (int i = 0; i < 4; i++)
            Canvas.FillGlass(x + 14 + i % 2 * 64, 30 + i / 2 * 70, 58, 58, .1f, 7);
        bool isPlaying = scene > 0 || moment > .5f;
        Canvas.FillGlass(x + 8, barTop, width - 16, 40, .12f, 9);
        if (isPlaying)
            DrawWords(x + 18, barTop + 10, 44, 30);
        int iconColor = scene == 0 ? MutedColor : InkColor;
        Canvas.DrawIcon(Icons.Devices, iconX, barTop + 20, 15, iconColor);
        Canvas.DrawPlayPauseIcon(x + width - 26, barTop + 20, isPlaying, InkColor, .75f);
        DrawDevicesScene(scene, moment, iconX, barTop + 20, x + 134, barTop - 118);
    }

    /// <summary>The devices icon calls for attention, opens its list and Aura PC is chosen.</summary>
    private void DrawDevicesScene(
        int scene,
        float moment,
        float iconX,
        float iconY,
        float listX,
        float listY
    )
    {
        const float opensAt = .62f;
        if (scene == 0)
            return;
        if (scene == 1 && moment < opensAt)
        {
            float turn = moment * 4 % 1;
            float radius = 11 + 13 * turn;
            using var ring = new Pen(GetClearInk(.8f * (1 - turn)), 2);
            Canvas.Graphics.DrawEllipse(
                ring,
                iconX - radius,
                iconY - radius,
                2 * radius,
                2 * radius
            );
            return;
        }
        float shown = scene == 1 ? Between(moment, opensAt, .76f) : 1;
        DrawSpotifyDevices(listX, listY + 8 * (1 - shown), scene == 2 ? moment : 0);
    }

    /// <param name="moment">Of the scene where Aura PC is chosen, or 0 before it.</param>
    private void DrawSpotifyDevices(float x, float y, float moment)
    {
        const float width = 176;
        const float rowHeight = 42;
        const float height = 2 * rowHeight + 20;
        const float chosenAt = .5f;
        bool isChosen = moment > chosenAt;
        Canvas.FillRoundedRect(x, y, width, height, Shade(0x2c2c2c), 12);
        Canvas.DrawOutline(x, y, width, height, .14f, 12);
        string first = IsLinkingFromPhone ? Translate("Your phone") : Translate("This computer");
        float middle = y + 10 + rowHeight / 2;
        int color = isChosen ? MutedColor : InkColor;
        string icon = IsLinkingFromPhone ? Icons.Phone : Icons.Computer;
        Canvas.DrawIcon(icon, x + 26, middle, 15, color);
        Canvas.DrawLabel(first, x + 44, y + 10, width - 52, rowHeight, 12.5f, color);
        middle += rowHeight;
        float light = isChosen ? .24f : .1f;
        Canvas.FillGlass(x + 8, y + 10 + rowHeight, width - 16, rowHeight, light, 8);
        Canvas.DrawIcon(Icons.Computer, x + 26, middle, 15, InkColor);
        Canvas.DrawLabel(
            SoloistReceiver.DeviceName,
            x + 44,
            y + 10 + rowHeight,
            width - 80,
            rowHeight,
            12.5f,
            InkColor,
            1
        );
        float written = Between(moment, chosenAt, .68f);
        Widgets.DrawCheckStroke(x + width - 26, middle, 12, ToColor(ReadyColor), written);
    }

    private void DrawReadyPicture()
    {
        const float size = 116;
        const float center = SheetWidth / 2;
        var area = new RectangleF(center - size / 2, 14, size, size);
        using (var brush = CreateHaloBrush(area))
            Canvas.Graphics.FillEllipse(brush, area);
        float written = Motion.IsEnabled ? Between((NowMs - _scenesStartedAt) / 700f, .2f, 1) : 1;
        Widgets.DrawCheckStroke(center, 14 + size / 2, size * .46f, Color.White, written);
        DrawMovingBars(center, 196, .7f);
    }
}
