namespace Dockhand.Host.Linux;

/// <summary>What the desktop and X11 call a key that shortcuts name by its Windows code.</summary>
internal static class LinuxKeys
{
    // Windows code, Qt key (KDE's global shortcuts), X11 keysym
    private static readonly Dictionary<int, (int Qt, uint X)> Named = new()
    {
        [0x08] = (0x01000003, 0xff08), [0x09] = (0x01000001, 0xff09), [0x0D] = (0x01000004, 0xff0d), [0x14] = (0x01000024, 0xffe5),
        [0x1B] = (0x01000000, 0xff1b), [0x20] = (0x20, 0x20), [0x21] = (0x01000016, 0xff55), [0x22] = (0x01000017, 0xff56),
        [0x23] = (0x01000011, 0xff57), [0x24] = (0x01000010, 0xff50), [0x25] = (0x01000012, 0xff51), [0x26] = (0x01000013, 0xff52),
        [0x27] = (0x01000014, 0xff53), [0x28] = (0x01000015, 0xff54), [0x2C] = (0x01000009, 0xff61), [0x2D] = (0x01000006, 0xff63),
        [0x2E] = (0x01000007, 0xffff),
        [0xAD] = (0x01000071, 0x1008ff12), [0xAE] = (0x01000070, 0x1008ff11), [0xAF] = (0x01000072, 0x1008ff13),
        [0xB0] = (0x01000083, 0x1008ff17), [0xB1] = (0x01000082, 0x1008ff16), [0xB2] = (0x01000081, 0x1008ff15), [0xB3] = (0x01000080, 0x1008ff14),
        [0xBA] = (';', ';'), [0xBB] = ('=', '='), [0xBC] = (',', ','), [0xBD] = ('-', '-'), [0xBE] = ('.', '.'), [0xBF] = ('/', '/'),
        [0xC0] = ('`', '`'), [0xDB] = ('[', '['), [0xDC] = ('\\', '\\'), [0xDD] = (']', ']'), [0xDE] = ('\'', '\''),
    };

    /// <summary>Qt's number for the whole shortcut, or null for a key it has none for.</summary>
    public static int? Qt(Hotkey hotkey)
    {
        int? key = hotkey.Key switch
        {
            >= 'A' and <= 'Z' or >= '0' and <= '9' => hotkey.Key,
            >= 0x70 and <= 0x87 => 0x01000030 + hotkey.Key - 0x70,
            0x09 when (hotkey.Modifiers & Hotkey.Shift) != 0 => 0x01000002, // Shift+Tab is a key of its own there
            _ => Named.TryGetValue(hotkey.Key, out var named) ? named.Qt : null,
        };
        return key is null ? null : key
            | ((hotkey.Modifiers & Hotkey.Shift) != 0 ? 0x02000000 : 0) | ((hotkey.Modifiers & Hotkey.Ctrl) != 0 ? 0x04000000 : 0)
            | ((hotkey.Modifiers & Hotkey.Alt) != 0 ? 0x08000000 : 0) | ((hotkey.Modifiers & Hotkey.Win) != 0 ? 0x10000000 : 0);
    }

    /// <summary>As the desktop's portal writes a shortcut, "CTRL+ALT+d", or null for a key without a name.</summary>
    public static string? Portal(Hotkey hotkey)
    {
        if (X(hotkey.Key) is not (> 0 and var symbol) || X11.NameOf(symbol) is not { } name)
            return null;
        return ((hotkey.Modifiers & Hotkey.Ctrl) != 0 ? "CTRL+" : "") + ((hotkey.Modifiers & Hotkey.Alt) != 0 ? "ALT+" : "")
            + ((hotkey.Modifiers & Hotkey.Shift) != 0 ? "SHIFT+" : "") + ((hotkey.Modifiers & Hotkey.Win) != 0 ? "LOGO+" : "") + name;
    }

    /// <summary>The X11 keysym, or 0.</summary>
    public static uint X(int key) => key switch
    {
        >= 'A' and <= 'Z' => (uint)key + 32,
        >= '0' and <= '9' => (uint)key,
        >= 0x70 and <= 0x87 => 0xffbeu + (uint)(key - 0x70),
        _ => Named.TryGetValue(key, out var named) ? named.X : 0,
    };
}
