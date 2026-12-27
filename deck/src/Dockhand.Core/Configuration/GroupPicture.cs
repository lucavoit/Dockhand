using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dockhand.Core.Configuration;

/// <summary>One of the pictures a <see cref="KeyGroup"/> takes turns with, and what a press does while it shows.</summary>
public class GroupPicture
{
    /// <summary>For <see cref="Press"/>: one action on every key, or one for each key. null = the keys' own actions.</summary>
    public const string One = "one", Each = "each";

    public string Show { get; set; } = GroupOptions.ClockKind;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Layout { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Image { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Press { get; set; }

    /// <summary>With <see cref="One"/> the first counts, with <see cref="Each"/> they go by the keys in reading order. A missing one leaves the key its own action.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Slot?>? Actions { get; set; }

    /// <summary>What the key in <paramref name="cell"/> does while this picture shows, or null for its own action.</summary>
    public Slot? ActionOf(int cell) => Press switch
    {
        One => Usable(Actions?.FirstOrDefault()),
        Each => Usable(Actions?.ElementAtOrDefault(cell)),
        _ => null,
    };

    /// <summary>The same as a slot for that key. Its look, its double and long press and its sign belong to the key, whatever shows.</summary>
    public Slot? SlotOn(Slot? key, int cell) => ActionOf(cell) is not { } action ? null : new Slot
    {
        Action = action.Action, Title = action.Title, Settings = action.Settings, Menu = action.Menu,
        Style = key?.Style, Double = key?.Double, Long = key?.Long, PressAtOnce = key?.PressAtOnce == true, Marks = key?.Marks, Indicator = key?.Indicator,
    };

    private static Slot? Usable(Slot? slot) => slot is null or { Action.Length: 0, Menu: null } || KeyCarousel.Of(slot) is not null ? null : slot;
}

/// <summary>How a group with several pictures turns.</summary>
public sealed class GroupCarousel
{
    /// <summary>Seconds until the next picture; 0 = only by hand.</summary>
    public int Seconds { get; set; } = KeyCarousel.DefaultSeconds;

    /// <summary>What turns it by hand: see <see cref="KeyCarousel.ByKnob"/> and the others there.</summary>
    public string Turn { get; set; } = KeyCarousel.ByKnob;

    /// <summary>A new song brings the picture with the song to the front for a while.</summary>
    public bool Songs { get; set; } = true;
}
