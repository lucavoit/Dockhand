using System.Runtime.InteropServices;

namespace Dockhand.Host.Linux;

/// <summary>The little of Xlib that the menus need. It is on every desktop: Wayland ones bring Xwayland, and Flatpak's runtime has the libraries.</summary>
internal static unsafe partial class X11
{
    public const int KeyPress = 2, KeyRelease = 3, ButtonPress = 4, ButtonRelease = 5, MotionNotify = 6, EnterNotify = 7, PropertyNotify = 28;
    public const nint KeyPressMask = 1 << 0, KeyReleaseMask = 1 << 1, ButtonPressMask = 1 << 2, ButtonReleaseMask = 1 << 3, EnterWindowMask = 1 << 4, PointerMotionMask = 1 << 6, PropertyChangeMask = 1 << 22;
    public const nint BackPixel = 1 << 1, BorderPixel = 1 << 3, OverrideRedirect = 1 << 9, EventMask = 1 << 11, Colormap = 1 << 13;

    [StructLayout(LayoutKind.Sequential)]
    public struct SetWindowAttributes
    {
        public nint BackgroundPixmap, BackgroundPixel, BorderPixmap, BorderPixel;
        public int BitGravity, WinGravity, BackingStore;
        public nint BackingPlanes, BackingPixel;
        public int SaveUnder;
        public nint EventMask, DoNotPropagateMask;
        public int OverrideRedirect;
        public nint Colormap, Cursor;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VisualInfo
    {
        public nint Visual, VisualId;
        public int Screen, Depth, Class;
        public nint Red, Green, Blue;
        public int ColormapSize, BitsPerRgb;
    }

    /// <summary>Key, button, motion and enter events share this layout as far as it is used here.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    public struct Event
    {
        public int Type;
        public nint Serial;
        public int SendEvent;
        public nint Display, Window, Root, Subwindow, Time;
        public int X, Y, RootX, RootY;
        /// <summary>For keys and buttons: the held modifiers and the key code or button.</summary>
        public uint State, Detail;

        /// <summary>The atom of a property event.</summary>
        public readonly nint Atom => Root;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public nint Name;
        public int Primary, Automatic, OutputCount, X, Y, Width, Height, MmWidth, MmHeight;
        public nint Outputs;
    }

    private const string Lib = "libX11.so.6", Fixes = "libXfixes.so.3", Randr = "libXrandr.so.2";

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] public static partial nint XOpenDisplay(string? name);
    [LibraryImport(Lib)] public static partial int XCloseDisplay(nint display);
    [LibraryImport(Lib)] public static partial int XConnectionNumber(nint display);
    [LibraryImport(Lib)] public static partial nint XDefaultRootWindow(nint display);
    [LibraryImport(Lib)] public static partial int XDefaultScreen(nint display);
    [LibraryImport(Lib)] public static partial int XPending(nint display);
    [LibraryImport(Lib)] public static partial int XNextEvent(nint display, out Event e);
    [LibraryImport(Lib)] public static partial int XFlush(nint display);
    [LibraryImport(Lib)] public static partial int XSync(nint display, int discard);
    [LibraryImport(Lib)] public static partial int XFree(nint data);
    [LibraryImport(Lib)] public static partial nint XSetErrorHandler(delegate* unmanaged<nint, nint, int> handler);
    [LibraryImport(Lib)] public static partial void XSetIOErrorExitHandler(nint display, delegate* unmanaged<nint, nint, void> handler, nint data);
    [LibraryImport(Lib)] public static partial int XMatchVisualInfo(nint display, int screen, int depth, int type, out VisualInfo info);
    [LibraryImport(Lib)] public static partial nint XCreateColormap(nint display, nint window, nint visual, int alloc);
    [LibraryImport(Lib)] public static partial nint XCreateWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, int depth, uint type, nint visual, nint mask, ref SetWindowAttributes attributes);
    [LibraryImport(Lib)] public static partial int XMapRaised(nint display, nint window);
    [LibraryImport(Lib)] public static partial int XUnmapWindow(nint display, nint window);
    [LibraryImport(Lib)] public static partial int XMoveResizeWindow(nint display, nint window, int x, int y, uint width, uint height);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] public static partial int XStoreName(nint display, nint window, string name);
    [LibraryImport(Lib)] public static partial int XSetWindowBackgroundPixmap(nint display, nint window, nint pixmap);
    [LibraryImport(Lib)] public static partial int XClearWindow(nint display, nint window);
    [LibraryImport(Lib)] public static partial nint XCreatePixmap(nint display, nint drawable, uint width, uint height, uint depth);
    [LibraryImport(Lib)] public static partial int XFreePixmap(nint display, nint pixmap);
    [LibraryImport(Lib)] public static partial nint XCreateGC(nint display, nint drawable, nint mask, nint values);
    [LibraryImport(Lib)] public static partial int XFreeGC(nint display, nint gc);
    [LibraryImport(Lib)] public static partial nint XCreateImage(nint display, nint visual, uint depth, int format, int offset, nint data, uint width, uint height, int pad, int bytesPerLine);
    [LibraryImport(Lib)] public static partial int XPutImage(nint display, nint drawable, nint gc, nint image, int fromX, int fromY, int x, int y, uint width, uint height);
    [LibraryImport(Lib)] public static partial int XQueryPointer(nint display, nint window, out nint root, out nint child, out int rootX, out int rootY, out int x, out int y, out uint mask);
    [LibraryImport(Lib)] public static partial int XSelectInput(nint display, nint window, nint mask);
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)] public static partial nint XInternAtom(nint display, string name, int onlyIfExists);
    [LibraryImport(Lib)] public static partial nint XGetAtomName(nint display, nint atom);
    [LibraryImport(Lib)] public static partial int XGetWindowProperty(nint display, nint window, nint property, nint offset, nint length, int delete, nint type, out nint actualType, out int format, out nint items, out nint after, out nint data);
    [LibraryImport(Lib)] public static partial int XTranslateCoordinates(nint display, nint from, nint to, int x, int y, out int toX, out int toY, out nint child);
    [LibraryImport(Lib)] public static partial byte XKeysymToKeycode(nint display, nint keysym);
    [LibraryImport(Lib)] private static partial nint XKeysymToString(nint keysym);

    /// <summary>"Page_Up"; null for a symbol without a name. Needs no screen.</summary>
    public static string? NameOf(uint keysym) => Marshal.PtrToStringUTF8(XKeysymToString((nint)keysym));

    [LibraryImport(Lib)] public static partial int XGrabKey(nint display, int key, uint modifiers, nint window, int ownerEvents, int pointerMode, int keyboardMode);
    [LibraryImport(Lib)] public static partial int XUngrabKey(nint display, int key, uint modifiers, nint window);
    [LibraryImport(Lib)] public static partial int XkbSetDetectableAutoRepeat(nint display, int detectable, out int supported);
    [LibraryImport(Fixes)] public static partial int XFixesQueryExtension(nint display, out int eventBase, out int errorBase);
    [LibraryImport(Fixes)] public static partial nint XFixesCreateRegion(nint display, nint rectangles, int count);
    [LibraryImport(Fixes)] public static partial void XFixesDestroyRegion(nint display, nint region);
    [LibraryImport(Fixes)] public static partial void XFixesSetWindowShapeRegion(nint display, nint window, int kind, int x, int y, nint region);
    [LibraryImport(Randr)] public static partial MonitorInfo* XRRGetMonitors(nint display, nint window, int onlyActive, out int count);
    [LibraryImport(Randr)] public static partial void XRRFreeMonitors(MonitorInfo* monitors);

    [StructLayout(LayoutKind.Sequential)] public struct PollFd { public int Fd; public short Events, Revents; }
    [LibraryImport("libc", SetLastError = true)] public static partial int poll(PollFd* fds, nuint count, int timeout);
    [LibraryImport("libc", SetLastError = true)] public static partial int eventfd(uint start, int flags);
    [LibraryImport("libc", SetLastError = true)] public static partial nint read(int fd, ulong* value, nuint size);
    [LibraryImport("libc", SetLastError = true)] public static partial nint write(int fd, ulong* value, nuint size);
}
