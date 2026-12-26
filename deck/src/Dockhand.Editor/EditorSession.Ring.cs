using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using Dockhand.Core.Rings;

namespace Dockhand.Editor;

/// <summary>The ring at the mouse pointer: which program's ring is shown, what is open in it, and its edits.</summary>
public sealed partial class EditorSession
{
    private int _ringIndex;

    /// <summary>True while the window shows the ring instead of a page.</summary>
    public bool OnRing { get; private set; }

    /// <summary>True while the sidebar shows what opens the ring, instead of what is on it.</summary>
    public bool RingOpening { get; private set; }

    /// <summary>The slice whose fan is open in the sidebar, or -1 for the ring itself.</summary>
    public int RingFan { get; private set; } = -1;

    /// <summary>The slice or fan entry whose settings are open, or -1.</summary>
    public int RingItem { get; private set; } = -1;

    public RingSettings Ring => Document.Profile.Ring!;

    public int RingIndex => Math.Clamp(_ringIndex, 0, Ring.Rings.Count - 1);

    public AppRing AppRing => Ring.Rings[RingIndex];

    /// <summary>What the sidebar lists: the slices, or the entries of the open fan. Empty while the ring shows a page.</summary>
    public IReadOnlyList<RingSlice> RingItems => ItemsOf(AppRing);

    private List<RingSlice> ItemsOf(AppRing ring) =>
        ring.Page is not null ? [] : ring.Slices.ElementAtOrDefault(RingFan)?.Fan ?? ring.Slices;

    public void SelectRing(int index = -1)
    {
        if (index >= 0 && index != _ringIndex)
            (_ringIndex, RingFan, RingItem, RingOpening) = (index, -1, -1, false);
        LeaveSaver();
        LeaveDeckStyle();
        _tryKeys = false;
        EditingMenu = null;
        OnRing = true;
        CheckRing();
        Changed?.Invoke();
    }

    private void LeaveRing() => OnRing = false;

    /// <summary>Closes what isn't there any more, for example after an undo.</summary>
    private void CheckRing()
    {
        if (AppRing.Page is not null || AppRing.Slices.ElementAtOrDefault(RingFan)?.Fan is null)
            RingFan = -1;
        if (RingItem >= RingItems.Count)
            RingItem = -1;
    }

    public void ShowRingOpening(bool show)
    {
        RingOpening = show;
        Changed?.Invoke();
    }

    /// <summary>Opens the settings of a slice or entry, or closes them with -1.</summary>
    public void OpenRingItem(int index)
    {
        (RingItem, RingOpening) = (index, false);
        Changed?.Invoke();
    }

    /// <summary>Opens a slice of the ring itself, also from inside a fan.</summary>
    public void OpenOnRing(int index)
    {
        RingFan = -1;
        OpenRingItem(index);
    }

    /// <summary>The deck's look without its moving picture, as panels on the PC's screen have it.</summary>
    internal KeyStyle? PanelStyle => DeckStyle?.WithScene(null);

    /// <summary>Goes into the fan of a slice, or back to the ring with -1; the slice stays open then.</summary>
    public void OpenRingFan(int slice, int entry = -1)
    {
        (RingFan, RingItem, RingOpening) = (slice, slice < 0 ? RingFan : entry, false);
        CheckRing();
        Changed?.Invoke();
    }

    /// <summary>Changes the settings all rings share.</summary>
    public void ChangeRing(Action<RingSettings> change, string? mergeKey = null)
    {
        Document.EditRing(change, mergeKey);
        CheckRing();
        Changed?.Invoke();
    }

    /// <summary>Changes the ring in view.</summary>
    public void ChangeAppRing(Action<AppRing> change, string? mergeKey = null)
    {
        var index = RingIndex;
        ChangeRing(r => change(r.Rings[index]), mergeKey is null ? null : $"ring {index} {mergeKey}");
    }

    /// <summary>Changes the slices, or the entries of the open fan. What is open stays open when it moves.</summary>
    public void ChangeRingItems(Action<List<RingSlice>> change, string? mergeKey = null)
    {
        if (AppRing.Page is not null)
            return;
        var open = RingItems.ElementAtOrDefault(RingItem);
        ChangeAppRing(ring =>
        {
            var items = ItemsOf(ring);
            change(items);
            RingItem = open is null ? -1 : items.IndexOf(open);
        }, mergeKey is null ? null : $"{RingFan} {mergeKey}");
    }

    /// <summary>Why nothing can be added to the list in view, or null.</summary>
    public string? RingIsFull => AppRing.Page is not null ? "This ring shows the keys of a page"
        : RingItems.Count(s => !s.Hidden) < RingLimit ? null
        : RingFan < 0 ? $"The ring is full: it holds {RingLimit} slices" : $"The fan is full: it holds {RingLimit} entries";

    private int RingLimit => RingFan < 0 ? RingSettings.MaxSlices : RingSettings.MaxFan;

    /// <summary>True if a slice can go away: fewer than three make no ring.</summary>
    public bool CanTakeRingItem(int index) =>
        RingFan >= 0 || RingItems.ElementAtOrDefault(index)?.Hidden == true || RingItems.Count(s => !s.Hidden) > RingSettings.MinSlices;

    /// <summary>Adds a slice, or an entry to the open fan, and opens it. Returns why not, or null.</summary>
    public string? AddToRing(RingSlice slice, int index = int.MaxValue)
    {
        if (RingIsFull is { } full)
            return full;
        if (slice.Action.Length > 0 && Catalog.ForRing.All(r => r.Id != slice.Action))
            return "This one needs a key of its own";
        if (slice.Action.Length > 0)
            Used(slice.Action);
        ChangeRingItems(items => items.Insert(Math.Clamp(index, 0, items.Count), slice));
        OpenRingItem(RingItems.ToList().IndexOf(slice));
        return null;
    }

    /// <summary>Adds an empty fan and goes into it.</summary>
    public string? AddRingFan()
    {
        if (RingFan >= 0)
            return "A fan can't open another one";
        if (AddToRing(new RingSlice { Name = "More", Icon = "ellipsis", Fan = [] }) is { } no)
            return no;
        OpenRingFan(RingItem);
        return null;
    }

    /// <summary>Adds a ring for more programs. It starts with the slices of the one for everywhere.</summary>
    public void AddAppRing()
    {
        ChangeRing(r => r.Rings.Add(new AppRing
        {
            Name = r.NewName("New ring"),
            Slices = [.. r.Rings.First(x => x.Kind == AppRing.Everywhere).Slices.Select(Clone)],
        }));
        SelectRing(Ring.Rings.Count - 1);
    }

    private static RingSlice Clone(RingSlice slice) =>
        System.Text.Json.JsonSerializer.Deserialize<RingSlice>(RingSlice.KeyOf(slice), ProfileJson.Options)!;

    /// <summary>Deletes the ring in view. The ready-made ones stay.</summary>
    public void DeleteAppRing()
    {
        if (AppRing.Kind is not null)
            return;
        var index = RingIndex;
        ChangeRing(r => r.Rings.RemoveAt(index));
        SelectRing(Math.Max(0, index - 1));
    }

    /// <summary>Sets the programs of the ring in view. A program has one ring, so it is taken off any other.</summary>
    public void SetRingApps(IEnumerable<string> apps)
    {
        List<string> list = [.. apps.Select(a => a.Trim()).Where(a => a.Length > 0).DistinctBy(Dockhand.Core.Runtime.DeckRuntime.AppKey)];
        var keys = list.Select(Dockhand.Core.Runtime.DeckRuntime.AppKey).ToHashSet();
        var index = RingIndex;
        ChangeRing(r =>
        {
            foreach (var other in r.Rings.Where((_, i) => i != index))
                other.Apps?.RemoveAll(a => keys.Contains(Dockhand.Core.Runtime.DeckRuntime.AppKey(a)));
            r.Rings[index].Apps = list.Count == 0 ? null : list;
        });
    }

    // ---- what opens it ----

    /// <summary>Why this can't open the ring, or null. <paramref name="except"/> is the place in the list it would take.</summary>
    public string? WhyNotOpener(RingInput input, int except = -1)
    {
        if (!input.IsAllowed)
            return "The left button alone is needed for clicking. Hold Ctrl, Alt or Shift with it.";
        if (input.Key is { } key)
        {
            if (key.Length == 1 || key is "Space" or "Enter" or "Tab" or "Backspace" or "Delete" or "Left" or "Right" or "Up" or "Down" or "Home" or "End" or "PageUp" or "PageDown")
            {
                if ((input.Modifiers & ~RingModifiers.Shift) == 0)
                    return "You need this key for typing. Hold Ctrl, Alt or Win with it.";
            }
            if (FormPanel.Problem(input.ToString()) is { } unknown)
                return unknown;
        }
        var text = input.ToString();
        bool Same(string? other) => RingInput.TryParse(other, out var parsed) && string.Equals(parsed.Value.ToString(), text, StringComparison.OrdinalIgnoreCase);
        if (Ring.Open!.Where((_, i) => i != except).Any(t => Same(t.Input)))
            return "This already opens the ring.";
        if (Same((Document.Profile.Popup ?? new PopupSettings()).Hotkey))
            return "This shortcut opens the on-screen deck.";
        if (Document.Profile.AllInputs().Any(i => Same(i.Chord)))
            return "This shortcut belongs to a key of a pad.";
        return null;
    }

    /// <summary>Adds a way to open the ring, or changes the one at <paramref name="index"/>. Returns why not, or null.</summary>
    public string? SetOpener(int index, RingInput input)
    {
        if (WhyNotOpener(input, index) is { } no)
            return no;
        ChangeRing(r =>
        {
            if (r.Open!.ElementAtOrDefault(index) is { } old)
                old.Input = input.ToString();
            else
                r.Open!.Add(new RingTrigger { Input = input.ToString(), How = input.IsMouse ? RingTrigger.Hold : RingTrigger.Press });
        });
        return null;
    }
}
