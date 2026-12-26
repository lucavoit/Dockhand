using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using Dockhand.Core.Rings;
using Dockhand.Device;
using Microsoft.Extensions.DependencyInjection;

namespace Dockhand.Core.Runtime;

/// <summary>What the ring at the mouse pointer needs from the deck.</summary>
public sealed partial class DeckRuntime
{
    public const string RingAction = "deck.ring";

    /// <summary>Stands in for the key that opened a menu; no deck has it.</summary>
    private static readonly Control RingControl = Control.Key(99_999);

    private ActionRing? _ring;

    /// <summary>Not a constructor parameter: the ring needs this class itself.</summary>
    private ActionRing? Ring => _ring ??= _provider.GetService<ActionRing>();

    internal bool IsLocked => _locked;

    /// <summary>The deck's look, for panels on the PC's screen.</summary>
    internal KeyStyle? PanelStyle => DeckStyle?.WithScene(null);

    /// <summary>True if the open ring took the input.</summary>
    private bool RingTakes(InputEvent input, Binding? binding) =>
        Ring?.Handle(input, binding is { Slot: { } slot } && (slot.Action == RingAction || slot.Extras.Any(e => e.Action == RingAction))) == true;

    /// <summary>Does what a key with this action or menu would do.</summary>
    internal async Task RunFromRingAsync(RingSlice slice, string name)
    {
        var (menu, shown) = slice.Menu is { } set ? (set, _profile.FindMenu(set))
            : _registry.Get(slice.Action) is { Menu: { } kind, Placement: not Actions.ActionPlacement.Knob } action ? MenuOfKind(kind, action.DisplayName) : (null, null);
        if (menu is not null)
        {
            var opened = _popups?.Handle(new InputEvent(RingControl, InputKind.Down), menu, shown, DeckStyle);
            _popups?.Handle(new InputEvent(RingControl, InputKind.Up), null, null);
            if (opened != true)
                throw new InvalidOperationException($"The menu \u201C{menu}\u201D can't be opened");
            return;
        }
        if (slice.Action.Length == 0)
            return;
        var failed = false;
        await PressAsync(slice.Action, slice.Settings, ok => failed |= !ok);
        if (failed)
            _popups?.Tell($"{name} failed");
    }
}
