using Dockhand.Core.Popups;
using Dockhand.Core.Rings;

namespace Dockhand.Host.Linux;

/// <summary>Menus at the bottom of the screen you are working on. Clicks go through them.</summary>
internal sealed class LinuxPopupDisplay(X11Screen screen, LinuxFront front) : IPopupDisplay
{
    private readonly X11Overlay _overlay = new(screen, front, "Dockhand menu");

    public bool IsAvailable => screen.IsAvailable;
    public void Show(PopupPicture picture) => _overlay.Show(picture);
    public void Hide() => _overlay.Show(null);

    /// <summary>For tests.</summary>
    internal X11Picture Window => _overlay.Window;
}

/// <summary>The ring at the mouse pointer.</summary>
internal sealed class LinuxRingScreen(X11Screen screen, LinuxFront front, LinuxPointer pointer) : IRingScreen
{
    private readonly X11Overlay _overlay = new(screen, front, "Dockhand ring");

    public bool IsAvailable => screen.IsAvailable;
    public (int X, int Y) Pointer => pointer.Find();
    public RingArea AreaAt(int x, int y) => screen.Ask(() => screen.AreaAt(x, y), new RingArea(0, 0, 1920, 1080, 1));
    public string? FrontApp => front.Program;

    /// <summary>Wayland tells programs about the keyboard only while they have the focus, so there this stays false.</summary>
    public bool ModifiersHeld => screen.Ask(() => X11.XQueryPointer(screen.Display, screen.Root, out _, out _, out _, out _, out _, out _, out var held) != 0 && (held & 0x4D) != 0, false);

    public void Show(IOverlayPicture picture) => _overlay.Show(picture);
    public void Hide() => _overlay.Show(null);

    /// <summary>For tests.</summary>
    internal X11Picture Window => _overlay.Window;
}
