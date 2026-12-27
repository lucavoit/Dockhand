using Dockhand.Actions.Desktop;

namespace Dockhand.Host;

/// <summary>A shortcut to register with the desktop: "Ctrl+Alt+D" as modifiers and a Windows key code, which every system's code starts from.</summary>
internal readonly record struct Hotkey(int Modifiers, int Key)
{
    public const int Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    /// <summary>Null if it isn't one: without a modifier it would take a key away from every program.</summary>
    public static Hotkey? Parse(string text, bool allowBareFunctionKey = false)
    {
        IReadOnlyList<ushort> keys;
        try
        {
            keys = WindowsInput.ParseChord(text);
        }
        catch (FormatException)
        {
            return null;
        }
        var mods = 0;
        int? key = null;
        foreach (var k in keys)
        {
            switch (k)
            {
                case 0x11: mods |= Ctrl; break;
                case 0x12: mods |= Alt; break;
                case 0x10: mods |= Shift; break;
                case 0x5B: mods |= Win; break;
                default: key = k; break;
            }
        }
        if (key is not { } vk)
            return null;
        // A pad can send F13 to F24 on their own: no keyboard has those keys, so nothing else needs them.
        return mods != 0 || (allowBareFunctionKey && vk is >= 0x7C and <= 0x87) ? new Hotkey(mods, vk) : null;
    }
}
