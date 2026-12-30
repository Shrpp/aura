namespace Aura;

/// <summary>Shortcuts drawn as the keys of a keyboard, and the settings page that lists them.</summary>
internal sealed partial class MainWindow
{
    private const float KeySize = 24;
    private const float KeyGap = 5;
    private const float KeyChoiceGap = 16;
    private const string KeyChoice = "  /  ";

    private float MeasureKey(string key, float size) =>
        MathF.Ceiling(Math.Max(size, MeasureText(key, size * .52f, 1) + size * .62f));

    /// <param name="keys">Keys separated by spaces, and combinations by <see cref="KeyChoice"/>.</param>
    private float MeasureKeys(string keys, float size = KeySize)
    {
        float width = 0;
        foreach (string combination in keys.Split(KeyChoice))
        {
            string[] caps = combination.Split(' ');
            width += width > 0 ? KeyChoiceGap : 0;
            width += caps.Sum(key => MeasureKey(key, size)) + (caps.Length - 1) * KeyGap;
        }
        return width;
    }

    private void DrawKeys(string keys, float right, float middle, float size = KeySize)
    {
        float x = right - MeasureKeys(keys, size);
        foreach (string combination in keys.Split(KeyChoice))
        {
            foreach (string key in combination.Split(' '))
            {
                float width = MeasureKey(key, size);
                DrawKey(key, x, middle - size / 2, width, size);
                x += width + KeyGap;
            }
            x += KeyChoiceGap - KeyGap;
        }
    }

    private void DrawKey(string key, float x, float y, float width, float size)
    {
        float radius = size * .27f;
        // The edge that shows below gives the key its height.
        FillRoundedRect(x, y, width, size, Shade(0x4a4a4a), radius);
        FillRoundedRect(x, y, width, size - 2, Shade(0x2c2c2c), radius);
        DrawLabel(key, x, y - 1, width, size, size * .52f, InkColor, 1, 1);
    }

    private void DrawKeyboardSettings(float x, float width)
    {
        DrawPaletteCard(x, width);
        DrawShortcutGroup(
            x,
            width,
            Translate("Playback"),
            [
                (Translate("Play or pause"), Translate("Space")),
                (Translate("Previous or next"), "Ctrl ←  /  Ctrl →"),
                (Translate("Volume"), "Ctrl ↑  /  Ctrl ↓"),
            ]
        );
        DrawShortcutGroup(
            x,
            width,
            Translate("Getting around"),
            [
                (Translate("Lyrics"), "Ctrl L"),
                (Translate("Full screen"), "F11"),
                (Translate("Queue"), "Ctrl Q"),
                (Translate("Mini player"), "Ctrl M"),
                (Translate("Go to the current song"), "Ctrl J"),
                (Translate("Select the whole list"), "Ctrl A"),
                (Translate("Back or close"), "Esc  /  Alt ←"),
            ]
        );
        DrawShortcutTitle(x, width, Translate("With another app in front"));
        DrawSwitchSetting(
            x,
            width,
            Translate("Shortcuts across Windows"),
            Translate("They work even when you can't see Aura"),
            _settings.UsesGlobalShortcuts,
            value => _settings.UsesGlobalShortcuts = value
        );
        if (_settings.UsesGlobalShortcuts)
            DrawShortcutRows(
                x,
                width,
                [
                    (Translate("Show or hide Aura"), "Ctrl Alt A"),
                    (Translate("Save the song to Liked Songs"), "Ctrl Alt L"),
                ]
            );
    }

    /// <summary>The shortcut that is worth learning first, with a way to try it.</summary>
    private void DrawPaletteCard(float x, float width)
    {
        const float height = 116;
        const float keySize = 44;
        const float buttonHeight = 42;
        const string keys = "Ctrl K";
        var area = new RectangleF(
            x - SettingCardPadding,
            _settingY + 3,
            width + 2 * SettingCardPadding,
            height
        );
        FillGlass(area.X, area.Y, area.Width, area.Height, .055f, 16);
        var inside = RectangleF.Inflate(area, -1, -1);
        using (var edge = CreateRoundedRect(inside.X, inside.Y, inside.Width, inside.Height, 15))
        using (var halo = CreateHaloBrush(area))
        using (var pen = new Pen(halo, 2))
            _graphics.DrawPath(pen, edge);
        float middle = area.Y + height / 2;
        float keysWidth = MeasureKeys(keys, keySize);
        DrawKeys(keys, x + 4 + keysWidth, middle, keySize);
        string action = Translate("Try it");
        float buttonWidth = MeasureText(action, 14, 1) + 44;
        DrawButton(
            action,
            x + width - buttonWidth,
            middle - buttonHeight / 2,
            buttonWidth,
            OpenPalette,
            height: buttonHeight
        );
        float left = x + keysWidth + 26;
        float room = x + width - buttonWidth - 16 - left;
        string detail = Translate("Jump to a song, a playlist or a setting from any page.");
        // One line of detail leaves the pair in the middle of the card.
        float top = middle - (MeasureText(detail, 14) <= room ? 29 : 37);
        DrawLabel(Translate("Quick palette"), left, top, room, 32, 22, InkColor, 2);
        DrawParagraph(detail, left, top + 36, room, 14, MutedColor);
        _settingY += height + 10;
    }

    private void DrawShortcutTitle(float x, float width, string title)
    {
        DrawLabel(title, x, _settingY + 14, width, 26, 15, MutedColor, 1);
        _settingY += 46;
    }

    private void DrawShortcutGroup(
        float x,
        float width,
        string title,
        (string Action, string Keys)[] shortcuts
    )
    {
        DrawShortcutTitle(x, width, title);
        DrawShortcutRows(x, width, shortcuts);
    }

    /// <summary>Rows that share one card, with a thin line between them.</summary>
    private void DrawShortcutRows(float x, float width, (string Action, string Keys)[] shortcuts)
    {
        const float rowHeight = 48;
        DrawSettingCard(x, width, shortcuts.Length * rowHeight);
        for (int i = 0; i < shortcuts.Length; i++)
        {
            var (action, keys) = shortcuts[i];
            float keysWidth = MeasureKeys(keys);
            if (i > 0)
                DrawRule(x, _settingY, width, .07f);
            DrawLabel(action, x, _settingY, width - keysWidth - 14, rowHeight, 15, InkColor, 1);
            DrawKeys(keys, x + width, _settingY + rowHeight / 2);
            _settingY += rowHeight;
        }
    }
}
