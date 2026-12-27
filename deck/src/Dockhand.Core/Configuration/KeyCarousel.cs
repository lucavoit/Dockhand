using System.Text.Json;
using System.Text.Json.Serialization;
using Dockhand.Core.Rendering;

namespace Dockhand.Core.Configuration;

/// <summary>
/// For a key with the action <see cref="ActionId"/>: the actions that take turns on it. A press runs the
/// one on show.
/// </summary>
public sealed class KeyCarousel
{
    public const string ActionId = "deck.carousel";
    public const int MaxItems = 8, DefaultSeconds = 6;

    /// <summary>What turns it by hand: the big knob, a long press, or nothing.</summary>
    public const string ByKnob = "knob", ByHolding = "long", ByNothing = "none";

    /// <summary>The knob that <see cref="ByKnob"/> means.</summary>
    public const int Knob = 1;

    /// <summary>Each one is an action with its name and settings, as on a key of its own.</summary>
    public List<Slot> Items { get; set; } = [];

    /// <summary>Seconds until the next one shows; 0 = only by hand.</summary>
    public int Seconds { get; set; } = DefaultSeconds;

    public string Turn { get; set; } = ByKnob;

    /// <summary>An action whose state pulses, such as a finished countdown, comes to the front and stays until a press.</summary>
    public bool Attention { get; set; } = true;

    internal string Fingerprint => JsonSerializer.Serialize(this, ProfileJson.Options);

    /// <summary>The carousel of a slot, or null if its action is another one.</summary>
    public static KeyCarousel? Of(Slot? slot) =>
        slot is not null && string.Equals(slot.Action, ActionId, StringComparison.OrdinalIgnoreCase) ? slot.Carousel ?? new KeyCarousel() : null;

    /// <summary>
    /// The slots the key takes turns with. The double and long press and the look belong to the key, so all
    /// of them have those. A carousel in a carousel is left out.
    /// </summary>
    public IReadOnlyList<Slot> SlotsOn(Slot key) =>
        [.. Items.Where(i => i is not null && Of(i) is null).Take(MaxItems).Select(i => new Slot
        {
            Action = i.Action, Title = i.Title, Settings = i.Settings, Display = i.Display, Menu = i.Menu, Live = i.Live,
            Style = KeyStyle.Merge(key.Style, i.Style),
            Double = key.Double, Long = key.Long, PressAtOnce = key.PressAtOnce, Marks = key.Marks,
        })];
}
