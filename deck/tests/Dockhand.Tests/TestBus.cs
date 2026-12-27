using System.Diagnostics;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

/// <summary>A D-Bus of its own for one test, so that stand-ins can take the desktop's names.</summary>
internal sealed class TestBus : IDisposable
{
    private readonly Process _daemon;
    private Process? _proxy;

    private TestBus(Process daemon, string address) => (_daemon, Address) = (daemon, address);

    public string Address { get; }

    public static TestBus Start()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/usr/bin/dbus-daemon"), "needs dbus-daemon");
        var daemon = Process.Start(new ProcessStartInfo("/usr/bin/dbus-daemon", ["--session", "--nofork", "--print-address=1"]) { RedirectStandardOutput = true })!;
        return new TestBus(daemon, daemon.StandardOutput.ReadLine()!);
    }

    public async Task<DBusConnection> ConnectAsync() => (await LinuxBus.ConnectToAsync(Address))!;

    /// <summary>
    /// The bus as a Flatpak sees it: through the same filter, with these of its permissions. Null without the filter program.
    /// </summary>
    public async Task<DBusConnection?> ConnectAsFlatpakAsync(string folder, params string[] permissions)
    {
        if (!File.Exists("/usr/bin/xdg-dbus-proxy"))
            return null;
        var socket = Path.Combine(folder, "proxy");
        _proxy = Process.Start("/usr/bin/xdg-dbus-proxy", [Address, socket, "--filter", .. permissions]);
        await Wait.Until(() => File.Exists(socket));
        return await LinuxBus.ConnectToAsync("unix:path=" + socket);
    }

    /// <summary>A connection that owns a name and answers calls to a path.</summary>
    public async Task<DBusConnection> ServeAsync(string name, string path, Action<MethodContext> handle, bool children = false)
    {
        var bus = await ConnectAsync();
        bus.AddMethodHandler(new Handler(path, handle, children));
        await bus.RequestNameAsync(name);
        return bus;
    }

    public static void Reply(MethodContext context, string? signature = null, LinuxBus.WriteBody? body = null)
    {
        var writer = context.CreateReplyWriter(signature);
        body?.Invoke(ref writer);
        context.Reply(writer.CreateMessage());
        writer.Dispose();
    }

    public static void Signal(DBusConnection bus, string path, string on, string name, string? signature = null, LinuxBus.WriteBody? body = null)
    {
        var writer = bus.GetMessageWriter();
        writer.WriteSignalHeader(null, path, on, name, signature);
        body?.Invoke(ref writer);
        Assert.True(bus.TrySendMessage(writer.CreateMessage()));
        writer.Dispose();
    }

    public void Dispose()
    {
        _proxy?.Kill();
        _proxy?.Dispose();
        _daemon.Kill();
        _daemon.Dispose();
    }

    private sealed class Handler(string path, Action<MethodContext> handle, bool children) : IPathMethodHandler
    {
        public string Path => path;
        public bool HandlesChildPaths => children;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            handle(context);
            return default;
        }
    }
}
