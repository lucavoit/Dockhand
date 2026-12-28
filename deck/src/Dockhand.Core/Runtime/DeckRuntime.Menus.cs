using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using Dockhand.Core.Rings;
using Dockhand.Device;
using Microsoft.Extensions.DependencyInjection;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Runtime;

/// <summary>What menus on the PC's screen need from the deck.</summary>
public sealed partial class DeckRuntime
{
    /// <summary>Stands in for the control that opened a menu, when that was none of the deck's.</summary>
    internal static readonly Control NoControl = Control.Key(99_999);

    private ActionRing? _ring;

    /// <summary>Not a constructor parameter: what it needs needs this class itself.</summary>
    private ActionRing? Ring => _ring ??= _provider.GetService<ActionRing>();

    internal bool IsLocked => _locked;

    /// <summary>The deck's look, for panels on the PC's screen.</summary>
    internal KeyStyle? PanelStyle => DeckStyle?.WithScene(null);

    /// <summary>Does what a key with this menu entry's action or menu would do.</summary>
    internal async Task RunEntryAsync(Slot entry, string name)
    {
        if (Integrations.IsPressOff(entry.Action, entry.Menu, _profile))
            return;
        var (menu, shown) = entry.Menu is { } set ? (set, _profile.FindMenu(set))
            : _registry.Get(entry.Action) is { Menu: { } kind, Placement: not Actions.ActionPlacement.Knob } action ? MenuOfKind(kind, action.DisplayName) : (null, null);
        if (menu is not null)
        {
            if (_popups?.Open(menu, shown) != true)
                throw new InvalidOperationException(T($"The menu \u201C{menu}\u201D can't be opened", $"Das Menü „{menu}“ lässt sich nicht öffnen"));
            return;
        }
        if (entry.Action.Length == 0)
            return;
        var failed = false;
        await PressAsync(entry.Action, entry.Settings, ok => failed |= !ok);
        if (failed)
            _popups?.Tell(T($"{name} failed", $"{name} hat nicht geklappt"));
    }
}
