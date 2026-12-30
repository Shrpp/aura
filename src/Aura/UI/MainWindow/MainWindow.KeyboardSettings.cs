namespace Aura;

/// <summary>The settings page that lists the shortcuts.</summary>
internal sealed partial class MainWindow
{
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
        _canvas.FillGlass(area.X, area.Y, area.Width, area.Height, .055f, 16);
        var inside = RectangleF.Inflate(area, -1, -1);
        using (var edge = CreateRoundedRect(inside.X, inside.Y, inside.Width, inside.Height, 15))
        using (var halo = CreateHaloBrush(area))
        using (var pen = new Pen(halo, 2))
            _canvas.Graphics.DrawPath(pen, edge);
        float middle = area.Y + height / 2;
        float keysWidth = _canvas.MeasureKeys(keys, keySize);
        _canvas.DrawKeys(keys, x + 4 + keysWidth, middle, keySize);
        string action = Translate("Try it");
        float buttonWidth = _canvas.MeasureText(action, 14, 1) + 44;
        _widgets.DrawButton(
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
        float top = middle - (_canvas.MeasureText(detail, 14) <= room ? 29 : 37);
        _canvas.DrawLabel(Translate("Quick palette"), left, top, room, 32, 22, InkColor, 2);
        _canvas.DrawParagraph(detail, left, top + 36, room, 14, MutedColor);
        _settingY += height + 10;
    }

    private void DrawShortcutTitle(float x, float width, string title)
    {
        _canvas.DrawLabel(title, x, _settingY + 14, width, 26, 15, MutedColor, 1);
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
            float keysWidth = _canvas.MeasureKeys(keys);
            if (i > 0)
                _canvas.DrawRule(x, _settingY, width, .07f);
            _canvas.DrawLabel(
                action,
                x,
                _settingY,
                width - keysWidth - 14,
                rowHeight,
                15,
                InkColor,
                1
            );
            _canvas.DrawKeys(keys, x + width, _settingY + rowHeight / 2);
            _settingY += rowHeight;
        }
    }
}
