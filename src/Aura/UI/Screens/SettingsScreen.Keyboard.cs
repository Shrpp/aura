namespace Aura;

/// <summary>The settings page that lists the shortcuts.</summary>
internal sealed partial class SettingsScreen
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
                (Translate("Undo a queue change"), "Ctrl Z"),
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
            Settings.UsesGlobalShortcuts,
            value => Settings.UsesGlobalShortcuts = value
        );
        if (Settings.UsesGlobalShortcuts)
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
            SettingY + 3,
            width + 2 * SettingCardPadding,
            height
        );
        Canvas.FillGlass(area.X, area.Y, area.Width, area.Height, .055f, 16);
        var inside = RectangleF.Inflate(area, -1, -1);
        using (var edge = CreateRoundedRect(inside.X, inside.Y, inside.Width, inside.Height, 15))
        using (var halo = CreateHaloBrush(area))
        using (var pen = new Pen(halo, 2))
            Canvas.Graphics.DrawPath(pen, edge);
        float middle = area.Y + height / 2;
        float keysWidth = Canvas.MeasureKeys(keys, keySize);
        Canvas.DrawKeys(keys, x + 4 + keysWidth, middle, keySize);
        string action = Translate("Try it");
        float buttonWidth = Canvas.MeasureText(action, 14, 1) + 44;
        Widgets.DrawButton(
            action,
            x + width - buttonWidth,
            middle - buttonHeight / 2,
            buttonWidth,
            Window.QuickPalette.Open,
            height: buttonHeight
        );
        float left = x + keysWidth + 26;
        float room = x + width - buttonWidth - 16 - left;
        string detail = Translate("Jump to a song, a playlist or a setting from any page.");
        // One line of detail leaves the pair in the middle of the card.
        float top = middle - (Canvas.MeasureText(detail, 14) <= room ? 29 : 37);
        Canvas.DrawLabel(Translate("Quick palette"), left, top, room, 32, 22, InkColor, 2);
        Canvas.DrawParagraph(detail, left, top + 36, room, 14, MutedColor);
        SettingY += height + 10;
    }

    private void DrawShortcutTitle(float x, float width, string title)
    {
        Canvas.DrawLabel(title, x, SettingY + 14, width, 26, 15, MutedColor, 1);
        SettingY += 46;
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
            float keysWidth = Canvas.MeasureKeys(keys);
            if (i > 0)
                Canvas.DrawRule(x, SettingY, width, .07f);
            Canvas.DrawLabel(
                action,
                x,
                SettingY,
                width - keysWidth - 14,
                rowHeight,
                15,
                InkColor,
                1
            );
            Canvas.DrawKeys(keys, x + width, SettingY + rowHeight / 2);
            SettingY += rowHeight;
        }
    }
}
