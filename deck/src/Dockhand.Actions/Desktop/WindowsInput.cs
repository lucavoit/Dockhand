using System.Runtime.InteropServices;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Desktop;

/// <summary>Synthesises keyboard and mouse input, with SendInput on Windows and <see cref="LinuxInput"/> on Linux.</summary>
public static class WindowsInput
{
    public const ushort VolumeMute = 0xAD, VolumeDown = 0xAE, VolumeUp = 0xAF;
    public const ushort MediaNext = 0xB0, MediaPrevious = 0xB1, MediaStop = 0xB2, MediaPlayPause = 0xB3;

    private static readonly Dictionary<string, ushort> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12, ["win"] = 0x5B,
        ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B, ["space"] = 0x20,
        ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23,
        ["pageup"] = 0x21, ["pagedown"] = 0x22, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
        ["printscreen"] = 0x2C, ["capslock"] = 0x14,
        // The keys beside the letters, by their place on a US keyboard, as programs count them.
        ["`"] = 0xC0, ["/"] = 0xBF, [";"] = 0xBA, ["="] = 0xBB, [","] = 0xBC, ["-"] = 0xBD, ["."] = 0xBE, ["["] = 0xDB, ["\\"] = 0xDC, ["]"] = 0xDD, ["'"] = 0xDE,
        ["volumemute"] = VolumeMute, ["volumedown"] = VolumeDown, ["volumeup"] = VolumeUp,
        ["medianext"] = MediaNext, ["mediaprevious"] = MediaPrevious, ["mediastop"] = MediaStop, ["mediaplaypause"] = MediaPlayPause,
    };

    // Keys that need KEYEVENTF_EXTENDEDKEY to be distinguished from their numpad twins.
    private static readonly HashSet<ushort> Extended = [0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0x5B];

    /// <summary>Parses "Ctrl+Shift+M", "Win+D", "F13", "MediaPlayPause" into virtual-key codes.</summary>
    public static IReadOnlyList<ushort> ParseChord(string chord)
    {
        var keys = new List<ushort>();
        foreach (var raw in chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Names.TryGetValue(raw, out var vk))
                keys.Add(vk);
            else if (raw.Length == 1 && char.IsLetterOrDigit(raw[0]))
                keys.Add(char.ToUpperInvariant(raw[0]));
            else if ((raw[0] is 'F' or 'f') && int.TryParse(raw[1..], out var f) && f is >= 1 and <= 24)
                keys.Add((ushort)(0x70 + f - 1));
            else
                throw new FormatException(T($"Unknown key '{raw}' in '{chord}'", $"Unbekannte Taste „{raw}“ in „{chord}“"));
        }
        return keys;
    }

    /// <summary>
    /// Presses all keys in order, then releases them in reverse. With <paramref name="hardware"/>
    /// the keys go out as scan codes, like a physical keyboard, for games that ignore virtual keys.
    /// </summary>
    public static void SendChord(IReadOnlyList<ushort> keys, bool hardware = false)
    {
        var inputs = new List<Input>();
        inputs.AddRange(keys.Select(k => hardware ? Scan(k, up: false) : Key(k, up: false)));
        inputs.AddRange(keys.Reverse().Select(k => hardware ? Scan(k, up: true) : Key(k, up: true)));
        Send(inputs);
    }

    // ---- mouse ----

    public enum MouseButton { Left, Right, Middle, Back, Forward }

    /// <summary>Marks Dockhand's own mouse events, so that they never open the ring.</summary>
    public const int OwnMark = 0x446B4864;

    public static void Click(MouseButton button, int times = 1)
    {
        var inputs = new List<Input>();
        for (var i = 0; i < times; i++)
        {
            inputs.Add(Button(button, up: false));
            inputs.Add(Button(button, up: true));
        }
        Send(inputs);
    }

    /// <summary>Presses a button and leaves it down; the user's own release ends it.</summary>
    public static void Press(MouseButton button) => Send([Button(button, up: false)]);

    private static Input Button(MouseButton button, bool up)
    {
        var (down, data) = button switch
        {
            MouseButton.Right => (0x0008u, 0),
            MouseButton.Middle => (0x0020u, 0),
            MouseButton.Back => (0x0080u, 1),
            MouseButton.Forward => (0x0080u, 2),
            _ => (0x0002u, 0),
        };
        return Mouse(up ? down << 1 : down, data: data);
    }

    /// <summary>Scrolls by whole notches; positive is up (or right with <paramref name="horizontal"/>).</summary>
    public static void Scroll(int notches, bool horizontal = false) =>
        Send([Mouse(horizontal ? 0x1000u : 0x0800u, data: notches * 120)]);

    public static void MoveBy(int dx, int dy) => Send([Mouse(0x0001u, dx, dy)]);

    public static void MoveTo(int x, int y)
    {
        if (OperatingSystem.IsWindows())
            SetCursorPos(x, y);
        else if (OperatingSystem.IsLinux())
            LinuxInput.Shared.Send([new(StepKind.MoveTo, x, y)]);
    }

    private static Input Mouse(uint flags, int dx = 0, int dy = 0, int data = 0) => new()
    {
        Type = 0,
        Data = new InputUnion { Mouse = new MouseInput { X = dx, Y = dy, MouseData = unchecked((uint)data), Flags = flags, ExtraInfo = OwnMark } },
    };

    private static Input Scan(ushort vk, bool up)
    {
        var scan = OperatingSystem.IsWindows() ? (ushort)MapVirtualKeyW(vk, 0) : vk;
        return new Input
        {
            Type = InputKeyboard,
            Data = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    ScanCode = scan,
                    Flags = KeyEventFScanCode | (up ? KeyEventFKeyUp : 0) | (Extended.Contains(vk) ? KeyEventFExtendedKey : 0),
                },
            },
        };
    }

    public static void Tap(ushort vk, int times = 1)
    {
        var inputs = new List<Input>();
        for (var i = 0; i < times; i++)
        {
            inputs.Add(Key(vk, up: false));
            inputs.Add(Key(vk, up: true));
        }
        Send(inputs);
    }

    /// <summary>Types text as Unicode characters, independent of the keyboard layout.</summary>
    public static void Type(string text)
    {
        if (OperatingSystem.IsLinux())
        {
            if (text.Length > 0)
                LinuxInput.Shared.Send([.. LinuxInput.Write(text)]);
            return;
        }
        var inputs = new List<Input>();
        foreach (var ch in text)
        {
            inputs.Add(Unicode(ch, up: false));
            inputs.Add(Unicode(ch, up: true));
        }
        Send(inputs);
    }

    private static void Send(List<Input> inputs)
    {
        if (inputs.Count == 0)
            return;
        if (OperatingSystem.IsLinux())
            LinuxInput.Shared.Send([.. inputs.Select(ForLinux)]);
        if (!OperatingSystem.IsWindows())
            return;
        var array = inputs.ToArray();
        if (SendInput((uint)array.Length, array, Marshal.SizeOf<Input>()) != array.Length)
            throw new InvalidOperationException(T($"SendInput was blocked (error {Marshal.GetLastWin32Error()}). Is an elevated window focused?", $"Windows hat die Eingabe blockiert (Fehler {Marshal.GetLastWin32Error()}). Ist ein Fenster mit Administratorrechten vorne?"));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static InputStep ForLinux(Input input)
    {
        if (input.Type == InputKeyboard)
        {
            var key = input.Data.Keyboard;
            // Off Windows, Scan leaves the key itself in place of the scan code.
            var byPlace = (key.Flags & KeyEventFScanCode) != 0;
            return LinuxInput.Press(byPlace ? key.ScanCode : key.VirtualKey, (key.Flags & KeyEventFKeyUp) == 0, byPlace);
        }
        var mouse = input.Data.Mouse;
        var data = unchecked((int)mouse.MouseData);
        return mouse.Flags switch
        {
            0x0001 => new(StepKind.MoveBy, mouse.X, mouse.Y),
            0x0800 => new(StepKind.Wheel, -data / 120), // Linux counts down as positive
            0x1000 => new(StepKind.Wheel, 0, data / 120),
            0x0002 or 0x0004 => new(StepKind.Button, 0x110, Down: mouse.Flags == 0x0002),
            0x0008 or 0x0010 => new(StepKind.Button, 0x111, Down: mouse.Flags == 0x0008),
            0x0020 or 0x0040 => new(StepKind.Button, 0x112, Down: mouse.Flags == 0x0020),
            _ => new(StepKind.Button, data == 2 ? 0x114 : 0x113, Down: mouse.Flags == 0x0080),
        };
    }

    private const uint InputKeyboard = 1, KeyEventFExtendedKey = 0x1, KeyEventFKeyUp = 0x2, KeyEventFUnicode = 0x4, KeyEventFScanCode = 0x8;

    private static Input Key(ushort vk, bool up) => new()
    {
        Type = InputKeyboard,
        Data = new InputUnion
        {
            Keyboard = new KeyboardInput
            {
                VirtualKey = vk,
                Flags = (up ? KeyEventFKeyUp : 0) | (Extended.Contains(vk) || vk is >= 0xAD and <= 0xB7 ? KeyEventFExtendedKey : 0),
            },
        },
    };

    private static Input Unicode(char ch, bool up) => new()
    {
        Type = InputKeyboard,
        Data = new InputUnion { Keyboard = new KeyboardInput { ScanCode = ch, Flags = KeyEventFUnicode | (up ? KeyEventFKeyUp : 0) } },
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    // The union must be as large as MOUSEINPUT, or SendInput rejects the cbSize.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);
}
