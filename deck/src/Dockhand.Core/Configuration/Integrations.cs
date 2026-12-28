using Dockhand.Core.Connect;
using Dockhand.Core.Popups;
using SkiaSharp;

namespace Dockhand.Core.Configuration;

/// <summary>
/// Something the user can turn off as a whole, such as Toggl: the actions, kinds of menus, Glance cards and
/// services that belong to it. Connected apps don't need one; they are <see cref="Integrations.OfApp"/>.
/// </summary>
public sealed record Integration(string Id, string Name, string About, string Icon, SKColor Color)
{
    public string Name { get => Texts.Of(field); init; } = Name;
    public string About { get => Texts.Of(field); init; } = About;
    public IReadOnlyList<string> Actions { get; init; } = [];
    public IReadOnlyList<string> Menus { get; init; } = [];
    public IReadOnlyList<string> Cards { get; init; } = [];
    public IReadOnlyList<Type> Services { get; init; } = [];
}

/// <summary>
/// Knows which integrations are off (<see cref="Profile.Off"/>). What is off isn't offered, does nothing when
/// pressed and its services don't run, but everything set up with it stays in the profile.
/// </summary>
public sealed class Integrations(IEnumerable<Integration> builtIn)
{
    private const string AppPrefix = "app:";

    private readonly object _gate = new();
    private HashSet<string> _off = new(StringComparer.OrdinalIgnoreCase);
    private Func<IReadOnlyCollection<string>?>? _source;

    /// <summary>The ones that come with Dockhand, in the order they were added.</summary>
    public IReadOnlyList<Integration> BuiltIn { get; } = [.. builtIn];

    /// <summary>Raised by <see cref="Use"/> when something was turned on or off.</summary>
    public event Action? Changed;

    /// <summary>What a connected app is called in <see cref="Profile.Off"/>.</summary>
    public static string OfApp(string app) => AppPrefix + app;

    public void Use(IReadOnlyCollection<string>? off)
    {
        var now = new HashSet<string>(off ?? [], StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            if (now.SetEquals(_off))
                return;
            _off = now;
        }
        Changed?.Invoke();
    }

    /// <summary>For the editor: asks every time, so that an undo counts at once.</summary>
    public void Follow(Func<IReadOnlyCollection<string>?> off) => _source = off;

    public bool IsOff(string integration)
    {
        if (_source is { } source)
            return source()?.Contains(integration, StringComparer.OrdinalIgnoreCase) == true;
        lock (_gate)
            return _off.Contains(integration);
    }

    private static bool Has(IReadOnlyList<string> ids, string? id) => id is not null && ids.Contains(id, StringComparer.OrdinalIgnoreCase);

    /// <summary>The integration an action belongs to, or null for those that are always there.</summary>
    public string? OfAction(string? action) => string.IsNullOrEmpty(action) ? null
        : ConnectCatalog.Split(action) is { App: var app } ? OfApp(app) : BuiltIn.FirstOrDefault(i => Has(i.Actions, action))?.Id;

    /// <summary>The built-in integration an action belongs to; null for a connected app's.</summary>
    public Integration? BuiltInOf(string action) => BuiltIn.FirstOrDefault(i => i.Id == OfAction(action));

    public string? OfMenu(DeckMenu? menu) => menu is null ? null
        : menu.Show == "app" ? menu.Source?.Split('/')[0] is { Length: > 0 } app ? OfApp(app) : null
        : BuiltIn.FirstOrDefault(i => Has(i.Menus, menu.Show))?.Id;

    public string? OfCard(string card) => BuiltIn.FirstOrDefault(i => Has(i.Cards, card))?.Id;

    /// <summary>What a press does belongs to this one: the menu it opens, else the action.</summary>
    public string? OfPress(string? action, string? menu, Profile? profile) => menu is null ? OfAction(action) : OfMenu(profile?.FindMenu(menu));

    public bool IsActionOff(string? action) => OfAction(action) is { } id && IsOff(id);
    public bool IsMenuOff(DeckMenu? menu) => OfMenu(menu) is { } id && IsOff(id);
    public bool IsCardOff(string card) => OfCard(card) is { } id && IsOff(id);
    public bool IsPressOff(string? action, string? menu, Profile? profile) => OfPress(action, menu, profile) is { } id && IsOff(id);
    public bool IsServiceOff(Type service) => BuiltIn.Any(i => i.Services.Contains(service) && IsOff(i.Id));

    /// <summary>
    /// A control without the parts that are off, as long as something else is left on it: a double or long press,
    /// a picture that isn't the action's own, entries of a carousel. If the press itself is off, it stays, and the
    /// deck shows it dimmed.
    /// </summary>
    public Slot? Trim(Slot? slot, Profile profile)
    {
        bool Off(ExtraPress? press) => press is not null && IsPressOff(press.Action, press.Menu, profile);
        if (slot is null)
            return null;
        if (KeyCarousel.Of(slot) is { } carousel)
        {
            bool Shows(Slot? item) => item is not null && !IsPressOff(item.Action, item.Menu, profile);
            if (carousel.Items.Count > 0 && !carousel.Items.All(Shows))
            {
                slot = slot.Copy();
                if (carousel.Items.Any(Shows))
                    slot.Carousel = new KeyCarousel { Items = [.. carousel.Items.Where(Shows)], Seconds = carousel.Seconds, Turn = carousel.Turn, Attention = carousel.Attention };
                else if (carousel.SlotsOn(slot) is { Count: > 0 } all)
                    slot = all[0]; // nothing to take turns with: one dimmed key says it all
            }
        }
        var display = slot.Display is { Action.Length: > 0 } shown && IsActionOff(shown.Action)
            && (slot.Action.Length > 0 || slot.Menu is not null) && !IsPressOff(slot.Action, slot.Menu, profile);
        if (!Off(slot.Double) && !Off(slot.Long) && !display)
            return slot;
        slot = slot.Copy();
        if (Off(slot.Double))
            slot.Double = null;
        if (Off(slot.Long))
            slot.Long = null;
        if (display)
            slot.Display = null;
        return slot.IsEmpty ? null : slot;
    }

    // ---- where it is used ----

    /// <summary>
    /// The controls that show or do something of this integration. Menus and Glance cards don't count: they
    /// leave it out while it is off, so there is nothing to decide about.
    /// </summary>
    public IReadOnlyList<(string Page, Dockhand.Device.Control Control)> UsesOf(string integration, Profile profile, int columns = 3) =>
        [.. from page in profile.Pages
            from list in new (Dockhand.Device.ControlType Type, List<Slot?> Slots)[] { (Dockhand.Device.ControlType.Key, page.Value.Keys), (Dockhand.Device.ControlType.Button, page.Value.Buttons), (Dockhand.Device.ControlType.Knob, page.Value.Knobs) }
            // A group can make keys do something that have nothing of their own.
            from item in list.Slots.Concat(Enumerable.Repeat<Slot?>(null, list.Type == Dockhand.Device.ControlType.Key && page.Value.Groups is { Count: > 0 } ? 32 : 0)).Index()
            let control = new Dockhand.Device.Control(list.Type, item.Index)
            where (item.Item is { } slot && Uses(integration, slot, profile))
                || (list.Type == Dockhand.Device.ControlType.Key && GroupSlots(page.Value, item.Index, columns).Any(s => Uses(integration, s, profile)))
            select (page.Key, control)];

    private bool Uses(string integration, Slot slot, Profile profile)
    {
        bool Is(string? id) => string.Equals(id, integration, StringComparison.OrdinalIgnoreCase);
        return Is(OfAction(slot.Action)) || (slot.Menu is not null && Is(OfMenu(profile.FindMenu(slot.Menu)))) || Is(OfAction(slot.Display?.Action))
            || slot.Extras.Any(e => Is(OfPress(e.Action, e.Menu, profile))) || slot.Carousel?.Items.Any(i => i is not null && Uses(integration, i, profile)) == true;
    }

    /// <summary>What a group's pictures make one of its keys do.</summary>
    private static IEnumerable<Slot> GroupSlots(Page page, int key, int columns) =>
        page.Pad is null && page.GroupOf(key, columns) is { } member
            ? member.Group.Pictures.Select(p => p.ActionOf(member.Row * member.Group.Columns + member.Column)).OfType<Slot>() : [];

    /// <summary>Takes the integration off every control of <see cref="UsesOf"/>; what else a control does stays.</summary>
    public void RemoveFrom(string integration, Profile profile)
    {
        bool Is(string? id) => string.Equals(id, integration, StringComparison.OrdinalIgnoreCase);
        Slot? Without(Slot? slot)
        {
            if (slot is null || !Uses(integration, slot, profile))
                return slot;
            slot = slot.Copy();
            if (slot.Menu is not null && Is(OfMenu(profile.FindMenu(slot.Menu))))
                slot.Menu = null;
            if (Is(OfAction(slot.Action)))
                (slot.Action, slot.Settings, slot.Title, slot.Live) = ("", null, slot.Menu is null ? null : slot.Title, null);
            if (Is(OfAction(slot.Display?.Action)))
                slot.Display = null;
            if (slot.Double is { } twice && Is(OfPress(twice.Action, twice.Menu, profile)))
                slot.Double = null;
            if (slot.Long is { } hold && Is(OfPress(hold.Action, hold.Menu, profile)))
                slot.Long = null;
            if (slot.Carousel is { } carousel)
            {
                List<Slot> left = [.. carousel.Items.Select(Without).OfType<Slot>()];
                if (left.Count == 0 && KeyCarousel.Of(slot) is not null)
                    slot.Action = "";
                slot.Carousel = left.Count == 0 ? null : new KeyCarousel { Items = left, Seconds = carousel.Seconds, Turn = carousel.Turn, Attention = carousel.Attention };
            }
            // A pad's key keeps the shortcut it sends.
            return slot.IsEmpty && slot is { Chord: null, TurnLeft: null, TurnRight: null } ? null : slot;
        }
        foreach (var page in profile.Pages.Values)
        {
            foreach (var list in new[] { page.Keys, page.Buttons, page.Knobs })
            {
                for (var i = 0; i < list.Count; i++)
                    list[i] = Without(list[i]);
                while (list.Count > 0 && list[^1] is null)
                    list.RemoveAt(list.Count - 1);
            }
            foreach (var group in page.Groups ?? [])
            {
                var pictures = group.Pictures;
                foreach (var picture in pictures.Where(p => p.Actions is not null))
                {
                    List<Slot?> left = [.. picture.Actions!.Select(Without)];
                    // Without any left, the keys do their own again.
                    (picture.Press, picture.Actions) = left.All(s => s is null) ? (null, null) : (picture.Press, left);
                }
                group.SetPictures(pictures);
            }
        }
    }
}
