using System.Globalization;
using Dockhand.Core.Linux;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

namespace Dockhand.Host.Linux;

/// <summary>The part of a monitor that panels leave free, in physical pixels.</summary>
internal readonly record struct WorkArea(int Left, int Top, int Right, int Bottom, float Scale);

/// <summary>
/// Which program is in front, and on which monitor. Wayland keeps that from programs, but KDE's window manager
/// runs small scripts that may say it: this one tells Dockhand whenever another window comes to the front.
/// On X11 the window manager writes it on the screen for everybody.
/// </summary>
internal sealed class LinuxFront(X11Screen screen, ILogger<LinuxFront> log) : IHostedService
{
    private const string KWin = "org.kde.KWin", Scripting = "org.kde.kwin.Scripting", ScriptName = "dockhand-front", PointerScript = "dockhand-pointer";
    private const string Path = "/Front", Interface = "io.github.madebyotters.Dockhand.Front";

    private sealed record Place(string Monitor, double Left, double Top, double GapRight, double GapBottom);

    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private DBusConnection? _bus;
    private IDisposable? _watch;
    private volatile string? _program;
    private volatile Place? _place;

    /// <summary>Null for none, and for Dockhand itself: the editor must not switch the page being edited.</summary>
    public string? Program => _program;

    public event Action? Changed;

    /// <summary>Tests use a bus of their own.</summary>
    internal Func<Task<DBusConnection?>> Connect { get; set; } = () => LinuxBus.ConnectAsync();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _bus = await Connect();
            if (_bus is not null && await _bus.HasServiceAsync(KWin))
            {
                _bus.AddMethodHandler(new Listener(OnTold));
                // Again whenever the window manager starts anew: it forgets its scripts.
                _watch = await _bus.WatchServiceAsync(KWin, there =>
                {
                    if (there)
                        _ = LoadScriptAsync();
                });
                return;
            }
        }
        catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
        {
            log.LogWarning("KDE doesn't say which program is in front: {Message}", ex.Message);
        }
        if (X11Screen.IsWayland)
            log.LogInformation("This desktop doesn't say which program is in front, so pages don't follow it");
        else
            screen.Post(() =>
            {
                var active = X11.XInternAtom(screen.Display, "_NET_ACTIVE_WINDOW", 0);
                screen.ListenToProperties(e =>
                {
                    if (e.Type == X11.PropertyNotify && e.Atom == active)
                        ReadX11();
                });
                ReadX11();
            });
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _watch?.Dispose();
        try
        {
            if (_watch is not null && _bus is not null)
                await Task.WhenAll(UnloadAsync(ScriptName), UnloadAsync(PointerScript)).WaitAsync(TimeSpan.FromSeconds(1), cancellationToken);
        }
        catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException or OperationCanceledException)
        {
            // It went first.
        }
        _bus?.Dispose();
    }

    // ---- KDE ----

    // Works in Plasma 5 and 6, which name a few things differently.
    private static string Script(string to) => $$"""
        function tell(w) {
            if (!w) return;
            var all = workspace.clientArea(KWin.ScreenArea, w), free = workspace.clientArea(KWin.MaximizeArea, w);
            callDBus("{{to}}", "{{Path}}", "{{Interface}}", "Tell", [String(w.resourceClass), w.output && w.output.name ? w.output.name : "", all.x, all.y,
                (all.x + all.width - free.x - free.width) / all.width, (all.y + all.height - free.y - free.height) / all.height].join("\n"));
        }
        (workspace.windowActivated || workspace.clientActivated).connect(tell);
        tell(workspace.activeWindow || workspace.activeClient);
        """;

    private static string PointerLines(string to) => $$"""
        var at = workspace.cursorPos, all = workspace.virtualScreenGeometry;
        callDBus("{{to}}", "{{Path}}", "{{Interface}}", "Tell", [(at.x - all.x) / all.width, (at.y - all.y) / all.height].join("\n"));
        """;

    private volatile TaskCompletionSource<(double X, double Y)?>? _pointer;

    /// <summary>Where the mouse pointer is, as a share of all monitors together. Null where KDE isn't there to ask.</summary>
    public async Task<(double X, double Y)?> AskPointerAsync()
    {
        if (_watch is null)
            return null;
        var answer = _pointer = new TaskCompletionSource<(double X, double Y)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        return await RunScriptAsync(PointerScript, PointerLines(_bus!.UniqueName!)) ? await answer.Task : null;
    }

    private Task LoadScriptAsync() => RunScriptAsync(ScriptName, Script(_bus!.UniqueName!));

    private async Task<bool> RunScriptAsync(string name, string lines)
    {
        try
        {
            var bus = _bus!;
            // The window manager reads the file itself, so inside a Flatpak it must be where both see it.
            var file = System.IO.Path.Combine(LinuxRuntimeFolder.Path ?? System.IO.Path.GetTempPath(), name + ".js");
            if (!_written.Contains(name))
            {
                await File.WriteAllTextAsync(file, lines);
                _written.Add(name);
            }
            await UnloadAsync(name);
            await bus.CallAsync<int>(KWin, "/Scripting", Scripting, "loadScript", "ss", (ref MessageWriter w) => { w.WriteString(file); w.WriteString(name); }, static (m, _) => m.GetBodyReader().ReadInt32());
            await bus.CallAsync(KWin, "/Scripting", Scripting, "start");
            return true;
        }
        catch (Exception ex) when (ex is DBusExceptionBase or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            log.LogWarning("KDE doesn't say what is on the screen: {Message}", ex.Message);
            return false;
        }
    }

    private readonly HashSet<string> _written = [];

    private Task UnloadAsync(string name) =>
        _bus!.CallAsync<bool>(KWin, "/Scripting", Scripting, "unloadScript", "s", (ref MessageWriter w) => w.WriteString(name), static (m, _) => m.GetBodyReader().ReadBool());

    private void OnTold(string told)
    {
        static double Number(string text) => double.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : 0;
        var parts = told.Split('\n');
        if (parts is [var x, var y])
            _pointer?.TrySetResult((Number(x), Number(y)));
        if (parts is not [var program, var monitor, var left, var top, var right, var bottom])
            return;
        _place = new Place(monitor, Number(left), Number(top), Number(right), Number(bottom));
        Set(program);
    }

    private sealed class Listener(Action<string> told) : IPathMethodHandler
    {
        public string Path => LinuxFront.Path;
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            if (context.Request.MemberAsString == "Tell" && context.Request.SignatureAsString == "s")
            {
                told(context.Request.GetBodyReader().ReadString());
                using var writer = context.CreateReplyWriter(null);
                context.Reply(writer.CreateMessage());
            }
            return ValueTask.CompletedTask;
        }
    }

    // ---- X11 ----

    private void ReadX11()
    {
        if (screen.Numbers(screen.Root, "_NET_ACTIVE_WINDOW") is not [var id, ..] || id == 0)
            return;
        var window = (nint)id;
        if (X11.XTranslateCoordinates(screen.Display, window, screen.Root, 0, 0, out var x, out var y, out _) != 0)
        {
            var monitor = screen.Monitors().FirstOrDefault(m => m.Has(x, y));
            // The free part of all monitors together: right for a panel at the outer edge, which is where they are.
            if (monitor.Right != 0 && screen.Numbers(screen.Root, "_NET_WORKAREA") is [var left, var top, var width, var height, ..])
                _place = new Place(monitor.Name, monitor.Left, monitor.Top, Math.Max(0, monitor.Right - left - width) / (double)(monitor.Right - monitor.Left), Math.Max(0, monitor.Bottom - top - height) / (double)(monitor.Bottom - monitor.Top));
        }
        if (screen.Text(window, "WM_CLASS")?.Split('\0', StringSplitOptions.RemoveEmptyEntries) is [.., var name])
            Set(name);
    }

    // ---- both ----

    /// <summary>Called on the screen's thread. The corner of the screen you are working on, as far as it is known.</summary>
    public WorkArea WorkArea(X11Screen on)
    {
        var place = _place;
        var monitors = on.Monitors();
        var at = monitors.FirstOrDefault(m => place is not null && m.Name == place.Monitor);
        if (at.Right == 0)
            at = monitors.FirstOrDefault(m => place is not null && m.Has((int)place.Left, (int)place.Top));
        if (at.Right == 0)
            at = monitors.FirstOrDefault(m => m.Primary);
        if (at.Right == 0)
            at = monitors[0];
        var (right, bottom) = place is null ? (0, 0) : ((int)(place.GapRight * (at.Right - at.Left)), (int)(place.GapBottom * (at.Bottom - at.Top)));
        return new WorkArea(at.Left, at.Top, at.Right - right, at.Bottom - bottom, on.Scale());
    }

    private void Set(string window)
    {
        var program = ProgramOf(window);
        if (program == _program)
            return;
        _program = program;
        Changed?.Invoke();
        if (program is null)
            return;
        lock (_seen)
        {
            // The editor offers them for a page, and it can't look for itself.
            if (_seen.Add(program))
                TryWrite();
        }
    }

    private void TryWrite()
    {
        if (LinuxRuntimeFolder.ProgramsFile is not { } file)
            return;
        try
        {
            File.WriteAllLines(file, _seen.Order(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogDebug("The list of programs wasn't saved: {Message}", ex.Message);
        }
    }

    /// <summary>"org.kde.kate" is Kate and "com.spotify.Client" Spotify. Null for Dockhand.</summary>
    internal static string? ProgramOf(string window)
    {
        var name = window.Trim();
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3)
            name = parts[^1].ToLowerInvariant() is "client" or "app" or "desktop" ? parts[^2] : parts[^1];
        name = name.ToLowerInvariant();
        return name is "" or "dockhand" ? null : name;
    }
}
