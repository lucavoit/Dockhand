namespace Dockhand.Core.Linux;

/// <summary>
/// The folder for what lives as long as the sign-in. Each start of a Flatpak gets a /tmp of its own, so
/// two of them would not find each other there; this folder they share, and the desktop sees it under the same path.
/// </summary>
public static class LinuxRuntimeFolder
{
    /// <summary>Null when there is none (a bare terminal, a container).</summary>
    public static string? Path { get; } = Find(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), Environment.GetEnvironmentVariable("FLATPAK_ID"));

    /// <summary>The programs that were in front since the sign-in, one per line. Null without a folder.</summary>
    public static string? ProgramsFile => Path is null ? null : System.IO.Path.Combine(Path, "dockhand-programs");

    /// <summary>Holds a file until disposed. Null while another process holds it.</summary>
    public static IDisposable? Lock(string file)
    {
        try
        {
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    internal static string? Find(string? runtime, string? flatpak)
    {
        if (string.IsNullOrEmpty(runtime))
            return null;
        var folder = string.IsNullOrEmpty(flatpak) ? runtime : System.IO.Path.Combine(runtime, "app", flatpak);
        return Directory.Exists(folder) ? folder : null;
    }
}
