using Dockhand.Core.Linux;

namespace Dockhand.Host;

/// <summary>Held by the running deck, so that a second start notices it.</summary>
internal static class SingleInstance
{
    /// <summary>Null if Dockhand is already running. Keep the result until the end.</summary>
    public static IDisposable? TryTake() => OperatingSystem.IsLinux() && LinuxRuntimeFolder.Path is { } folder ? TakeFile(Path.Combine(folder, "dockhand.lock")) : TakeMutex();

    /// <summary>A locked file: .NET keeps its mutexes in /tmp, which two starts of a Flatpak don't share.</summary>
    internal static IDisposable? TakeFile(string file)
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

    private static Mutex? TakeMutex()
    {
        try
        {
            var mutex = new Mutex(initiallyOwned: true, @"Local\Dockhand", out var first);
            if (first)
                return mutex;
            mutex.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
            // Held by an instance running as administrator.
        }
        return null;
    }
}
