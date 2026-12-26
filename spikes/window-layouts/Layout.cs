using System.Runtime.InteropServices;
using System.Text;
using static Native;

/// <summary>A monitor: Id is the hardware path, which stays the same when Windows renumbers DISPLAY1, DISPLAY2.</summary>
record Screen(string Device, string Id, Rect All, Rect Work, bool Main);

record Win(nint Handle, string Exe, string Class, string Title, Rect Frame, bool Min, bool Max);

/// <summary>Where a window goes: a share of the work area (0 to 1), so it survives another resolution.</summary>
record Spot(string Monitor, double X, double Y, double W, double H, bool Max = false);

static class Layout
{
    public static List<Screen> Screens()
    {
        var found = new List<Screen>();
        EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref Rect _, nint _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            GetMonitorInfoW(monitor, ref info);
            var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            EnumDisplayDevicesW(info.Device, 0, ref device, 1); // 1: the device interface path
            found.Add(new Screen(info.Device, device.Id ?? "", info.All, info.Work, (info.Flags & 1) != 0));
            return true;
        }, 0);
        return found;
    }

    /// <summary>The windows a person would call windows: what Alt+Tab shows.</summary>
    public static List<Win> Windows()
    {
        var found = new List<Win>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) || GetWindow(handle, 4) != 0) return true; // 4: owner
            if ((GetWindowLongPtrW(handle, -20) & 0x80) != 0) return true; // tool window
            DwmGetWindowAttribute(handle, 14, out int cloaked, 4); // hidden Store app or other virtual desktop
            if (cloaked != 0) return true;
            var title = Text(handle, GetWindowTextW);
            var cls = Text(handle, GetClassNameW);
            if (title.Length == 0 || cls is "Progman" or "WorkerW" or "Shell_TrayWnd") return true;
            found.Add(new Win(handle, Exe(handle), cls, title, Frame(handle), IsIconic(handle), IsZoomed(handle)));
            return true;
        }, 0);
        return found;
    }

    private static string Text(nint handle, Func<nint, StringBuilder, int, int> read)
    {
        var text = new StringBuilder(256);
        read(handle, text, text.Capacity);
        return text.ToString();
    }

    private static string Exe(nint handle)
    {
        GetWindowThreadProcessId(handle, out var id);
        var process = OpenProcess(0x1000, false, id);
        if (process == 0) return "?";
        var name = new StringBuilder(1024);
        var size = name.Capacity;
        QueryFullProcessImageNameW(process, 0, name, ref size);
        CloseHandle(process);
        return Path.GetFileName(name.ToString());
    }

    /// <summary>What you see. GetWindowRect also counts an invisible border.</summary>
    public static Rect Frame(nint handle) =>
        DwmGetWindowAttribute(handle, 9, out Rect frame, 16) == 0 ? frame : default;

    public static Rect Target(Spot spot, Rect work) => new(
        work.Left + (int)Math.Round(spot.X * work.Width), work.Top + (int)Math.Round(spot.Y * work.Height),
        work.Left + (int)Math.Round((spot.X + spot.W) * work.Width), work.Top + (int)Math.Round((spot.Y + spot.H) * work.Height));

    /// <summary>Moves a window so that its visible frame fills the target. Returns the Windows error, 0 if none.</summary>
    public static int Move(nint handle, Rect target, bool allowBorder = true, bool async = true)
    {
        if (IsIconic(handle) || IsZoomed(handle))
        {
            ShowWindowAsync(handle, 9);
            for (var i = 0; i < 50 && (IsIconic(handle) || IsZoomed(handle)); i++) Thread.Sleep(10);
        }
        GetWindowRect(handle, out var outer);
        var frame = Frame(handle);
        if (!allowBorder) frame = outer;
        int l = frame.Left - outer.Left, t = frame.Top - outer.Top, r = outer.Right - frame.Right, b = outer.Bottom - frame.Bottom;
        var ok = SetWindowPos(handle, 0, target.Left - l, target.Top - t, target.Width + l + r, target.Height + t + b,
            0x0010 | 0x0004 | (async ? 0x4000u : 0)); // no activate, keep order, don't wait for the app
        return ok ? 0 : Marshal.GetLastWin32Error();
    }
}
