using Dockhand.Core.Configuration;
using Dockhand.Device;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>Extra pads: pages with a shape of their own, whose keys have no screen and answer to a shortcut.</summary>
public sealed partial class EditorSession
{
    /// <summary>The shape of the page in view when it is a pad's, else null.</summary>
    public PadShape? PadShape => Document.Profile.Pages.GetValueOrDefault(Page)?.Pad;

    public bool OnPad => PadShape is not null;

    /// <summary>Whether a control shows a picture here: only the deck's keys do, not a pad's.</summary>
    public bool HasScreen(Control control) => control.HasDisplay && !OnPad;

    public string AddPad()
    {
        var name = Document.AddPad();
        SelectPage(name);
        return name;
    }

    public void SetPadShape(int rows, int columns, int knobs)
    {
        if (PadShape is not { } shape)
            return;
        Document.SetPadShape(Page, rows, columns, knobs);
        if ((Selected.Type == ControlType.Key && Selected.Index >= shape.KeyCount) || (Selected.Type == ControlType.Knob && Selected.Index >= shape.Knobs))
            Selected = Control.Key(0);
        Revision++;
        Changed?.Invoke();
    }

    /// <summary>A pad's knobs are only numbered: which one is big or on the left is up to the pad.</summary>
    public static string PadName(Control control) => $"{(control.Type == ControlType.Knob ? T("Knob", "Regler") : T("Key", "Taste"))} {control.Index + 1}";

    /// <summary>All keys and knobs of the pad in view with what each can send, in the order they are recorded.</summary>
    public IReadOnlyList<(Control Control, string Kind)> PadInputs => PadShape is not { } shape ? [] :
    [
        .. Enumerable.Range(0, shape.KeyCount).Select(i => (Control.Key(i), InputBinding.Press)),
        .. Enumerable.Range(0, shape.Knobs).SelectMany(i => new[] { (Control.Knob(i), InputBinding.TurnLeft), (Control.Knob(i), InputBinding.TurnRight), (Control.Knob(i), InputBinding.Press) }),
    ];

    public string? ChordOf(Control control, string kind) => SlotOf(control) is not { } slot ? null
        : kind == InputBinding.TurnLeft ? slot.TurnLeft : kind == InputBinding.TurnRight ? slot.TurnRight : slot.Chord;

    /// <summary>The input of the pad that is being recorded, as its place in <see cref="PadInputs"/>, or -1.</summary>
    public int Recording { get; private set; } = -1;

    /// <summary>
    /// Records the pad from its first input without a shortcut. When all have one it starts over: the old ones are
    /// forgotten first, since Windows keeps a shortcut in use from reaching the editor.
    /// </summary>
    public void RecordPad()
    {
        var first = PadInputs.ToList().FindIndex(i => ChordOf(i.Control, i.Kind) is null);
        if (first < 0)
        {
            Document.ForgetChords(Page);
            first = 0;
        }
        RecordAt(first);
    }

    public void StopRecording() => RecordAt(-1);

    /// <summary>Goes on with the next input without a shortcut, or ends after the last one.</summary>
    public void RecordNext()
    {
        var inputs = PadInputs;
        var next = Recording + 1;
        while (next < inputs.Count && ChordOf(inputs[next].Control, inputs[next].Kind) is not null)
            next++;
        RecordAt(next < inputs.Count ? next : -1);
    }

    private void RecordAt(int input)
    {
        Recording = input;
        if (input >= 0)
            Selected = PadInputs[input].Control;
        Revision++;
        Changed?.Invoke();
    }

    /// <summary>Gives the shortcut to the input that is being recorded and goes on. Returns why it can't have it, or null.</summary>
    public string? Record(string chord)
    {
        if (Recording < 0 || Recording >= PadInputs.Count)
            return null;
        if (WhyNotChord(chord) is { } no)
            return no;
        var (control, kind) = PadInputs[Recording];
        SetChord(control, kind, chord);
        RecordNext();
        return null;
    }

    /// <summary>Why a shortcut can't press a key of the deck ("Other inputs"), or null. <paramref name="own"/> is the one the row has now.</summary>
    internal string? WhyNotInput(string chord, string? own, IEnumerable<string?> others)
    {
        bool Same(string? other) => string.Equals(other?.Replace(" ", ""), chord, StringComparison.OrdinalIgnoreCase);
        if (Same(own))
            return null;
        var parts = chord.Split('+');
        // Volume and media keys may be taken: that is what a USB knob sends.
        if (!parts.SkipLast(1).Any(p => p is "Ctrl" or "Alt" or "Win") && !IsHighF(parts[^1]) && !parts[^1].StartsWith("Volume", StringComparison.Ordinal) && !parts[^1].StartsWith("Media", StringComparison.Ordinal))
            return T($"That sent {chord}, which your keyboard needs too. Set the device to something like Ctrl+Alt+Shift+F12, then press it again.", $"Das hat {Keys(chord)} gesendet, und das braucht deine Tastatur auch. Stell das Gerät auf etwas wie Strg+Alt+Umschalt+F12 und drück noch einmal.");
        return others.Any(Same) || IsTaken(Same)
            ? T($"{chord} is in use in Dockhand already. Press another one.", $"{Keys(chord)} wird in Dockhand schon verwendet. Drück ein anderes.") : null;
    }

    private static bool IsHighF(string key) => key[0] == 'F' && int.TryParse(key[1..], out var f) && f >= 13;

    private bool IsTaken(Func<string?, bool> same) =>
        same((Document.Profile.Popup ?? new PopupSettings()).Hotkey) || Document.Profile.AllInputs().Any(i => same(i.Chord)) || Document.Profile.Menus.Values.Any(m => (m.OpenWith ?? []).Any(t => same(t.Input)));

    private string? WhyNotChord(string chord)
    {
        var parts = chord.Split('+');
        // Windows takes the shortcut away from every other app, so a plain letter would be gone from the keyboard.
        if (!parts.SkipLast(1).Any(p => p is "Ctrl" or "Alt" or "Win") && !IsHighF(parts[^1]))
            return T($"That sent {chord}, which your keyboard needs too. Set this key of the pad to something like Ctrl+Alt+Shift+F12, then press it again.", $"Das hat {Keys(chord)} gesendet, und das braucht deine Tastatur auch. Stell diese Taste des Pads auf etwas wie Strg+Alt+Umschalt+F12 und drück sie noch einmal.");
        bool Same(string? other) => string.Equals(other?.Replace(" ", ""), chord, StringComparison.OrdinalIgnoreCase);
        foreach (var (control, kind) in PadInputs)
            if (Same(ChordOf(control, kind)))
                return T($"{chord} already belongs to {PadName(control).ToLowerInvariant()} of this pad. Press the one that is lit, or set it to another shortcut.", $"{Keys(chord)} gehört schon zu {PadName(control)} dieses Pads. Drück die Taste, die leuchtet, oder stell sie auf ein anderes Tastenkürzel.");
        return IsTaken(Same)
            ? T($"{chord} is in use in Dockhand already. Set this key of the pad to another shortcut, then press it again.", $"{Keys(chord)} wird in Dockhand schon verwendet. Stell diese Taste des Pads auf ein anderes Tastenkürzel und drück sie noch einmal.") : null;
    }

    /// <summary>Sets the shortcut the pad sends for a control: <paramref name="kind"/> is press, turnLeft or turnRight.</summary>
    public void SetChord(Control control, string kind, string? chord)
    {
        if (!OnPad)
            return;
        chord = string.IsNullOrWhiteSpace(chord) ? null : chord.Trim();
        var slot = SlotOf(control) is { } old ? Clone(old) : new Slot();
        var before = (slot.Chord, slot.TurnLeft, slot.TurnRight);
        switch (kind)
        {
            case InputBinding.TurnLeft: slot.TurnLeft = chord; break;
            case InputBinding.TurnRight: slot.TurnRight = chord; break;
            default: slot.Chord = chord; break;
        }
        if (before == (slot.Chord, slot.TurnLeft, slot.TurnRight))
            return;
        var empty = slot is { Action.Length: 0, Menu: null, Display: null, Chord: null, TurnLeft: null, TurnRight: null };
        Document.Set(Page, control, empty ? null : slot, $"chord {Page} {control} {kind}");
        Changed?.Invoke();
    }
}
