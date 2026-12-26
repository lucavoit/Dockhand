using System.Runtime.InteropServices;
using System.Text;

[StructLayout(LayoutKind.Sequential)]
record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public override readonly string ToString() => $"{Left},{Top} {Width}x{Height}";
    public readonly int Off(Rect o) => new[] { Math.Abs(Left - o.Left), Math.Abs(Top - o.Top), Math.Abs(Right - o.Right), Math.Abs(Bottom - o.Bottom) }.Max();
}

static class Native
{
    public delegate bool EnumProc(nint handle, nint state);
    public delegate bool MonitorProc(nint monitor, nint dc, ref Rect rect, nint state);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MonitorInfo
    {
        public int Size; public Rect All, Work; public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, nint state);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevicesW(string? device, int index, ref DisplayDevice info, int flags);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint handle);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint handle);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint handle);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(nint handle);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint handle, int what);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint handle, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(nint handle, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint handle, StringBuilder text, int size);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(nint handle, out int process);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint handle, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(nint handle, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(nint handle, int show);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] public static extern int GetDpiForWindow(nint handle);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint handle, int attribute, out Rect value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint handle, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] public static extern nint OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint handle);
}
