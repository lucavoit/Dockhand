using System.Text.Json.Serialization;

namespace Dockhand.Core.Configuration;

/// <summary>A shortcut or mouse button that opens a menu, besides the controls of the deck.</summary>
public sealed record MenuTrigger
{
    public const string Hold = "hold", Press = "press", Double = "double";

    /// <summary>A shortcut ("Ctrl+Alt+Space") or a mouse button ("MiddleClick", "Ctrl+RightClick"); see <see cref="Rings.RingInput"/>.</summary>
    public string Input { get; init; } = "";

    /// <summary>"hold": move and let go to choose. "press" or "double" (twice quickly): it stays open until a choice.</summary>
    public string How { get; init; } = Press;

    /// <summary>For mouse buttons: in full-screen programs too. Off, so games keep all their buttons.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InFullScreen { get; init; }
}
