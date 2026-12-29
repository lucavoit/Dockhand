using System.Diagnostics;
using System.Text.Json;
using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Linux;

/// <summary>
/// Starts and closes the person's other programs, also from a Flatpak, which sees only its own files and processes.
/// Starting them means leaving the sandbox, so there it needs a permission that the person gives once.
/// Everywhere else this is <see cref="Process.Start(ProcessStartInfo)"/>.
/// </summary>
public static class OutsideSandbox
{
    private const string Service = "org.freedesktop.Flatpak", KWin = "org.kde.KWin", ScriptName = "dockhand-close", Answers = "/Close";
    private const string Interface = "io.github.madebyotters.Dockhand.Close";

    /// <summary>A program is run; a document or folder opens in the program that it belongs to.</summary>
    private const string Open = """if [ -d "$1" ] || { [ -f "$1" ] && [ ! -x "$1" ]; }; then exec xdg-open "$1"; fi; exec "$@" """;

    private static readonly string? App = Environment.GetEnvironmentVariable("FLATPAK_ID") is { Length: > 0 } id ? id : null;
    private static readonly Lazy<bool> Allowed = new(() => File.Exists("/.flatpak-info") && MayLeave(File.ReadAllText("/.flatpak-info")));
    private static readonly SemaphoreSlim Closing = new(1, 1);
    private static int _told;

    public static bool InFlatpak => App is not null;

    public static string HowToAllow => $"flatpak override --user --talk-name={Service} {App}";

    /// <exception cref="InvalidOperationException">The Flatpak may not start programs.</exception>
    public static Process? Start(ProcessStartInfo info)
    {
        // Websites go through the desktop, which needs no permission.
        if (!InFlatpak || (info.UseShellExecute && info.FileName.Contains("://", StringComparison.Ordinal)))
            return Process.Start(info);
        if (!Allowed.Value)
        {
            if (Interlocked.Exchange(ref _told, 1) == 0)
                _ = TellAsync();
            throw new InvalidOperationException(T($"The Flatpak may not start other programs. To allow it, run this once and start Dockhand again: {HowToAllow}", $"Das Flatpak darf keine anderen Programme starten. Um es zu erlauben, führ das einmal aus und starte Dockhand neu: {HowToAllow}"));
        }
        return Process.Start(Wrap(info));
    }

    /// <summary>The permissions that this Flatpak was started with, the person's own changes included.</summary>
    internal static bool MayLeave(string flatpakInfo)
    {
        var section = "";
        foreach (var line in flatpakInfo.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith('['))
                section = line;
            else if (section == "[Session Bus Policy]" && line is Service + "=talk" or Service + "=own")
                return true;
        }
        return false;
    }

    internal static ProcessStartInfo Wrap(ProcessStartInfo info)
    {
        var wrapped = new ProcessStartInfo("flatpak-spawn") { UseShellExecute = false };
        List<string> before = ["--host"];
        if (info.WorkingDirectory.Length > 0)
            before.Add("--directory=" + info.WorkingDirectory);
        before.AddRange(["sh", "-c", Open, "sh", info.FileName]);
        foreach (var arg in before.Concat(info.ArgumentList))
            wrapped.ArgumentList.Add(arg);
        if (info.Arguments.Length > 0)
        {
            // One string that .NET splits itself, so ours have to be put in front in the same form.
            wrapped.ArgumentList.Clear();
            wrapped.Arguments = string.Join(' ', before.Select(a => '"' + a.Replace("\\", "\\\\").Replace("\"", "\\\"") + '"')) + " " + info.Arguments;
        }
        return wrapped;
    }

    private static async Task TellAsync()
    {
        try
        {
            using var bus = await LinuxBus.ConnectAsync();
            if (bus is null)
                return;
            await bus.CallAsync("org.freedesktop.Notifications", "/org/freedesktop/Notifications", "org.freedesktop.Notifications", "Notify", "susssasa{sv}i", (ref MessageWriter w) =>
            {
                w.WriteString("Dockhand");
                w.WriteUInt32(0);
                w.WriteString(App!);
                w.WriteString(T("Dockhand can't start programs yet", "Dockhand kann noch keine Programme starten"));
                w.WriteString(T($"To allow it, run this once in a terminal, then start Dockhand again:\n{HowToAllow}", $"Um es zu erlauben, führ das einmal in einem Terminal aus und starte Dockhand dann neu:\n{HowToAllow}"));
                w.WriteArray(Array.Empty<string>());
                w.WriteDictionary(new Dictionary<string, VariantValue> { ["desktop-entry"] = App! });
                w.WriteInt32(0);
            });
        }
        catch (DBusExceptionBase)
        {
            // The log and the key's warning sign say it too.
        }
    }

    // ---- closing ----

    /// <summary>
    /// Closes a program that the Flatpak can't see. KDE closes its windows as their own close button would. By force,
    /// or on another desktop, it takes the permission to leave the sandbox. False when there was nothing to close.
    /// </summary>
    public static async Task<bool> CloseAsync(string program, bool force)
    {
        if (!force)
        {
            using var bus = await LinuxBus.ConnectAsync();
            if (bus is not null && await bus.HasServiceAsync(KWin))
                return await CloseWindowsAsync(bus, program, LinuxRuntimeFolder.Path ?? Path.GetTempPath());
        }
        using var ending = Start(new ProcessStartInfo("pkill") { ArgumentList = { force ? "-KILL" : "-TERM", "-x", "--", program } });
        if (ending is null)
            return false;
        await ending.WaitForExitAsync();
        return ending.ExitCode == 0;
    }

    /// <param name="folder">Where both Dockhand and the window manager see a file.</param>
    internal static async Task<bool> CloseWindowsAsync(DBusConnection bus, string program, string folder)
    {
        var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        bus.AddMethodHandler(new Answer(closed));
        // Works in Plasma 5 and 6. A Flatpak's windows are called org.mozilla.firefox, so the last part counts too.
        var script = $$"""
            var name = {{JsonSerializer.Serialize(program.ToLowerInvariant())}}, found = 0;
            function same(s) { s = String(s || "").toLowerCase(); return s == name || s.split(".").pop() == name; }
            (workspace.windowList ? workspace.windowList() : workspace.clientList()).forEach(function (w) {
                if (w.normalWindow && (same(w.resourceClass) || same(w.resourceName) || same(w.desktopFileName))) { found++; w.closeWindow(); }
            });
            callDBus("{{bus.UniqueName}}", "{{Answers}}", "{{Interface}}", "Closed", String(found));
            """;
        var file = Path.Combine(folder, ScriptName + ".js");
        await Closing.WaitAsync();
        try
        {
            await File.WriteAllTextAsync(file, script);
            await UnloadAsync(bus);
            await bus.CallAsync(KWin, "/Scripting", "org.kde.kwin.Scripting", "loadScript", "ss", (ref MessageWriter w) => { w.WriteString(file); w.WriteString(ScriptName); });
            await bus.CallAsync(KWin, "/Scripting", "org.kde.kwin.Scripting", "start");
            return await closed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException)
        {
            throw new InvalidOperationException(T($"KDE didn't close {program}: {ex.Message}", $"KDE hat {program} nicht geschlossen: {ex.Message}"), ex);
        }
        finally
        {
            try { await UnloadAsync(bus); } catch (DBusExceptionBase) { }
            Closing.Release();
        }
    }

    private static Task UnloadAsync(DBusConnection bus) =>
        bus.CallAsync(KWin, "/Scripting", "org.kde.kwin.Scripting", "unloadScript", "s", (ref MessageWriter w) => w.WriteString(ScriptName));

    private sealed class Answer(TaskCompletionSource<bool> closed) : IPathMethodHandler
    {
        public string Path => Answers;
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberAsString == "Closed" && context.Request.SignatureAsString == "s")
            {
                closed.TrySetResult(context.Request.GetBodyReader().ReadString() != "0");
                using var writer = context.CreateReplyWriter(null);
                context.Reply(writer.CreateMessage());
            }
            return ValueTask.CompletedTask;
        }
    }
}
