namespace Dockhand.Core;

/// <summary>
/// Starts Dockhand when you sign in to the desktop, with an XDG autostart entry
/// (<c>~/.config/autostart/dockhand.desktop</c>), which KDE (Bazzite), GNOME and others read.
/// </summary>
public static class LinuxAutostart
{
    private const string FileName = "dockhand.desktop";

    public static int Enable()
    {
        var file = EntryPath();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"""
            [Desktop Entry]
            Type=Application
            Name=Dockhand
            Comment=Drives the stream controller
            Exec={Dockhand.Device.LinuxAccess.Command()}
            Icon=dockhand
            Terminal=false
            X-GNOME-Autostart-enabled=true

            """);
        Console.WriteLine($"Autostart enabled ({file}).");
        return 0;
    }

    public static bool IsEnabled() => File.Exists(EntryPath());

    public static int Disable()
    {
        File.Delete(EntryPath());
        Console.WriteLine("Autostart disabled.");
        return 0;
    }

    // HOME, not XDG_CONFIG_HOME: a Flatpak points that one into its own folder.
    private static string EntryPath() =>
        Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "autostart", FileName);
}
