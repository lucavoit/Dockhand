#pragma warning disable CA1416 // skipped elsewhere; the analyzer can't see that
using System.Diagnostics;
using System.Runtime.InteropServices;
using Dockhand.Actions;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Linux;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Dockhand.Host;
using Dockhand.Host.Linux;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

/// <summary>Menus, ring and on-screen deck on a real X server that shows its picture nowhere, with synthetic mouse and keys.</summary>
public sealed partial class LinuxScreenTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-screen-").FullName;
    private readonly Dictionary<string, string?> _before = [];
    private Process? _server;
    private nint _display;

    public void Dispose()
    {
        foreach (var (name, value) in _before)
            Environment.SetEnvironmentVariable(name, value);
        if (_display != 0)
            X11.XCloseDisplay(_display);
        _server?.Kill();
        _server?.Dispose();
        TempFolder.Delete(_dir);
    }

    private const string Profile = """
        { "menus": {
            "All": { "look": "ring", "openWith": [ { "input": "Ctrl+Alt+J", "how": "hold" }, { "input": "Ctrl+Alt+K", "how": "press" } ], "entries": [
              { "title": "Top", "action": "note", "settings": { "what": "top" } }, { "title": "Right", "action": "note", "settings": { "what": "right" } },
              { "title": "Bottom", "action": "note", "settings": { "what": "bottom" } }, { "title": "Left", "action": "note", "settings": { "what": "left" } } ] },
            "List": { "seconds": 0, "openWith": [ { "input": "Ctrl+Alt+L" } ], "entries": [
              { "title": "One", "action": "note", "settings": { "what": "one" } }, { "title": "Two", "action": "note", "settings": { "what": "two" } }, { "title": "Three", "action": "note", "settings": { "what": "three" } } ] } },
          "inputs": [ { "chord": "Ctrl+Alt+Shift+F12", "control": "key", "index": 1 } ],
          "pages": { "main": { "keys": [ { "action": "note", "settings": { "what": "key one" } }, { "action": "note", "settings": { "what": "key two" } } ] } } }
        """;

    private void StartServer()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/usr/bin/Xvfb") && NativeLibrary.TryLoad("libXtst.so.6", out _), "needs Xvfb and libXtst");
        _server = Process.Start(new ProcessStartInfo("/usr/bin/Xvfb", ["-displayfd", "1", "-screen", "0", "1600x900x24", "-nolisten", "tcp"]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        _server.ErrorDataReceived += (_, _) => { };
        _server.BeginErrorReadLine();
        Set("DISPLAY", ":" + _server.StandardOutput.ReadLine());
        Set("WAYLAND_DISPLAY", null);
        _display = X11.XOpenDisplay(Environment.GetEnvironmentVariable("DISPLAY"));
        Assert.NotEqual(0, _display);
    }

    private void Set(string name, string? value)
    {
        _before.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    private IHost Build(Func<Task<DBusConnection?>>? bus = null)
    {
        var path = Path.Combine(_dir, "profile.json");
        File.WriteAllText(path, Profile);
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<RingTests.Ran>();
        builder.Services.AddDeckRuntime(new DeckPaths(path, Path.Combine(_dir, "data")), new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!));
        builder.Services.AddBuiltInActions();
        builder.Services.AddDeckAction<RingTests.NoteAction>("note");
        builder.Services.AddLinuxScreen();
        var host = builder.Build();
        host.Services.GetRequiredService<LinuxFront>().Connect = bus ?? (() => Task.FromResult<DBusConnection?>(null));
        host.Services.GetRequiredService<LinuxShortcuts>().Connect = bus ?? (() => Task.FromResult<DBusConnection?>(null));
        return host;
    }

    [Fact]
    public async Task Shortcuts_open_the_menus_and_mouse_and_keys_choose()
    {
        StartServer();
        using var host = Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        var ring = host.Services.GetRequiredService<ActionRing>();
        var menu = host.Services.GetRequiredService<SteeredMenu>();
        var ran = host.Services.GetRequiredService<RingTests.Ran>();
        var screen = host.Services.GetRequiredService<X11Screen>();
        var picture = ((LinuxRingScreen)host.Services.GetRequiredService<IRingScreen>()).Window;
        await Ready(screen);

        // Held: the ring opens at the pointer, and letting go takes what is under it.
        MoveTo(600, 400);
        Down(Ctrl, Alt, 'j');
        await Wait.Until(() => ring.IsHeld, because: "the shortcut is held");
        await Wait.Until(() => picture.IsShown);
        var (x, y, width, height) = Place(picture.Window);
        Assert.InRange(x + width / 2, 598, 602);
        Assert.InRange(y + height / 2, 398, 402);
        await Wait.Until(() => (Pixel(600, 400) & 0xffffff) != 0, because: "it is painted just after it appears");
        MoveTo(680, 400);
        await Wait.Until(() => ring.Chosen == "Right", because: "the pointer moved to it");
        Up('j', Alt, Ctrl);
        await Wait.Until(() => ran.All is ["right"], because: "letting go chose it");
        await Wait.Until(() => !picture.IsShown);

        // Pressed: it stays, and a click takes it.
        MoveTo(600, 400);
        Tap(Ctrl, Alt, 'k');
        await Wait.Until(() => ring.IsOpen);
        MoveTo(600, 320);
        await Wait.Until(() => ring.Chosen == "Top");
        Click(1);
        await Wait.Until(() => ran.All is ["right", "top"], because: "a click chose it");

        // A list: the wheel and an arrow key turn, Enter takes.
        Tap(Ctrl, Alt, 'l');
        await Wait.Until(() => menu.IsOpen);
        await Ready(screen);
        Click(5);
        Tap(Arrow);
        Tap(Enter);
        await Wait.Until(() => ran.All is ["right", "top", "three"], because: "wheel, arrow and Enter chose it");
        await Wait.Until(() => !menu.IsOpen);

        // The shortcut of an extra pad presses its key.
        Tap(Ctrl, Alt, Shift, F12);
        await Wait.Until(() => ran.All is ["right", "top", "three", "key two"]);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_on_screen_deck_takes_keys_and_clicks_and_gives_them_back()
    {
        StartServer();
        using var host = Build();
        await host.StartAsync(TestContext.Current.CancellationToken);
        var ran = host.Services.GetRequiredService<RingTests.Ran>();
        var deck = host.Services.GetRequiredService<LinuxDeckOverlay>();
        var screen = host.Services.GetRequiredService<X11Screen>();
        await Ready(screen);
        Tap(Ctrl, Alt, 'd');
        await Wait.Until(() => deck.Window.IsShown);
        await Ready(screen);
        Tap('1');
        await Wait.Until(() => ran.All is ["key one"]);
        var (x, y, width, height) = Place(deck.Window.Window);
        Assert.InRange(x + width, 1590, 1650); // bottom right, with the shadow over the edge
        Assert.InRange(y + height, 890, 950);
        MoveTo(x + width / 2, y + 110); // the second key of the first row
        Click(1);
        await Wait.Until(() => ran.All is ["key one", "key two"]);
        Tap(Escape);
        await Wait.Until(() => !deck.Window.IsShown);
        await Ready(screen);
        Tap('1');
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(["key one", "key two"], ran.All); // the key belongs to the other programs again
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task KDE_gets_the_shortcuts_and_says_what_is_in_front()
    {
        StartServer();
        using var bus = TestBus.Start();
        Dictionary<string, int> registered = [];
        string? script = null, caller = null;
        using var kde = await bus.ServeAsync("org.kde.kglobalaccel", "/kglobalaccel", c =>
        {
            var reader = c.Request.GetBodyReader();
            switch (c.Request.MemberAsString)
            {
                case "setShortcutKeys":
                    var action = reader.ReadArrayOfString();
                    var end = reader.ReadArrayStart(DBusType.Struct);
                    reader.HasNext(end);
                    reader.AlignStruct();
                    var sequence = reader.ReadArrayOfInt32();
                    lock (registered)
                        registered[action[1]] = sequence[0];
                    TestBus.Reply(c, "a(ai)", (ref MessageWriter w) =>
                    {
                        var all = w.WriteArrayStart(DBusType.Struct);
                        w.WriteStructureStart();
                        w.WriteArray(sequence);
                        w.WriteArrayEnd(all);
                    });
                    break;
                case "unregister":
                    reader.ReadString();
                    lock (registered)
                        registered.Remove(reader.ReadString());
                    TestBus.Reply(c, "b", (ref MessageWriter w) => w.WriteBool(true));
                    break;
                default:
                    TestBus.Reply(c);
                    break;
            }
        });
        using var kwin = await bus.ServeAsync("org.kde.KWin", "/Scripting", c =>
        {
            caller = c.Request.SenderAsString;
            if (c.Request.MemberAsString == "loadScript")
            {
                script = File.ReadAllText(c.Request.GetBodyReader().ReadString());
                TestBus.Reply(c, "i", (ref MessageWriter w) => w.WriteInt32(0));
            }
            else if (c.Request.MemberAsString == "unloadScript")
                TestBus.Reply(c, "b", (ref MessageWriter w) => w.WriteBool(true));
            else
                TestBus.Reply(c);
        });
        using var host = Build(async () => await bus.ConnectAsync());
        await host.StartAsync(TestContext.Current.CancellationToken);
        string[] Registered()
        {
            lock (registered)
                return [.. registered.Keys.Order()];
        }
        await Wait.Until(() => Registered() is ["deck", "input-0", ..] all && all.Count(a => a.StartsWith("menu-", StringComparison.Ordinal)) >= 3); // and the ready-made ones
        Assert.Equal(0x04000000 | 0x08000000 | 'D', registered["deck"]);

        await Wait.Until(() => script is not null);
        Assert.Contains(caller!, script);
        var front = host.Services.GetRequiredService<LinuxFront>();
        await kwin.CallAsync(caller!, "/Front", "io.github.lucavoit.Dockhand.Front", "Tell", "s", (ref MessageWriter w) => w.WriteString("org.kde.kate\n\n0\n0\n0\n0.1"));
        await Wait.Until(() => front.Program == "kate");
        var area = host.Services.GetRequiredService<X11Screen>().Ask(() => front.WorkArea(host.Services.GetRequiredService<X11Screen>()), default);
        Assert.Equal(new WorkArea(0, 0, 1600, 810, 1), area); // the panel at the bottom stays free

        var menu = host.Services.GetRequiredService<SteeredMenu>();
        string id;
        lock (registered)
            id = registered.Single(r => r.Value == (0x04000000 | 0x08000000 | 'L')).Key;
        void Tell(string signal, string shortcut) => TestBus.Signal(kde, "/component/dockhand", "org.kde.kglobalaccel.Component", signal, "ssx",
            (ref MessageWriter w) => { w.WriteString("dockhand"); w.WriteString(shortcut); w.WriteInt64(0); });
        Tell("globalShortcutPressed", id);
        Tell("globalShortcutReleased", id);
        await Wait.Until(() => menu.IsOpen);
        await Wait.Until(() => Registered().Contains("open-close")); // Escape, only while it is open
        Tell("globalShortcutPressed", "open-close");
        await Wait.Until(() => !menu.IsOpen && !Registered().Contains("open-close"));
        await host.StopAsync(TestContext.Current.CancellationToken);
        Assert.Empty(Registered());
    }

    [Theory]
    [InlineData("org.kde.kate", "kate")]
    [InlineData("com.spotify.Client", "spotify")]
    [InlineData("firefox", "firefox")]
    [InlineData("Gimp-2.10", "gimp-2.10")]
    [InlineData("io.github.lucavoit.Dockhand", null)]
    [InlineData("", null)]
    public void Programs_get_short_names(string window, string? expected) => Assert.Equal(expected, LinuxFront.ProgramOf(window));

    [Theory]
    [InlineData("Xft.antialias:\t1\nXft.dpi:\t144\n", 1.5f)]
    [InlineData("Xft.dpi: nonsense", 1)]
    [InlineData(null, 1)]
    public void The_scale_comes_from_the_desktops_setting(string? resources, float expected) => Assert.Equal(expected, X11Screen.ScaleFrom(resources));

    [Fact]
    public void Shift_and_Tab_is_a_key_of_its_own_for_KDE() =>
        Assert.Equal(0x02000000 | 0x01000002, LinuxKeys.Qt(new Hotkey(Hotkey.Shift, 0x09)));

    // ---- synthetic input ----

    private const uint Ctrl = 0xffe3, Alt = 0xffe9, Shift = 0xffe1, F12 = 0xffc9, Arrow = 0xff54, Enter = 0xff0d, Escape = 0xff1b;

    /// <summary>Everything asked of the screen before has reached the server: the shortcuts are there.</summary>
    private static async Task Ready(X11Screen screen)
    {
        await Task.Delay(150);
        Assert.True(screen.Ask(() => X11.XSync(screen.Display, 0) != -1, false));
    }

    private void Down(params uint[] keys) => Send(keys, 1);
    private void Up(params uint[] keys) => Send(keys, 0);

    private void Tap(params uint[] keys)
    {
        Down(keys);
        Up([.. keys.Reverse()]);
    }

    private void Send(uint[] keys, int down)
    {
        foreach (var key in keys)
            XTestFakeKeyEvent(_display, X11.XKeysymToKeycode(_display, (nint)key), down, 0);
        X11.XFlush(_display);
    }

    private void Click(uint button)
    {
        XTestFakeButtonEvent(_display, button, 1, 0);
        XTestFakeButtonEvent(_display, button, 0, 0);
        X11.XFlush(_display);
    }

    private void MoveTo(int x, int y)
    {
        XTestFakeMotionEvent(_display, 0, x, y, 0);
        X11.XSync(_display, 0);
    }

    private (int X, int Y, int Width, int Height) Place(nint window)
    {
        XGetGeometry(_display, window, out _, out var x, out var y, out var width, out var height, out _, out _);
        return (x, y, (int)width, (int)height);
    }

    private long Pixel(int x, int y)
    {
        var image = XGetImage(_display, X11.XDefaultRootWindow(_display), x, y, 1, 1, -1, 2);
        var pixel = XGetPixel(image, 0, 0);
        X11.XFree(image);
        return pixel;
    }

    [LibraryImport("libXtst.so.6")] private static partial int XTestFakeKeyEvent(nint display, uint code, int down, nint delay);
    [LibraryImport("libXtst.so.6")] private static partial int XTestFakeButtonEvent(nint display, uint button, int down, nint delay);
    [LibraryImport("libXtst.so.6")] private static partial int XTestFakeMotionEvent(nint display, int screen, int x, int y, nint delay);
    [LibraryImport("libX11.so.6")] private static partial int XGetGeometry(nint display, nint window, out nint root, out int x, out int y, out uint width, out uint height, out uint border, out uint depth);
    [LibraryImport("libX11.so.6")] private static partial nint XGetImage(nint display, nint window, int x, int y, uint width, uint height, nint planes, int format);
    [LibraryImport("libX11.so.6")] private static partial long XGetPixel(nint image, int x, int y);
}
