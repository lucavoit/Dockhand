using System.Diagnostics.CodeAnalysis;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Rings;

[Flags]
public enum RingModifiers { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

public enum RingButton { Left, Right, Middle, Back, Forward }

/// <summary>What opens the ring: a mouse button or a key, each with modifiers. Written "Ctrl+Alt+Space" or "Shift+MiddleClick".</summary>
public readonly record struct RingInput(RingModifiers Modifiers, RingButton? Button, string? Key)
{
    private const string Click = "Click";

    public bool IsMouse => Button is not null;

    /// <summary>The left button alone stays free: without it nothing could be clicked any more.</summary>
    public bool IsAllowed => this is not { Button: RingButton.Left, Modifiers: RingModifiers.None };

    public static bool TryParse(string? text, [NotNullWhen(true)] out RingInput? input)
    {
        input = null;
        var parts = (text ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;
        var modifiers = RingModifiers.None;
        foreach (var part in parts[..^1])
        {
            if (char.IsDigit(part[0]) || !Enum.TryParse<RingModifiers>(part, ignoreCase: true, out var modifier) || modifier is not (RingModifiers.Ctrl or RingModifiers.Alt or RingModifiers.Shift or RingModifiers.Win))
                return false;
            modifiers |= modifier;
        }
        var last = parts[^1];
        if (Enum.TryParse<RingModifiers>(last, ignoreCase: true, out _) && !char.IsDigit(last[0]))
            return false; // only modifiers
        if (last.EndsWith(Click, StringComparison.OrdinalIgnoreCase) && Enum.TryParse<RingButton>(last[..^Click.Length], ignoreCase: true, out var button))
            input = new RingInput(modifiers, button, null);
        else
            input = new RingInput(modifiers, null, last.Length == 1 ? last.ToUpperInvariant() : last);
        return true;
    }

    private IEnumerable<string> Parts(string last)
    {
        var held = Modifiers;
        return new[] { RingModifiers.Ctrl, RingModifiers.Alt, RingModifiers.Shift, RingModifiers.Win }.Where(m => held.HasFlag(m)).Select(m => m.ToString()).Append(last);
    }

    public override string ToString() => string.Join('+', Parts(Button is { } b ? b + Click : Key ?? ""));

    /// <summary>For people: "Ctrl + Right mouse button".</summary>
    public string Describe() => Texts.Keys(string.Join(" + ", Parts(Button is { } b ? T($"{b} mouse button", b switch
    {
        RingButton.Left => "Linke Maustaste", RingButton.Right => "Rechte Maustaste", RingButton.Middle => "Mittlere Maustaste",
        RingButton.Back => "Maustaste Zurück", _ => "Maustaste Vorwärts",
    }) : Key ?? "")));
}
