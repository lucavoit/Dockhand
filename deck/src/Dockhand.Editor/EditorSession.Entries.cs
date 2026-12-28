using System.Text.Json;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rings;
using Dockhand.Core.Runtime;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>Where an entry of a menu stands: its place in the list, or in the fan of the entry <paramref name="Fan"/>.</summary>
public readonly record struct EntryPlace(int Index, int Fan = -1);

/// <summary>The entries of your own menus with their fans, and what opens a menu besides the deck.</summary>
public sealed partial class EditorSession
{
    /// <summary>The fan that takes the tiles that are clicked, or -1 for the menu itself.</summary>
    public int FillingFan { get; private set; } = -1;

    /// <summary>The fan whose entries are shown in the list, or -1. A fan that takes tiles is always shown.</summary>
    public int OpenFan { get; private set; } = -1;

    public void FillFan(int entry)
    {
        FillingFan = MenuOf(EditingMenu)?.Entries?.ElementAtOrDefault(entry)?.Fan is null ? -1 : entry;
        if (FillingFan >= 0)
            OpenFan = FillingFan;
        Changed?.Invoke();
    }

    /// <summary>Shows the entries of a fan in the list, or with -1 those of none.</summary>
    public void ShowFan(int entry)
    {
        var filled = FillingFan;
        OpenFan = entry;
        if (FillingFan != entry)
            FillingFan = -1;
        if (filled != FillingFan)
            Changed?.Invoke(); // the shelf says where a tile goes
    }

    /// <summary>The entries of a menu, or with null those of the selected key's carousel.</summary>
    public IReadOnlyList<Slot> EntriesOf(string? menu) => (menu is null ? CarouselOf(Selected)?.Items : MenuOf(menu)?.Entries) ?? [];

    public Slot? EntryAt(string? menu, EntryPlace place) =>
        ListOf(EntriesOf(menu), place.Fan)?.ElementAtOrDefault(place.Index);

    private static IReadOnlyList<Slot>? ListOf(IReadOnlyList<Slot> entries, int fan) => fan < 0 ? entries : entries.ElementAtOrDefault(fan)?.Fan;

    /// <summary>
    /// Changes the entries of a menu. The edit gets copies, so that undo keeps the old ones. Returns where
    /// <paramref name="follow"/> stands afterwards, or null if it is gone.
    /// </summary>
    public EntryPlace? ChangeEntries(string? menu, Action<List<Slot>> edit, string? field = null, EntryPlace? follow = null)
    {
        List<Slot> entries = [.. EntriesOf(menu).Select(CopyOf)];
        var followed = follow is { } place ? ListOf(entries, place.Fan)?.ElementAtOrDefault(place.Index) : null;
        var filling = menu is not null && EditingMenu == menu ? entries.ElementAtOrDefault(FillingFan) : null;
        var open = menu is not null && EditingMenu == menu ? entries.ElementAtOrDefault(OpenFan) : null;
        edit(entries);
        if (open is not null)
            OpenFan = entries.IndexOf(open);
        if (filling is not null)
            FillingFan = entries.IndexOf(filling);
        if (menu is null)
            ChangeCarousel(Selected, c => c.Items = entries, field);
        else
            ChangeMenu(menu, m => m with { Entries = entries.Count == 0 ? null : entries }, field);
        return followed is null ? null : PlaceOf(entries, followed);
    }

    private static EntryPlace? PlaceOf(List<Slot> entries, Slot entry)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (ReferenceEquals(entries[i], entry))
                return new EntryPlace(i);
            if (entries[i].Fan?.IndexOf(entry) is >= 0 and var inside)
                return new EntryPlace(inside, i);
        }
        return null;
    }

    private static Slot CopyOf(Slot entry) => JsonSerializer.Deserialize<Slot>(JsonSerializer.Serialize(entry, ProfileJson.Options), ProfileJson.Options)!;

    public EntryPlace? ChangeEntry(string? menu, EntryPlace place, Action<Slot> edit, string? field = null) =>
        ChangeEntries(menu, l => edit(ListOf(l, place.Fan)![place.Index]), field, place);

    /// <summary>Adds an entry before <paramref name="place"/>, or at the end of its list. A fan never goes into another one.</summary>
    public EntryPlace AddEntry(string? menu, EntryPlace place, Slot entry)
    {
        if (entry.Action.Length > 0)
            Used(entry.Action);
        ChangeEntries(menu, l => Insert(l, place, entry));
        return PlaceOf([.. EntriesOf(menu)], entry) ?? place;
    }

    /// <summary>Moves an entry before another place, also into a fan or out of it. <paramref name="follow"/> is as for <see cref="ChangeEntries"/>.</summary>
    public EntryPlace? MoveEntry(string? menu, EntryPlace from, EntryPlace before, EntryPlace? follow = null) => ChangeEntries(menu, l =>
    {
        var source = from.Fan < 0 ? l : l[from.Fan].Fan!;
        var moved = source[from.Index];
        if (before.Fan == from.Fan && before.Index > from.Index)
            before = before with { Index = before.Index - 1 };
        var fan = before.Fan < 0 || moved.Fan is not null ? null : l[before.Fan].Fan;
        if (moved.Fan is not null && before.Fan >= 0)
            before = new EntryPlace(before.Fan + 1 - (from.Index <= before.Fan ? 1 : 0)); // beside that fan
        source.RemoveAt(from.Index);
        var target = fan ?? l;
        target.Insert(Math.Clamp(before.Index, 0, target.Count), moved);
    }, follow: follow);

    private static void Insert(List<Slot> entries, EntryPlace place, Slot entry)
    {
        var fan = entry.Fan is null ? entries.ElementAtOrDefault(place.Fan)?.Fan : null;
        var target = fan ?? entries;
        target.Insert(Math.Clamp(fan is null && place.Fan >= 0 ? place.Fan + 1 : place.Index, 0, target.Count), entry);
    }

    // ---- what opens it ----

    /// <summary>The menu that opens in every program without one of its own.</summary>
    public string EverywhereMenu => Document.Profile.Menus.First(m => m.Value.Preset == ReadyMadeMenus.Everywhere).Key;

    /// <summary>Sets the programs a menu opens in, in place of the one for everywhere. A program has one, so it is taken off any other.</summary>
    public void SetMenuApps(string name, IEnumerable<string> apps)
    {
        List<string> list = [.. apps.Select(a => a.Trim()).Where(a => a.Length > 0).DistinctBy(DeckRuntime.AppKey)];
        var keys = list.Select(DeckRuntime.AppKey).ToHashSet();
        Document.Edit(p =>
        {
            foreach (var (other, menu) in p.Menus.ToList())
            {
                IReadOnlyList<string>? now = string.Equals(other, name, StringComparison.OrdinalIgnoreCase) ? list : menu.Apps?.Where(a => !keys.Contains(DeckRuntime.AppKey(a))).ToList();
                if (now is not null)
                    p.Menus[other] = menu with { Apps = now.Count == 0 ? null : now };
            }
        }, mergeKey: null);
        Changed?.Invoke();
    }

    /// <summary>Why this can't open a menu, or null. <paramref name="except"/> is the place in the menu's list it would take.</summary>
    public string? WhyNotOpener(string menu, RingInput input, int except = -1)
    {
        if (!input.IsAllowed)
            return T("The left button alone is needed for clicking. Hold Ctrl, Alt or Shift with it.", "Die linke Taste allein brauchst du zum Klicken. Halte Strg, Alt oder Umschalt dazu.");
        if (input.Key is { } key)
        {
            if (key.Length == 1 || key is "Space" or "Enter" or "Tab" or "Backspace" or "Delete" or "Left" or "Right" or "Up" or "Down" or "Home" or "End" or "PageUp" or "PageDown")
            {
                if ((input.Modifiers & ~RingModifiers.Shift) == 0)
                    return T("You need this key for typing. Hold Ctrl, Alt or Win with it.", "Diese Taste brauchst du zum Tippen. Halte Strg, Alt oder Win dazu.");
            }
            if (FormPanel.Problem(input.ToString()) is { } unknown)
                return unknown;
        }
        var text = input.ToString();
        bool Same(string? other) => RingInput.TryParse(other, out var parsed) && string.Equals(parsed.Value.ToString(), text, StringComparison.OrdinalIgnoreCase);
        foreach (var (other, set) in Document.Profile.Menus)
        {
            var own = string.Equals(other, menu, StringComparison.OrdinalIgnoreCase);
            if ((set.OpenWith ?? []).Where((_, i) => !own || i != except).Any(t => Same(t.Input)))
                return own ? T("This already opens this menu.", "Das öffnet dieses Menü schon.") : T($"This already opens \u201C{other}\u201D.", $"Das öffnet schon „{other}“.");
        }
        if (Same((Document.Profile.Popup ?? new PopupSettings()).Hotkey))
            return T("This shortcut opens the on-screen deck.", "Dieses Tastenkürzel öffnet das Deck am Bildschirm.");
        if (Document.Profile.AllInputs().Any(i => Same(i.Chord)))
            return T("This shortcut belongs to a key of a pad.", "Dieses Tastenkürzel gehört zu einer Taste eines Pads.");
        return null;
    }

    /// <summary>Adds a way to open a menu, or changes the one at <paramref name="index"/>. Returns why not, or null.</summary>
    public string? SetOpener(string menu, int index, RingInput input)
    {
        if (WhyNotOpener(menu, input, index) is { } no)
            return no;
        ChangeOpeners(menu, l =>
        {
            if (index >= 0 && index < l.Count)
                l[index] = l[index] with { Input = input.ToString() };
            else
                l.Add(new MenuTrigger { Input = input.ToString(), How = input.IsMouse ? MenuTrigger.Hold : MenuTrigger.Press });
        });
        return null;
    }

    /// <summary>Takes a menu off a control, whichever of its presses opens it. The rest of the control stays.</summary>
    public void RemoveOpener(string menu, string page, Dockhand.Device.Control control)
    {
        if (Document.Get(page, control) is not { } old)
            return;
        var slot = Clone(old);
        bool Opens(string? other) => string.Equals(other, menu, StringComparison.OrdinalIgnoreCase);
        if (Opens(slot.Menu))
            slot.Menu = null;
        if (Opens(slot.Double?.Menu))
            slot.Double = null;
        if (Opens(slot.Long?.Menu))
            slot.Long = null;
        Document.Set(page, control, slot is { IsEmpty: true, Chord: null, TurnLeft: null, TurnRight: null } ? null : slot);
        Changed?.Invoke();
    }

    public void ChangeOpeners(string menu, Action<List<MenuTrigger>> edit) => ChangeMenu(menu, m =>
    {
        List<MenuTrigger> list = [.. m.OpenWith ?? []];
        edit(list);
        return m with { OpenWith = list.Count == 0 ? null : list };
    });
}
