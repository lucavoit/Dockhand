using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Dockhand.Core.Rings;
using Microsoft.Extensions.Logging;

namespace Dockhand.Host.Linux;

/// <summary>
/// The connection to the screen for menus, ring and on-screen deck. X11, because a Wayland program can't put a
/// window where it wants; every Wayland desktop runs Xwayland for such programs. One thread does all the work,
/// and it starts with the first thing to show.
/// </summary>
internal sealed unsafe class X11Screen(ILogger<X11Screen> log) : IDisposable
{
    private readonly ConcurrentQueue<Action> _work = new();
    private readonly object _gate = new();
    private readonly Dictionary<nint, Action<X11.Event>> _windows = [];
    private readonly int _wake = X11.eventfd(0, 0x80800); // close on exec, don't block
    private Thread? _thread;
    private volatile bool _failed, _stop;
    private static volatile bool _lost;

    public bool IsAvailable => !_failed && Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 };

    public static bool IsWayland => Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    // Only for work on the screen's thread.
    public nint Display { get; private set; }
    public nint Root { get; private set; }
    public X11.VisualInfo Visual { get; private set; }
    public nint Colormap { get; private set; }

    /// <summary>Runs it on the screen's thread, in order.</summary>
    public void Post(Action work)
    {
        lock (_gate)
        {
            if (!IsAvailable || _stop)
                return;
            _work.Enqueue(work);
            if (_thread is null)
            {
                _thread = new Thread(Loop) { IsBackground = true, Name = "Screen" };
                _thread.Start();
            }
        }
        Wake();
    }

    /// <summary>The answer, or <paramref name="otherwise"/> if the screen has none within a moment.</summary>
    public T Ask<T>(Func<T> ask, T otherwise, int milliseconds = 500)
    {
        if (Thread.CurrentThread == _thread)
            return ask();
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() => done.TrySetResult(ask()));
        return IsAvailable && done.Task.Wait(milliseconds) ? done.Task.Result : otherwise;
    }

    private void Wake()
    {
        ulong one = 1;
        X11.write(_wake, &one, sizeof(ulong));
    }

    private void Loop()
    {
        try
        {
            Open();
            var fds = stackalloc X11.PollFd[2];
            while (!_stop && !_lost)
            {
                while (_work.TryDequeue(out var work))
                    Run(work);
                while (!_lost && X11.XPending(Display) > 0)
                {
                    X11.XNextEvent(Display, out var e);
                    if (!_lost && _windows.TryGetValue(e.Window, out var handler))
                        Run(() => handler(e));
                }
                if (_lost || !_work.IsEmpty)
                    continue;
                fds[0] = new X11.PollFd { Fd = X11.XConnectionNumber(Display), Events = 1 };
                fds[1] = new X11.PollFd { Fd = _wake, Events = 1 };
                X11.poll(fds, 2, -1);
                ulong count;
                X11.read(_wake, &count, sizeof(ulong));
            }
            if (_lost)
                throw new InvalidOperationException("the desktop closed the connection");
            X11.XCloseDisplay(Display);
        }
        catch (Exception ex)
        {
            _failed = true; // knobs keep their normal press from now on
            if (!_stop)
                log.LogWarning("Menus are unavailable: {Message}", ex.Message);
        }
    }

    private void Run(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "The screen failed");
        }
    }

    private void Open()
    {
        Display = X11.XOpenDisplay(Environment.GetEnvironmentVariable("DISPLAY"));
        if (Display == 0)
            throw new InvalidOperationException("no X11 screen (on Wayland it comes from Xwayland)");
        // Without these, Xlib ends the whole program on any error.
        X11.XSetErrorHandler(&Ignore);
        X11.XSetIOErrorExitHandler(Display, &Lost, 0);
        Root = X11.XDefaultRootWindow(Display);
        if (X11.XMatchVisualInfo(Display, X11.XDefaultScreen(Display), 32, 4, out var visual) == 0)
            throw new InvalidOperationException("the screen can't show transparent windows");
        Visual = visual;
        Colormap = X11.XCreateColormap(Display, Root, visual.Visual, 0);
        X11.XFixesQueryExtension(Display, out _, out _);
        X11.XkbSetDetectableAutoRepeat(Display, 1, out _);
    }

    [UnmanagedCallersOnly]
    private static int Ignore(nint display, nint error) => 0;

    [UnmanagedCallersOnly]
    private static void Lost(nint display, nint data) => _lost = true;

    // ---- windows ----

    /// <summary>An invisible window over everything that no window manager touches.</summary>
    public nint CreateWindow(string name, nint events, Action<X11.Event>? handler)
    {
        var attributes = new X11.SetWindowAttributes { OverrideRedirect = 1, Colormap = Colormap, EventMask = events };
        var window = X11.XCreateWindow(Display, Root, 0, 0, 1, 1, 0, 32, 1, Visual.Visual,
            X11.BackPixel | X11.BorderPixel | X11.OverrideRedirect | X11.EventMask | X11.Colormap, ref attributes);
        X11.XStoreName(Display, window, name);
        if (handler is not null)
            _windows[window] = handler;
        return window;
    }

    /// <summary>
    /// A window that only catches the mouse and has no picture at all. Without a compositor, X11 would paint a see-through
    /// one black, over the menu too. Xwayland doesn't pass such a window on, so it is for X11 alone.
    /// </summary>
    public nint CreateMouseCatcher(nint events, Action<X11.Event> handler)
    {
        var attributes = new X11.SetWindowAttributes { OverrideRedirect = 1, EventMask = events };
        const uint inputOnly = 2;
        var window = X11.XCreateWindow(Display, Root, 0, 0, 1, 1, 0, 0, inputOnly, 0, X11.OverrideRedirect | X11.EventMask, ref attributes);
        _windows[window] = handler;
        return window;
    }

    /// <summary>What the window manager writes on the screen, such as which window is in front.</summary>
    public void ListenToProperties(Action<X11.Event> handler)
    {
        _windows[Root] = _windows.TryGetValue(Root, out var others) ? others + handler : handler;
        X11.XSelectInput(Display, Root, X11.PropertyChangeMask);
    }

    // ---- keys ----

    private readonly Dictionary<uint, uint> _keys = []; // code to keysym

    /// <summary>Keysym, modifiers (without the locks) and whether it went down, for the keys of <see cref="GrabKey"/>.</summary>
    public void ListenToKeys(Action<uint, uint, bool> handler)
    {
        Action<X11.Event> keys = e =>
        {
            if (e.Type is X11.KeyPress or X11.KeyRelease && _keys.TryGetValue(e.Detail, out var keysym))
                handler(keysym, e.State & 0x4D, e.Type == X11.KeyPress);
        };
        _windows[Root] = _windows.TryGetValue(Root, out var others) ? others + keys : keys;
    }

    /// <summary>Has the key sent here instead of to the program in front, or stops that.</summary>
    public void GrabKey(uint keysym, uint modifiers, bool grab)
    {
        // Keyboards have F13 to F24 at fixed places, often under other names.
        var code = keysym is >= 0xffca and <= 0xffd5 ? (byte)(191 + keysym - 0xffca) : X11.XKeysymToKeycode(Display, (nint)keysym);
        if (code == 0)
            return;
        _keys[code] = keysym;
        foreach (var locks in (ReadOnlySpan<uint>)[0, 2, 0x10, 0x12]) // Caps Lock and Num Lock count as modifiers
            if (grab)
                X11.XGrabKey(Display, code, modifiers | locks, Root, 0, 1, 1);
            else
                X11.XUngrabKey(Display, code, modifiers | locks, Root);
        X11.XFlush(Display);
    }

    /// <summary>The mouse goes through the window to what is below it.</summary>
    public void LetClicksThrough(nint window)
    {
        var nothing = X11.XFixesCreateRegion(Display, 0, 0);
        X11.XFixesSetWindowShapeRegion(Display, window, 2, 0, 0, nothing);
        X11.XFixesDestroyRegion(Display, nothing);
    }

    // ---- monitors ----

    public readonly record struct Monitor(string Name, bool Primary, int Left, int Top, int Right, int Bottom)
    {
        public bool Has(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
    }

    public IReadOnlyList<Monitor> Monitors()
    {
        List<Monitor> found = [];
        var all = X11.XRRGetMonitors(Display, Root, 1, out var count);
        for (var i = 0; i < count; i++)
        {
            var m = all[i];
            var name = X11.XGetAtomName(Display, m.Name);
            found.Add(new Monitor(Marshal.PtrToStringUTF8(name) ?? "", m.Primary != 0, m.X, m.Y, m.X + m.Width, m.Y + m.Height));
            X11.XFree(name);
        }
        if (all is not null)
            X11.XRRFreeMonitors(all);
        return found.Count > 0 ? found : [new Monitor("", true, 0, 0, 1920, 1080)];
    }

    /// <summary>How much larger than normal things are drawn. Read each time, because the setting can change.</summary>
    public float Scale() => ScaleFrom(Text(Root, "RESOURCE_MANAGER"));

    internal static float ScaleFrom(string? resources)
    {
        var line = resources?.Split('\n').FirstOrDefault(l => l.StartsWith("Xft.dpi:", StringComparison.Ordinal));
        return line is not null && float.TryParse(line["Xft.dpi:".Length..], System.Globalization.CultureInfo.InvariantCulture, out var dpi) && dpi is >= 48 and <= 960 ? dpi / 96 : 1;
    }

    public RingArea AreaAt(int x, int y)
    {
        var monitors = Monitors();
        var at = monitors.FirstOrDefault(m => m.Has(x, y));
        if (at.Right == 0)
            at = monitors[0];
        return new RingArea(at.Left, at.Top, at.Right, at.Bottom, Scale());
    }

    // ---- properties ----

    public string? Text(nint window, string property)
    {
        var bytes = Read(window, property, 1);
        return bytes is null ? null : Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Numbers and windows; Xlib hands them out as longs.</summary>
    public long[] Numbers(nint window, string property)
    {
        var bytes = Read(window, property, sizeof(long));
        return bytes is null ? [] : MemoryMarshal.Cast<byte, long>(bytes).ToArray();
    }

    private byte[]? Read(nint window, string property, int size)
    {
        var atom = X11.XInternAtom(Display, property, 1);
        if (atom == 0 || X11.XGetWindowProperty(Display, window, atom, 0, 65536, 0, 0, out _, out var format, out var items, out _, out var data) != 0 || data == 0)
            return null;
        var bytes = format == (size == 1 ? 8 : 32) ? new ReadOnlySpan<byte>((void*)data, (int)items * size).ToArray() : null;
        X11.XFree(data);
        return bytes;
    }

    public void Dispose()
    {
        lock (_gate)
            _stop = true;
        Wake();
        _thread?.Join(TimeSpan.FromSeconds(2));
    }
}
