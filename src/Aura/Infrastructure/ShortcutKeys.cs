namespace Aura;

/// <summary>Combinations of keys that work with any app in front.</summary>
internal static class ShortcutKeys
{
    private const byte Pressed = 0x80;
    private const uint KeepsKeyboardState = 4;

    [DllImport("user32.dll")]
    private static extern int ToUnicode(
        uint key,
        uint scanCode,
        byte[] state,
        [Out] char[] text,
        int size,
        uint flags
    );

    internal static bool IsOnlyModifier(Keys keys) =>
        (keys & Keys.KeyCode)
            is Keys.ControlKey
                or Keys.Menu
                or Keys.ShiftKey
                or Keys.LWin
                or Keys.RWin;

    /// <summary>
    /// Two modifiers, so that it never takes a shortcut as common as Ctrl C from the other apps,
    /// and a key with a name that everyone understands.
    /// </summary>
    internal static bool IsAllowed(Keys keys)
    {
        var key = keys & Keys.KeyCode;
        int modifiers =
            (keys.HasFlag(Keys.Control) ? 1 : 0)
            + (keys.HasFlag(Keys.Alt) ? 1 : 0)
            + (keys.HasFlag(Keys.Shift) ? 1 : 0);
        return modifiers >= 2
            && key
                is (>= Keys.A and <= Keys.Z)
                    or (>= Keys.D0 and <= Keys.D9)
                    or (>= Keys.F1 and <= Keys.F24)
                    or Keys.Space;
    }

    /// <summary>
    /// Ctrl Alt is also Alt Gr, which writes characters such as @ or € on many keyboards. Taking
    /// one of them would stop the user from writing it.
    /// </summary>
    internal static bool WritesCharacter(Keys keys)
    {
        if (!keys.HasFlag(Keys.Control | Keys.Alt))
            return false;
        var state = new byte[256];
        state[(int)Keys.ControlKey] = state[(int)Keys.Menu] = Pressed;
        if (keys.HasFlag(Keys.Shift))
            state[(int)Keys.ShiftKey] = Pressed;
        var text = new char[8];
        int length = ToUnicode(
            (uint)(keys & Keys.KeyCode),
            0,
            state,
            text,
            text.Length,
            KeepsKeyboardState
        );
        // A negative length is an accent that waits for its letter.
        return length < 0 || length > 0 && !char.IsControl(text[0]);
    }

    /// <summary>The names of the keys, as the canvas draws them.</summary>
    internal static string Describe(Keys keys)
    {
        var key = keys & Keys.KeyCode;
        List<string> names = [];
        if (keys.HasFlag(Keys.Control))
            names.Add("Ctrl");
        if (keys.HasFlag(Keys.Alt))
            names.Add("Alt");
        if (keys.HasFlag(Keys.Shift))
            names.Add("Shift");
        names.Add(
            key == Keys.Space ? Translate("Space")
            : key is >= Keys.D0 and <= Keys.D9 ? ((char)key).ToString()
            : key.ToString()
        );
        return string.Join(' ', names);
    }
}
