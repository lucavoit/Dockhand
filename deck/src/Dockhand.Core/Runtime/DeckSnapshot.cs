namespace Dockhand.Core.Runtime;

/// <summary>State of the deck for the editor. <see cref="NotAllowed"/>: a deck is plugged in, but Linux doesn't let the user open it yet. <see cref="Frames"/> maps key index to a 144×144 PNG (null = empty key); it is null when nothing changed. <see cref="RemoteTaken"/> and <see cref="ConnectTaken"/> are ports that another program uses.</summary>
public sealed record DeckSnapshot(
    long Version,
    string Page,
    IReadOnlyList<string> Pages,
    string? Device,
    int Brightness,
    bool Asleep,
    int Keys,
    int Buttons,
    int Knobs,
    IReadOnlyDictionary<int, byte[]?>? Frames,
    bool Screensaver = false,
    bool NotAllowed = false,
    int? RemoteTaken = null,
    int? ConnectTaken = null);
