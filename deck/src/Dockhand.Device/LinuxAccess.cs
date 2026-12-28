namespace Dockhand.Device;

/// <summary>
/// The deck is plugged in, but this user may not open it. Only a person can change that, so it is
/// told apart from a deck that is busy or just waking up.
/// </summary>
public sealed class DeckAccessException(string message) : IOException(message);

/// <summary>Linux gives a new HID device to root only, until a udev rule hands it to the person at the PC.</summary>
public static class LinuxAccess
{
    /// <summary>The rule, as "Dockhand udev" prints it (a Flatpak or AppImage has no folder to copy it from).</summary>
    public static string Rules { get; } = Read();

    /// <summary>Saves the rule and applies it.</summary>
    public static string AllowCommand { get; } = $"{Command()} udev | sudo tee /etc/udev/rules.d/70-dockhand.rules && sudo udevadm control --reload && sudo udevadm trigger";

    public static string Help { get; } = $"Linux doesn't let you use the deck yet. Run this once in a terminal, then plug the deck in again: {AllowCommand}";

    /// <summary>How this copy of Dockhand is started from a terminal: a Flatpak through flatpak, an AppImage through its own file, not the unpacked copy.</summary>
    public static string Command()
    {
        if (Environment.GetEnvironmentVariable("FLATPAK_ID") is { Length: > 0 } flatpak)
            return $"flatpak run {flatpak}";
        var exe = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : Environment.ProcessPath ?? "dockhand";
        return exe.Contains(' ') ? $"\"{exe}\"" : exe;
    }

    private static string Read()
    {
        using var stream = typeof(LinuxAccess).Assembly.GetManifestResourceStream("70-dockhand.rules")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
