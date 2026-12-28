using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Device;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>Carousel keys: what takes turns on them, and how.</summary>
public sealed partial class EditorSession
{
    public KeyCarousel? CarouselOf(Control control) => HasScreen(control) ? KeyCarousel.Of(SlotOf(control)) : null;

    /// <summary>True while a tile goes into the selected key's carousel instead of replacing it.</summary>
    public bool FillingCarousel => !OnSaver && !EditingDeckStyle && EditingMenu is null && !OnExtra && CarouselOf(Selected) is not null;

    /// <summary>True while holding the key turns its carousel, so that a long press has something to do already.</summary>
    public bool TurnsByHolding(Control control) => CarouselOf(control) is { Turn: KeyCarousel.ByHolding };

    /// <summary>The key whose carousel the big knob turns on this page: the first one that wants it, or the first key of such a group.</summary>
    public Control? TurnedByKnob => Enumerable.Range(0, Keys).Where(k => GroupOf(k) is { } group
            ? group.More is { Count: > 0 } && (group.Carousel ?? new GroupCarousel()).Turn == KeyCarousel.ByKnob && group.KeyAt(0, 0, DeckColumns) == k
            : CarouselOf(Control.Key(k)) is { Turn: KeyCarousel.ByKnob, Items.Count: > 1 })
        .Select(k => (Control?)Control.Key(k)).FirstOrDefault();

    /// <summary>Why an action can't go into a control's carousel, or null if it can.</summary>
    public string? WhyNotInCarousel(Control control, string actionId) =>
        actionId == KeyCarousel.ActionId ? T("This is a carousel already", "Das ist schon ein Karussell")
        : CarouselOf(control) is { Items.Count: >= KeyCarousel.MaxItems } ? T($"It holds {KeyCarousel.MaxItems} at most", $"Es fasst höchstens {KeyCarousel.MaxItems}")
        : WhyNot(actionId, control);

    public bool AddToCarousel(Control control, int index, string actionId)
    {
        if (CarouselOf(control) is null || WhyNotInCarousel(control, actionId) is not null)
            return false;
        Used(actionId);
        ChangeCarousel(control, c => c.Items.Insert(Math.Clamp(index, 0, c.Items.Count), new Slot { Action = actionId }));
        return true;
    }

    /// <summary>Changes a carousel. Edits of the same <paramref name="field"/> in quick succession are one undo step.</summary>
    public void ChangeCarousel(Control control, Action<KeyCarousel> edit, string? field = null)
    {
        if (CarouselOf(control) is null || SlotOf(control) is not { } old)
            return;
        var slot = Clone(old);
        edit(slot.Carousel ??= new KeyCarousel());
        if (slot.Fingerprint == old.Fingerprint)
            return;
        Document.Set(Page, control, slot, field is null ? null : $"carousel {field} {Page} {control}");
        Changed?.Invoke();
    }

    /// <summary>Makes the slot a carousel. What was on the key becomes its first entry.</summary>
    private void StartCarousel(Slot slot, Control control)
    {
        var first = slot.Action.Length > 0 && WhyNot(slot.Action, control) is null
            ? new Slot { Action = slot.Action, Settings = slot.Settings, Title = slot.Title, Display = slot.Display, Live = slot.Live } : null;
        slot.Carousel = new KeyCarousel { Items = first is null ? [] : [first] };
        (slot.Action, slot.Settings, slot.Title, slot.Display, slot.Live, slot.Menu) = (KeyCarousel.ActionId, null, null, null, null, null);
    }
}
