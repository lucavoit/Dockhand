using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;
using Microsoft.Extensions.Logging;

namespace Dockhand.Host.Tray;

/// <summary>Draws the ring with a window like the menus', and answers what it asks about the screen.</summary>
[SupportedOSPlatform("windows")]
internal sealed class RingScreen(ILogger<PopupOverlay> log) : IRingScreen, IDisposable
{
    private readonly PopupOverlay _window = new(log);

    public bool IsAvailable => _window.IsAvailable;

    /// <summary>For tests.</summary>
    internal IntPtr Window => _window.Window;

    public (int X, int Y) Pointer => InRealPixels(() => GetCursorPos(out var at) ? (at.X, at.Y) : (0, 0));

    public RingArea AreaAt(int x, int y) => InRealPixels(() =>
    {
        var monitor = MonitorFromPoint(new Point { X = x, Y = y }, MonitorDefaultToNearest);
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(monitor, ref info);
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96f : 1;
        return new RingArea(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom, scale);
    });

    public string? FrontApp => FrontWindow.Program(Environment.ProcessId);

    public bool ModifiersHeld => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);

    public void Show(IOverlayPicture picture) => _window.Show(picture);

    public void Hide() => _window.Hide();

    public void Dispose() => _window.Dispose();

    /// <summary>
    /// True if the window in front fills its monitor, as games and videos do. The desktop does too, but isn't one.
    /// </summary>
    public static bool FullScreenInFront()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || window == GetShellWindow() || !GetWindowRect(window, out var r))
            return false;
        var name = new char[64];
        var length = GetClassNameW(window, name, name.Length);
        if (new string(name, 0, length) is "WorkerW" or "Progman")
            return false;
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(window, MonitorDefaultToNearest), ref info)
            && r.Left <= info.rcMonitor.Left && r.Top <= info.rcMonitor.Top && r.Right >= info.rcMonitor.Right && r.Bottom >= info.rcMonitor.Bottom;
    }

    /// <summary>Otherwise Windows answers in stretched pixels on a scaled monitor.</summary>
    private static T InRealPixels<T>(Func<T> ask)
    {
        var before = SetThreadDpiAwarenessContext(-4);
        try
        {
            return ask();
        }
        finally
        {
            if (before != IntPtr.Zero)
                SetThreadDpiAwarenessContext(before);
        }
    }

    private const int MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int cbSize; public Rect rcMonitor; public Rect rcWork; public int dwFlags; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, int flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hwnd, [Out] char[] name, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out int x, out int y);
}
