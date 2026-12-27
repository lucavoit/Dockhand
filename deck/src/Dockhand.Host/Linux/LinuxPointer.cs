namespace Dockhand.Host.Linux;

/// <summary>
/// Where the mouse pointer is, and what it does while a menu is open. Wayland tells a program only about the
/// mouse over its own windows, so an invisible window covers the screen for as long as it takes. Clicks and
/// the wheel then reach the menu instead of the program below, as on Windows.
/// </summary>
internal sealed class LinuxPointer(X11Screen screen, LinuxFront front)
{
    private const int AnswerMs = 150, LeftOverMs = 1000;

    private nint _window;
    private bool _wanted, _shown;
    private int _asked;
    private TaskCompletionSource<(int X, int Y)>? _entered;
    private (int X, int Y) _before;

    public event Action<int, int>? Moved;

    /// <summary>Button, position, pressed. X11 counts 1 left, 2 middle, 3 right; 4 and 5 are the wheel up and down.</summary>
    public event Action<uint, int, int, bool>? Clicked;

    public (int X, int Y) Find()
    {
        var entered = new TaskCompletionSource<(int, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        screen.Post(() =>
        {
            if (!X11Screen.IsWayland || _shown)
            {
                entered.TrySetResult(Now());
                return;
            }
            _before = Now();
            _entered = entered;
            Cover();
            // A menu opens right after the question. If none does, the window must not stay.
            var asked = ++_asked;
            _ = Task.Delay(LeftOverMs).ContinueWith(_ => screen.Post(() =>
            {
                if (!_wanted && asked == _asked)
                    Uncover();
            }), TaskScheduler.Default);
        });
        // KDE says it at once. Elsewhere the desktop tells the window that covers the screen.
        var told = front.AskPointerAsync();
        if (told.Wait(AnswerMs) && told.Result is { } share)
            return screen.Ask(() => InPixels(share), (0, 0));
        return entered.Task.Wait(AnswerMs) ? entered.Task.Result : screen.Ask(Now, (0, 0));
    }

    /// <summary>Follows the mouse until told otherwise.</summary>
    public void Follow(bool follow) => screen.Post(() =>
    {
        _wanted = follow;
        if (follow)
            Cover();
        else
            Uncover();
    });

    /// <summary>KDE counts in unscaled pixels, X11 in real ones, so the place comes as a share of all monitors together.</summary>
    private (int X, int Y) InPixels((double X, double Y) share)
    {
        var (left, top, right, bottom) = Everything();
        return (left + (int)Math.Round(share.X * (right - left)), top + (int)Math.Round(share.Y * (bottom - top)));
    }

    private (int Left, int Top, int Right, int Bottom) Everything()
    {
        var monitors = screen.Monitors();
        return (monitors.Min(m => m.Left), monitors.Min(m => m.Top), monitors.Max(m => m.Right), monitors.Max(m => m.Bottom));
    }

    private (int X, int Y) Now()
    {
        X11.XQueryPointer(screen.Display, screen.Root, out _, out _, out var x, out var y, out _, out _, out _);
        return (x, y);
    }

    private void Cover()
    {
        if (_shown)
            return;
        if (_window == 0)
        {
            const nint events = X11.EnterWindowMask | X11.PointerMotionMask | X11.ButtonPressMask | X11.ButtonReleaseMask;
            _window = X11Screen.IsWayland ? screen.CreateWindow("Dockhand pointer", events, OnEvent) : screen.CreateMouseCatcher(events, OnEvent);
        }
        var (left, top, right, bottom) = Everything();
        X11.XMoveResizeWindow(screen.Display, _window, left, top, (uint)(right - left), (uint)(bottom - top));
        X11.XMapRaised(screen.Display, _window);
        X11.XFlush(screen.Display);
        _shown = true;
    }

    private void Uncover()
    {
        if (!_shown)
            return;
        X11.XUnmapWindow(screen.Display, _window);
        X11.XFlush(screen.Display);
        _shown = false;
    }

    private void OnEvent(X11.Event e)
    {
        // Xwayland first reports the place where it last saw the pointer, and only then the real one.
        if (e.Type is X11.EnterNotify or X11.MotionNotify && _entered is { } entered && (e.RootX, e.RootY) != _before)
        {
            _entered = null;
            entered.TrySetResult((e.RootX, e.RootY));
        }
        if (!_wanted)
            return;
        // On X11 the window also says where the pointer is once it is up, after a move that came before it.
        if (e.Type == X11.MotionNotify || (e.Type == X11.EnterNotify && !X11Screen.IsWayland))
            Moved?.Invoke(e.RootX, e.RootY);
        else if (e.Type is X11.ButtonPress or X11.ButtonRelease)
            Clicked?.Invoke(e.Detail, e.RootX, e.RootY, e.Type == X11.ButtonPress);
    }
}
