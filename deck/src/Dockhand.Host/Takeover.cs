using System.Diagnostics;
using Dockhand.Core;

namespace Dockhand.Host;

/// <summary>
/// Installing a Flatpak or replacing the AppImage leaves the old version running. Starting the new one then makes
/// the old one quit and takes its place. The control pipe always knew "quit", so this works for every older version.
/// </summary>
internal static class Takeover
{
    /// <summary>The lock (<see cref="SingleInstance"/>) if an older version ran and is gone now. Null if the running one stays.</summary>
    public static IDisposable? Try(Func<string, string?> ask, Func<IDisposable?> take, Version mine, TimeSpan patience)
    {
        if (!IsOlder(ask("version"), mine))
            return null;
        ask("quit");
        // It holds the lock until everything has stopped, the deck too, so the two never have the deck at the same time.
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < patience)
        {
            if (take() is { } single)
                return single;
            Thread.Sleep(100);
        }
        return null;
    }

    public static IDisposable? Try() =>
        Try(Ask, SingleInstance.TryTake, Version.Parse(AppVersion.Text), TimeSpan.FromSeconds(20));

    private static string? Ask(string command)
    {
        try
        {
            return ControlPipe.AskAsync(command).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // it can close the pipe while it stops
        }
    }

    /// <summary>Versions before this command existed answer with the list of commands. No answer is no reason to end anything.</summary>
    internal static bool IsOlder(string? answer, Version mine) =>
        answer is not null && (answer.StartsWith("Commands:", StringComparison.Ordinal) || (Version.TryParse(answer.Trim(), out var running) && running < mine));
}
