using Dockhand.Core.Popups;

namespace Dockhand.Core.Rings;

/// <summary>A monitor in physical pixels, and how much larger than normal things are drawn on it.</summary>
public readonly record struct RingArea(int Left, int Top, int Right, int Bottom, float Scale);

/// <summary>What the ring needs from the PC's screen.</summary>
public interface IRingScreen
{
    /// <summary>False where nothing can be shown; menus then keep to their other looks.</summary>
    bool IsAvailable { get; }

    /// <summary>Where the mouse pointer is, in physical pixels.</summary>
    (int X, int Y) Pointer { get; }

    RingArea AreaAt(int x, int y);

    /// <summary>The program in front, or null for none or Dockhand itself.</summary>
    string? FrontApp { get; }

    /// <summary>True while Ctrl, Alt, Shift or Win is down. An action's own shortcut would mix with it.</summary>
    bool ModifiersHeld { get; }

    void Show(IOverlayPicture picture);
    void Hide();
}

/// <summary>Used where there is no screen to draw on (Linux, tests).</summary>
public sealed class NoRingScreen : IRingScreen
{
    public bool IsAvailable => false;
    public (int X, int Y) Pointer => default;
    public RingArea AreaAt(int x, int y) => new(0, 0, 1920, 1080, 1);
    public string? FrontApp => null;
    public bool ModifiersHeld => false;
    public void Show(IOverlayPicture picture) { }
    public void Hide() { }
}
