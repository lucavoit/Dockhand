using System.Text.Json;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Microsoft.Extensions.DependencyInjection;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Popups;

/// <summary>Entries from the profile. Choosing one does what a key with that action does when pressed.</summary>
public class OwnMenu(ActionRegistry registry, IServiceProvider services, ProfileStore? profiles = null) : ChoiceMenu
{
    private List<MenuChoice>? _choices;

    /// <summary>For the editor, whose profile isn't the running one.</summary>
    public Profile? Profile { get; set; }

    protected Profile? Now => Profile ?? profiles?.Current;

    protected override string EmptyText => T("This menu has no entries yet", "Dieses Menü hat noch keine Einträge");

    protected virtual IReadOnlyList<Slot> Offered => Entries;

    protected override IReadOnlyList<MenuChoice> Choices => _choices ??= [.. Offered.Select(On).OfType<Slot>().Where(IsShown).Select(e => ToChoice(e, inFan: false))];

    protected override Func<Task>? Take(int index) => Choices[index].Run;

    /// <summary>Hidden entries and fans without anything in them are left out.</summary>
    public static bool IsShown(Slot entry) => !entry.Hidden && (entry.Fan is null || entry.Fan.Any(IsShownInFan));

    /// <summary>There is one level of fans.</summary>
    public static bool IsShownInFan(Slot entry) => entry is { Hidden: false, Fan: null };

    /// <summary>The entry without what is turned off, or null if it is off itself.</summary>
    private Slot? On(Slot entry)
    {
        bool IsOff(Slot e) => registry.Integrations.IsPressOff(e.Action, e.Menu, Now);
        return IsOff(entry) ? null
            : entry.Fan?.Any(IsOff) == true ? new Slot { Title = entry.Title, Icon = entry.Icon, Color = entry.Color, Hidden = entry.Hidden, Fan = [.. entry.Fan.Where(e => !IsOff(e))] } : entry;
    }

    /// <summary>What opens from an entry: its fan, or the entries of the menu of your own it stands for.</summary>
    private IEnumerable<Slot> FanOf(Slot entry) => entry.Fan
        ?? (Now?.FindMenu(entry.Menu) is { Show: DeckMenu.Own, Entries: { } entries } menu && !ReferenceEquals(entries, Entries) && menu.Preset != ReadyMadeMenus.Everywhere ? entries : []);

    private MenuChoice ToChoice(Slot entry, bool inFan)
    {
        var (face, kind) = ActionFaces.Of(entry, Accent, Now, registry, services);
        var fan = inFan ? [] : FanOf(entry).Select(On).OfType<Slot>().Where(IsShownInFan).Select(e => ToChoice(e, inFan: true)).ToList();
        return new MenuChoice(face.Label, face.Color, () => string.Equals(kind, face.Label, StringComparison.OrdinalIgnoreCase) ? "" : kind, face.Icon)
        {
            Fan = fan, OwnIcon = !string.IsNullOrEmpty(entry.Icon), Now = StateOf(entry),
            Run = fan.Count > 0 ? null : () => Press(entry, face.Label),
        };
    }

    /// <summary>Asks the action for its state, if it has one, e.g. a muted microphone.</summary>
    private Func<ActionNow?>? StateOf(Slot entry)
    {
        if (entry.Menu is not null || registry.Find(entry.Action) is not { } type || type.GetProperty(nameof(DeckAction.StateNow))?.DeclaringType == typeof(DeckAction))
            return null;
        try
        {
            var live = (DeckAction)ActivatorUtilities.CreateInstance(services, type);
            live.Setup(entry.Title, entry.Settings);
            return () => live.StateNow;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null; // the plain face will do
        }
    }
}

/// <summary>The keys of a page, so that the menu follows it.</summary>
public sealed class PageKeysMenu(ActionRegistry registry, IServiceProvider services, ProfileStore? profiles = null) : OwnMenu(registry, services, profiles)
{
    protected override string EmptyText => string.IsNullOrEmpty(Source) ? T("Pick a page in this menu's settings", "Wähl in den Einstellungen dieses Menüs eine Seite") : T($"The page \u201C{Source}\u201D has no keys", $"Die Seite „{Source}“ hat keine Tasten");

    protected override IReadOnlyList<Slot> Offered => Source is { Length: > 0 } page && Now?.Pages.GetValueOrDefault(page) is { } shown
        ? [.. shown.Keys.OfType<Slot>().Where(k => k.Action.Length > 0 || k.Menu is not null)
            .Select(k => k.Menu is null ? k : new Slot { Menu = k.Menu, Title = k.Title })]
        : [];
}
