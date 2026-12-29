using System.Runtime.InteropServices;
using Dockhand.Core.Linux;
using Dockhand.Core.Remote;

namespace Dockhand.Editor;

/// <summary>One editor at a time. A second start asks the first to come to the front, and ends.</summary>
internal static class OneEditor
{
    private const string PipeName = "Dockhand.Editor";

    /// <summary>Null if an editor is open already. Keep the result until the end.</summary>
    public static IDisposable? TryTake()
    {
        // On Linux .NET's mutexes belong to one terminal session, so two starts would not see each other.
        if (OperatingSystem.IsLinux() && LinuxRuntimeFolder.Path is { } folder)
            return LinuxRuntimeFolder.Lock(Path.Combine(folder, "dockhand-editor.lock"));
        var mutex = new Mutex(initiallyOwned: true, @"Local\Dockhand.Editor", out var first);
        if (first)
            return mutex;
        mutex.Dispose();
        return null;
    }

    /// <summary>Calls <paramref name="show"/> whenever another start asks for it.</summary>
    public static async Task ListenAsync(Action show, CancellationToken ct, string pipeName = PipeName)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var pipe = DeckPipe.CreateServer(pipeName);
                await pipe.WaitForConnectionAsync(ct);
                await pipe.WriteAsync(new byte[] { 1 }, ct); // heard
                show();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    /// <summary>Brings the open editor to the front. Connecting asks for it; the answer says that it was heard.</summary>
    public static bool ShowOther(string pipeName = PipeName)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                AllowSetForegroundWindow(AnyProcess); // Windows only lets the program in front hand that on
            for (var tries = 0; tries < 3; tries++)
            {
                using var pipe = DeckPipe.ConnectAsync(pipeName, 2000).GetAwaiter().GetResult();
                using var limit = new CancellationTokenSource(2000);
                if (pipe.ReadAsync(new byte[1], limit.Token).AsTask().GetAwaiter().GetResult() == 1)
                    return true; // else it was just busy with another start
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private const int AnyProcess = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
