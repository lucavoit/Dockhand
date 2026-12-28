namespace Dockhand.Core;

/// <summary>Starts Dockhand when you sign in to the Linux desktop, and says so in the terminal.</summary>
public static class LinuxAutostart
{
    private static readonly OtterKit.LinuxAutostart Entry = new("dockhand", "Dockhand", "dockhand", Dockhand.Device.LinuxAccess.Command, "Drives the stream controller");

    public static int Enable()
    {
        Entry.Enable();
        Console.WriteLine($"Autostart enabled ({Entry.EntryPath()}).");
        return 0;
    }

    public static bool IsEnabled() => Entry.IsOn;

    public static int Disable()
    {
        Entry.Disable();
        Console.WriteLine("Autostart disabled.");
        return 0;
    }
}
