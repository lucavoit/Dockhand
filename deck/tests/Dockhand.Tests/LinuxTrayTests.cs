using Dockhand.Core;
using Dockhand.Core.Configuration;
using Dockhand.Core.Linux;
using Dockhand.Core.Popups;
using Dockhand.Core.Remote;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Dockhand.Host;
using Dockhand.Host.Linux;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

public sealed class LinuxTrayTests : IAsyncDisposable
{
    private const string Watcher = "org.kde.StatusNotifierWatcher", Item = "org.kde.StatusNotifierItem", Menu = "com.canonical.dbusmenu";

    private readonly string _root = Directory.CreateTempSubdirectory("dockhand-tray").FullName;
    private readonly TestBus _bus = TestBus.Start();
    private IHost? _host;

    /// <summary>What the installer asks for (Dockhand.Installer/Program.cs) that concerns the session's bus.</summary>
    internal static string[] FlatpakPermissions()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder!.FullName, "installer")))
            folder = folder.Parent;
        return [.. File.ReadLines(Path.Combine(folder.FullName, "installer", "Dockhand.Installer", "Program.cs"))
            .Select(l => System.Text.RegularExpressions.Regex.Match(l, "\"--(talk|own)-name=(.+?)\""))
            .Where(m => m.Success).Select(m => $"--{m.Groups[1].Value}={m.Groups[2].Value}")];
    }

    [Fact]
    public async Task The_sandbox_of_a_Flatpak_lets_the_icon_through()
    {
        var sandboxed = await _bus.ConnectAsFlatpakAsync(_root, FlatpakPermissions());
        Assert.SkipWhen(sandboxed is null, "needs xdg-dbus-proxy");
        var from = new TaskCompletionSource<string>();
        using var panel = await _bus.ServeAsync(Watcher, "/StatusNotifierWatcher", c =>
        {
            from.TrySetResult(c.Request.SenderAsString!);
            TestBus.Reply(c);
        });
        var runtime = await StartAsync(sandboxed);
        var icon = await from.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Dockhand", (await panel.GetAsync(icon, "/StatusNotifierItem", Item, "Title")).GetString());
        var second = Assert.Single(await ReadMenu(panel, icon), e => e.Text == "my__second");
        var updated = new TaskCompletionSource();
        using var watch = await panel.OnAsync(icon, "/MenuBar", Menu, "LayoutUpdated", static (m, _) => true, _ => updated.TrySetResult());
        await panel.CallAsync(icon, "/MenuBar", Menu, "Event", "isvu", (ref MessageWriter w) => { w.WriteInt32(second.Id); w.WriteString("clicked"); w.WriteVariant(0); w.WriteUInt32(0); });
        await Wait.Until(() => runtime.CurrentPage == "my_second");
        await updated.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private async Task<DeckRuntime> StartAsync(DBusConnection? trayBus = null)
    {
        var profile = Path.Combine(_root, "profile.json");
        File.WriteAllText(profile, """{ "pages": { "main": { "keys": [] }, "my_second": { "keys": [] } } }""");
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddDeckRuntime(new DeckPaths(profile, Path.Combine(_root, "data")), new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!));
        builder.Services.AddSingleton<RemoteServer>();
        builder.Services.AddSingleton(NewVersions.For(new DeckPaths(profile, Path.Combine(_root, "data"))));
        builder.Services.AddHostedService(sp => ActivatorUtilities.CreateInstance<LinuxTrayIcon>(sp).With(_bus, trayBus));
        builder.Services.AddHostedService(sp => ActivatorUtilities.CreateInstance<LinuxSession>(sp).With(_bus));
        _host = builder.Build();
        await _host.StartAsync();
        return _host.Services.GetRequiredService<DeckRuntime>();
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
        _bus.Dispose();
        TempFolder.Delete(_root);
    }

    [Fact]
    public async Task The_icon_registers_again_when_the_panel_comes_back()
    {
        await StartAsync();
        for (var i = 0; i < 2; i++)
        {
            var registered = new TaskCompletionSource<string>();
            using var panel = await _bus.ServeAsync(Watcher, "/StatusNotifierWatcher", c =>
            {
                registered.TrySetResult(c.Request.MemberAsString + " " + c.Request.GetBodyReader().ReadString());
                TestBus.Reply(c);
            });
            Assert.Equal("RegisterStatusNotifierItem /StatusNotifierItem", await registered.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }
    }

    [Fact]
    public async Task The_panel_can_read_the_icon_and_use_the_menu()
    {
        var runtime = await StartAsync();
        var from = new TaskCompletionSource<string>();
        using var panel = await _bus.ServeAsync(Watcher, "/StatusNotifierWatcher", c =>
        {
            from.TrySetResult(c.Request.SenderAsString!);
            TestBus.Reply(c);
        });
        var icon = await from.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var facts = await panel.GetAllAsync(icon, "/StatusNotifierItem", Item);
        Assert.Equal("Active", facts["Status"].GetString());
        Assert.Equal("/MenuBar", facts["Menu"].GetObjectPathAsString());
        Assert.Contains("AKP03E", facts["ToolTip"].GetItem(3).GetString());
        var picture = facts["IconPixmap"].GetItem(0);
        Assert.Equal(22, picture.GetItem(0).GetInt32());
        var pixels = picture.GetItem(2).GetArray<byte>();
        Assert.Equal(22 * 22 * 4, pixels.Length);
        Assert.Contains(Enumerable.Range(0, 22 * 22), i => pixels[4 * i] == 255 && pixels[4 * i + 1] > 200 && pixels[4 * i + 3] < 60); // amber, alpha first

        var entries = await ReadMenu(panel, icon);
        Assert.Contains(entries, e => e.Text == "Open editor" && e.Enabled);
        Assert.Contains(entries, e => e.Text == "Ajazz AKP03E (rev. 2) connected" && !e.Enabled);
        Assert.DoesNotContain(entries, e => e.Text?.StartsWith("On-screen deck", StringComparison.Ordinal) == true); // nothing to show it with
        var second = Assert.Single(entries, e => e.Text == "my__second");

        await panel.CallAsync(icon, "/MenuBar", Menu, "Event", "isvu", (ref MessageWriter w) => { w.WriteInt32(second.Id); w.WriteString("clicked"); w.WriteVariant(0); w.WriteUInt32(0); });
        await Wait.Until(() => runtime.CurrentPage == "my_second");
        Assert.True(Assert.Single(await ReadMenu(panel, icon), e => e.Text == "my__second").Checked);

        // What nobody knows gets an error, not silence.
        await Assert.ThrowsAnyAsync<DBusExceptionBase>(() => panel.CallAsync(icon, "/MenuBar", Menu, "Nonsense"));
    }

    [Fact]
    public async Task The_screensaver_follows_the_lock_screen()
    {
        var runtime = await StartAsync();
        using var desktop = await _bus.ServeAsync("org.freedesktop.ScreenSaver", "/ScreenSaver", _ => { });
        void Lock(bool on) => TestBus.Signal(desktop, "/ScreenSaver", "org.freedesktop.ScreenSaver", "ActiveChanged", "b", (ref MessageWriter w) => w.WriteBool(on));
        Lock(true);
        await Wait.Until(() => runtime.IsScreensaverOn);
        Lock(false);
        await Wait.Until(() => !runtime.IsScreensaverOn);
    }

    [Fact]
    public async Task Waking_up_opens_the_deck_afresh()
    {
        var runtime = await StartAsync();
        runtime.ResumeDelay = TimeSpan.FromMilliseconds(20);
        var watcher = _host!.Services.GetRequiredService<DeviceWatcher>();
        var before = watcher.Current;
        using var logind = await _bus.ServeAsync("org.freedesktop.login1", "/org/freedesktop/login1", _ => { });
        TestBus.Signal(logind, "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "PrepareForSleep", "b", (ref MessageWriter w) => w.WriteBool(false));
        await Wait.Until(() => watcher.Current is { } now && !ReferenceEquals(now, before));
    }

    [Fact]
    public void Only_one_instance_holds_the_lock()
    {
        var file = Path.Combine(_root, "dockhand.lock");
        using (var first = SingleInstance.TakeFile(file))
        {
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TakeFile(file));
        }
        using var again = SingleInstance.TakeFile(file);
        Assert.NotNull(again);
    }

    [Fact]
    public void A_Flatpak_uses_the_folder_all_its_starts_share()
    {
        Assert.Null(LinuxRuntimeFolder.Find(null, null));
        Assert.Equal(_root, LinuxRuntimeFolder.Find(_root, null));
        Assert.Null(LinuxRuntimeFolder.Find(_root, "a.b"));
        Directory.CreateDirectory(Path.Combine(_root, "app", "a.b"));
        Assert.Equal(Path.Combine(_root, "app", "a.b"), LinuxRuntimeFolder.Find(_root, "a.b"));
    }

    private sealed record Shown(int Id, string? Text, bool Enabled, bool Checked);

    private static async Task<List<Shown>> ReadMenu(DBusConnection panel, string icon)
    {
        var result = new List<Shown>();
        void Add(VariantValue entry)
        {
            var facts = entry.GetItem(1).GetDictionary<string, VariantValue>();
            result.Add(new Shown(entry.GetItem(0).GetInt32(), facts.TryGetValue("label", out var l) ? l.GetString() : null,
                facts.TryGetValue("enabled", out var e) && e.GetBool(), facts.TryGetValue("toggle-state", out var t) && t.GetInt32() == 1));
            for (var i = 0; i < entry.GetItem(2).Count; i++)
                Add(entry.GetItem(2).GetItem(i));
        }
        var top = await panel.CallAsync(icon, "/MenuBar", Menu, "GetLayout", "iias", (ref MessageWriter w) => { w.WriteInt32(0); w.WriteInt32(-1); w.WriteArray(Array.Empty<string>()); }, static (m, _) =>
        {
            var reader = m.GetBodyReader();
            reader.ReadUInt32();
            reader.AlignStruct();
            reader.ReadInt32();
            reader.ReadDictionaryOfStringToVariantValue();
            return reader.ReadArrayOfVariantValue();
        });
        foreach (var entry in top)
            Add(entry);
        return result;
    }
}

internal static class LinuxTestExtensions
{
    public static LinuxTrayIcon With(this LinuxTrayIcon icon, TestBus bus, DBusConnection? instead)
    {
        icon.Connect = async () => instead ?? await bus.ConnectAsync();
        return icon;
    }

    public static LinuxSession With(this LinuxSession session, TestBus bus)
    {
        session.Connect = async _ => await bus.ConnectAsync();
        return session;
    }
}
