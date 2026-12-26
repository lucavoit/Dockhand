#pragma warning disable CA1416 // only reached on Windows; the analyzer can't see that inside lambdas
using System.Runtime.InteropServices;
using Dockhand.Actions;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;
using Dockhand.Device;
using Dockhand.Host.Tray;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dockhand.Tests;

/// <summary>Windows only, with the real mouse hook, shortcut and window: synthetic input opens the ring and chooses.</summary>
public sealed class RingWindowsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-ringwin-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Profile = """
        { "menus": {
            "All": { "preset": "everywhere", "look": "ring", "openWith": [ { "input": "MiddleClick", "how": "hold", "inFullScreen": true }, { "input": "Ctrl+Alt+F7", "how": "press" } ], "entries": [
              { "title": "Top", "action": "note", "settings": { "what": "top" } }, { "title": "Right", "action": "note", "settings": { "what": "right" } },
              { "title": "Bottom", "action": "note", "settings": { "what": "bottom" } }, { "title": "Left", "action": "note", "settings": { "what": "left" } } ] },
            "List": { "seconds": 0, "openWith": [ { "input": "Ctrl+Alt+F8" } ], "entries": [
              { "title": "One", "action": "note", "settings": { "what": "one" } }, { "title": "Two", "action": "note", "settings": { "what": "two" } }, { "title": "Three", "action": "note", "settings": { "what": "three" } } ] } },
          "pages": { "main": {} } }
        """;

    [Fact]
    public async Task The_mouse_and_a_shortcut_open_the_ring_and_choose()
    {
        if (!OperatingSystem.IsWindows())
            return;
        var path = Path.Combine(_dir, "profile.json");
        File.WriteAllText(path, Profile);
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<RingTests.Ran>();
        builder.Services.AddDeckRuntime(new DeckPaths(path, Path.Combine(_dir, "data")), new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!));
        builder.Services.AddBuiltInActions();
        builder.Services.AddDeckAction<RingTests.NoteAction>("note");
        builder.Services.AddSingleton<IPopupDisplay, PopupOverlay>();
        builder.Services.AddSingleton<IRingScreen, RingScreen>();
        builder.Services.AddSingleton<MenuWatcher>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<MenuWatcher>());
        using var host = builder.Build();
        await host.StartAsync();
        var ring = host.Services.GetRequiredService<ActionRing>();
        var ran = host.Services.GetRequiredService<RingTests.Ran>();
        var screen = (RingScreen)host.Services.GetRequiredService<IRingScreen>();
        var watcher = host.Services.GetRequiredService<MenuWatcher>();
        Assert.True(watcher.WatchesMouse);
        Assert.False(watcher.WatchesKeyboard); // only while it is open

        MoveTo(600, 400);
        await Task.Delay(100);
        var (x, y) = screen.Pointer;
        var scale = screen.AreaAt(x, y).Scale;
        mouse_event(MiddleDown, 0, 0, 0, 0);
        await Wait.Until(() => ring.IsHeld, because: "the middle button is held");
        await Wait.Until(() => IsWindowVisible(screen.Window), because: "the ring is on the screen");
        Assert.NotEqual(screen.Window, GetForegroundWindow());
        Assert.True(GetWindowRect(screen.Window, out var r));
        Assert.InRange((r.Left + r.Right) / 2, x - 2, x + 2); // its middle is at the pointer
        Assert.InRange((r.Top + r.Bottom) / 2, y - 2, y + 2);
        MoveTo(600 + (int)(80 * scale), 400);
        await Wait.Until(() => ring.Chosen == "Right", because: "the pointer moved to it");
        mouse_event(MiddleUp, 0, 0, 0, 0);
        await Wait.Until(() => ran.All is ["right"], because: "letting go chose it");
        await Wait.Until(() => !IsWindowVisible(screen.Window), because: "it closed");

        // A quick click is passed on and must not open the ring by itself again.
        MoveTo(600, 400);
        mouse_event(MiddleDown, 0, 0, 0, 0);
        mouse_event(MiddleUp, 0, 0, 0, 0);
        await Task.Delay(400);
        Assert.False(ring.IsOpen);

        Shortcut(0x76);
        await Wait.Until(() => ring.IsOpen, because: "the shortcut opens it");
        Assert.False(ring.IsHeld);
        await Wait.Until(() => watcher.WatchesKeyboard);
        MoveTo(600, 400 - (int)(80 * scale));
        await Wait.Until(() => ring.Chosen == "Top");
        mouse_event(LeftDown, 0, 0, 0, 0);
        mouse_event(LeftUp, 0, 0, 0, 0);
        await Wait.Until(() => ran.All is ["right", "top"], because: "a click chose it");
        await Wait.Until(() => !watcher.WatchesKeyboard && watcher.WatchesMouse);

        // A list opened by its own shortcut: the wheel turns, a click chooses. The keys of a test count as typed by a program, which must not steer it.
        var menu = host.Services.GetRequiredService<SteeredMenu>();
        Shortcut(0x77);
        await Wait.Until(() => menu.IsOpen && watcher.WatchesKeyboard, because: "its shortcut opens the list");
        Assert.False(ring.IsOpen);
        Tap(0x0D);
        mouse_event(Wheel, 0, 0, -120, 0);
        mouse_event(Wheel, 0, 0, -120, 0);
        mouse_event(LeftDown, 0, 0, 0, 0);
        mouse_event(LeftUp, 0, 0, 0, 0);
        await Wait.Until(() => ran.All is ["right", "top", "three"], because: "the wheel and a click chose it");
        await Wait.Until(() => !watcher.WatchesKeyboard);
        await host.StopAsync();
        Assert.False(watcher.WatchesMouse);
    }

    private static void Tap(int key)
    {
        keybd_event((byte)key, 0, 0, 0);
        keybd_event((byte)key, 0, 2, 0);
    }

    /// <summary>With Ctrl and Alt.</summary>
    private static void Shortcut(int key)
    {
        keybd_event(0x11, 0, 0, 0);
        keybd_event(0x12, 0, 0, 0);
        Tap(key);
        keybd_event(0x12, 0, 2, 0);
        keybd_event(0x11, 0, 2, 0);
    }

    /// <summary>The last pixel as a mouse does it: what SetCursorPos does alone, no hook gets to see.</summary>
    private static void MoveTo(int x, int y)
    {
        SetCursorPos(x - 1, y);
        mouse_event(Move, 1, 0, 0, 0);
    }

    private const int Move = 1, LeftDown = 2, LeftUp = 4, MiddleDown = 0x20, MiddleUp = 0x40, Wheel = 0x800;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
}
