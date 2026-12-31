namespace Aura;

/// <summary>The settings page that lists the shortcuts.</summary>
internal sealed partial class SettingsScreen
{
    private void DrawKeyboardSettings()
    {
        DrawPaletteCard(_left, _width);
        DrawGroup(
            Translate("Playback"),
            CreateShortcutRow(Translate("Play or pause"), Translate("Space")),
            CreateShortcutRow(Translate("Previous or next"), "Ctrl ←  /  Ctrl →"),
            CreateShortcutRow(Translate("Volume"), "Ctrl ↑  /  Ctrl ↓")
        );
        DrawGroup(
            Translate("Getting around"),
            CreateShortcutRow(Translate("Lyrics"), "Ctrl L"),
            CreateShortcutRow(Translate("Full screen"), "F11"),
            CreateShortcutRow(Translate("Queue"), "Ctrl Q"),
            CreateShortcutRow(Translate("Undo a queue change"), "Ctrl Z"),
            CreateShortcutRow(Translate("Mini player"), "Ctrl M"),
            CreateShortcutRow(Translate("Go to the current song"), "Ctrl J"),
            CreateShortcutRow(Translate("Select the whole list"), "Ctrl A"),
            CreateShortcutRow(Translate("Back or close"), "Esc  /  Alt ←")
        );
        bool isGlobal = Settings.UsesGlobalShortcuts;
        DrawGroup(
            Translate("With another app in front"),
            CreateSwitchRow(
                Translate("Shortcuts across Windows"),
                Translate("They work even when you can't see Aura"),
                isGlobal,
                value => Settings.UsesGlobalShortcuts = value
            ),
            Reveal(
                "show",
                isGlobal,
                CreateShortcutRow(Translate("Show or hide Aura"), "Ctrl Alt A")
            ),
            Reveal(
                "save",
                isGlobal,
                CreateShortcutRow(Translate("Save the song to Liked Songs"), "Ctrl Alt L")
            ),
            CreateSwitchRow(
                Translate("Palette over other apps"),
                Translate("Play, queue or save music without opening Aura"),
                Settings.UsesGlobalPalette,
                value =>
                {
                    IsChoosingKeys = false;
                    Settings.UsesGlobalPalette = value;
                }
            ),
            Reveal("palette", Settings.UsesGlobalPalette, CreatePaletteKeysRow())
        );
    }

    /// <summary>The next keys that the user presses become the shortcut of the palette.</summary>
    internal bool IsChoosingKeys { get; private set; }

    internal void StopChoosingKeys()
    {
        IsChoosingKeys = false;
        Invalidate();
    }

    private Row CreatePaletteKeysRow()
    {
        string action = IsChoosingKeys ? Translate("Press the keys…") : Translate("Change keys");
        string keys = ShortcutKeys.Describe((Keys)Settings.PaletteKeys);
        float buttonWidth = MeasureButton(action);
        return CreateRow(
            Translate("Keys of the palette"),
            Window.IsPaletteShortcutTaken
                ? string.Format(Translate("Another app already uses {0}."), keys)
                : Translate("Two of Ctrl, Alt and Shift, and one more key"),
            buttonWidth + Canvas.MeasureKeys(keys) + 16,
            (middle, _) =>
            {
                Canvas.DrawKeys(keys, _left + _width - buttonWidth - 16, middle);
                Widgets.DrawButton(
                    action,
                    _left + _width - buttonWidth,
                    middle - ButtonHeight / 2,
                    buttonWidth,
                    () =>
                    {
                        IsChoosingKeys = !IsChoosingKeys;
                        Invalidate();
                    },
                    IsChoosingKeys,
                    ButtonHeight
                );
            }
        );
    }

    /// <summary>Takes the pressed keys while the user chooses. Esc keeps the earlier ones.</summary>
    internal bool ChooseKeys(Keys keys)
    {
        if (!IsChoosingKeys)
            return false;
        if (Window.Page != Page.Settings || keys == Keys.Escape)
        {
            StopChoosingKeys();
            return keys == Keys.Escape;
        }
        if (ShortcutKeys.IsOnlyModifier(keys))
            return true;
        if (!ShortcutKeys.IsAllowed(keys))
        {
            ShowToast(
                Translate(
                    "Use two of Ctrl, Alt and Shift with a letter, a number, Space or F1 to F24."
                )
            );
            return true;
        }
        if (ShortcutKeys.WritesCharacter(keys))
        {
            ShowToast(Translate("Those keys write a character on your keyboard. Choose others."));
            return true;
        }
        int previous = Settings.PaletteKeys;
        IsChoosingKeys = false;
        Window.ChangeSetting(() => Settings.PaletteKeys = (int)keys);
        // Aura already said which keys are taken.
        if (Window.IsPaletteShortcutTaken)
            Window.ChangeSetting(() => Settings.PaletteKeys = previous);
        return true;
    }

    /// <summary>The shortcut that is worth learning first, with a way to try it.</summary>
    private void DrawPaletteCard(float x, float width)
    {
        const float height = 116;
        const float keySize = 44;
        const float buttonHeight = 42;
        const string keys = "Ctrl K";
        var area = new RectangleF(x - CardPadding, _y + 3, width + 2 * CardPadding, height);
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
        _y += height + 10;
    }

    private Row CreateShortcutRow(string action, string keys)
    {
        const float height = 46;
        return new(height, y =>
        {
            float room = _width - Canvas.MeasureKeys(keys) - 14;
            Canvas.DrawLabel(action, _left, y, room, height, 15, InkColor, 1);
            Canvas.DrawKeys(keys, _left + _width, y + height / 2);
        });
    }
}
