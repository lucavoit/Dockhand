namespace Dockhand.Core;

/// <summary>Starting Dockhand when you sign in, the same on Windows and Linux (what the settings switch uses).</summary>
public static class AutostartSwitch
{
    public static bool Supported => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    public static bool IsOn() =>
        OperatingSystem.IsWindows() ? Autostart.IsEnabled() : OperatingSystem.IsLinux() && LinuxAutostart.IsEnabled();

    /// <summary>Returns false when the system refused (for example a Flatpak that may not write the autostart folder).</summary>
    public static bool Set(bool on)
    {
        try
        {
            var code = OperatingSystem.IsWindows()
                ? (on ? Autostart.Enable(allUsers: false) : Autostart.Disable())
                : OperatingSystem.IsLinux() ? (on ? LinuxAutostart.Enable() : LinuxAutostart.Disable()) : 1;
            return code == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
