using System.Threading.Channels;
using Dockhand.Core.Configuration;
using Dockhand.Core.Linux;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

namespace Dockhand.Host.Linux;

/// <summary>
/// Shortcuts that work whatever program is in front. KDE keeps them in one place and says when one is pressed
/// and let go, on X11 and Wayland alike. On other X11 desktops Dockhand asks the screen for the keys itself.
/// Other Wayland desktops (GNOME) show the user a dialog with all of them (<see cref="PortalShortcuts"/>).
/// </summary>
internal sealed class LinuxShortcuts(X11Screen screen, DeckPaths paths, ILogger<LinuxShortcuts> log) : IHostedService
{
    private const string Kde = "org.kde.kglobalaccel", KdePath = "/kglobalaccel", KdeInterface = "org.kde.KGlobalAccel", Component = "dockhand";

    /// <summary>
    /// One shortcut. <paramref name="Repeats"/> lets a held key count again and again, as a pad's knob may send it.
    /// <paramref name="Brief"/> ones exist only while a menu or the on-screen deck is open, too short for a desktop that asks the user first.
    /// </summary>
    internal sealed record Shortcut(string Id, string Text, Hotkey Hotkey, Action Down, Action? Up = null, bool Repeats = false, bool Brief = false);

    private readonly Channel<Func<Task>> _work = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Shortcut> _all = [];
    private readonly HashSet<string> _held = [];
    private DBusConnection? _bus;
    private IDisposable? _watch, _pressed, _released;
    private bool _kde, _x11;
    private PortalShortcuts? _portal;
    private Task? _worker;

    /// <summary>Tests use a bus of their own.</summary>
    internal Func<Task<DBusConnection?>> Connect { get; set; } = () => LinuxBus.ConnectAsync();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _bus = await Connect();
            if (_bus is not null && await _bus.HasServiceAsync(Kde))
            {
                _kde = true;
                _pressed = await _bus.OnAsync(Kde, "/component/" + Component, "org.kde.kglobalaccel.Component", "globalShortcutPressed", ReadAction, Press);
                _released = await _bus.OnAsync(Kde, "/component/" + Component, "org.kde.kglobalaccel.Component", "globalShortcutReleased", ReadAction, LetGo);
                var first = true;
                _watch = await _bus.WatchServiceAsync(Kde, there =>
                {
                    if (there && !first)
                        _work.Writer.TryWrite(AgainAsync);
                    first = false;
                });
            }
        }
        catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
        {
            log.LogWarning("KDE's shortcuts can't be used: {Message}", ex.Message);
        }
        _x11 = !_kde && !X11Screen.IsWayland && screen.IsAvailable;
        if (_x11)
            screen.Post(() => screen.ListenToKeys(OnX11));
        else if (!_kde)
            _work.Writer.TryWrite(StartPortalAsync); // first in line; the portal may take a while after signing in
        _worker = Task.Run(WorkAsync, CancellationToken.None);
    }

    /// <summary>How long the set must stay the same before the desktop hears of it. Tests don't wait.</summary>
    internal TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(1);

    private async Task StartPortalAsync()
    {
        if (_bus is not null)
        {
            var portal = new PortalShortcuts(_bus, Path.Combine(paths.DataDirectory, "shortcuts-allowed.json"), Settle, t => OnPortal(t, Press), t => OnPortal(t, LetGo), log);
            if (await portal.StartAsync())
            {
                _portal = portal;
                return;
            }
            portal.Dispose();
        }
        log.LogWarning("This desktop has no shortcuts Dockhand could use");
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _portal?.Dispose(); // before the shortcuts go, or their removal would count as the user's
        string[] ids;
        lock (_gate)
            ids = [.. _all.Keys];
        Remove(ids);
        _work.Writer.TryComplete();
        if (_worker is not null)
            await _worker.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _watch?.Dispose();
        _pressed?.Dispose();
        _released?.Dispose();
        _bus?.Dispose();
    }

    /// <summary>Never waits. A shortcut another program has is left to it, with a line in the log.</summary>
    public void Add(params IReadOnlyList<Shortcut> shortcuts)
    {
        lock (_gate)
            foreach (var s in shortcuts)
                _all[s.Id] = s;
        _work.Writer.TryWrite(async () =>
        {
            foreach (var s in shortcuts)
                if (IsWanted(s))
                    await RegisterAsync(s);
            TellPortal(shortcuts);
        });
    }

    public void Remove(params IReadOnlyList<string> ids)
    {
        List<Shortcut> gone = [];
        lock (_gate)
            foreach (var id in ids)
                if (_all.Remove(id, out var s))
                {
                    gone.Add(s);
                    // Whoever waits for the key to come up hears it now, or would wait for ever.
                    if (_held.Remove(id) && s.Up is { } up)
                        up();
                }
        _work.Writer.TryWrite(async () =>
        {
            foreach (var s in gone)
                await UnregisterAsync(s);
            TellPortal(gone);
        });
    }

    // ---- the portal, which always takes all of them together ----

    private void TellPortal(IReadOnlyList<Shortcut> changed)
    {
        if (_portal is null || changed.All(s => s.Brief))
            return;
        Shortcut[] all;
        lock (_gate)
            all = [.. _all.Values];
        _portal.Want([.. all.Where(s => !s.Brief && LinuxKeys.Portal(s.Hotkey) is not null).Select(s => new PortalShortcuts.Wanted(LinuxKeys.Portal(s.Hotkey)!, s.Text))]);
    }

    private void OnPortal(string trigger, Action<string> what)
    {
        string? id;
        lock (_gate)
            id = _all.Values.FirstOrDefault(s => !s.Brief && LinuxKeys.Portal(s.Hotkey) == trigger)?.Id;
        if (id is not null)
            what(id);
    }

    private bool IsWanted(Shortcut s)
    {
        lock (_gate)
            return _all.GetValueOrDefault(s.Id) == s;
    }

    private async Task WorkAsync()
    {
        await foreach (var work in _work.Reader.ReadAllAsync())
        {
            try
            {
                await work();
            }
            catch (Exception ex)
            {
                log.LogWarning("A shortcut failed: {Message}", ex.Message);
            }
        }
    }

    private async Task AgainAsync()
    {
        Shortcut[] all;
        lock (_gate)
        {
            all = [.. _all.Values];
            _held.Clear();
        }
        foreach (var s in all)
            await RegisterAsync(s);
    }

    private async Task RegisterAsync(Shortcut s)
    {
        if (_kde)
        {
            if (LinuxKeys.Qt(s.Hotkey) is not { } key)
                return;
            int[] sequence = [key, 0, 0, 0];
            string[] action = [Component, s.Id, "Dockhand", s.Text];
            await _bus!.CallAsync(Kde, KdePath, KdeInterface, "doRegister", "as", (ref MessageWriter w) => w.WriteArray(action));
            // Present, and what Dockhand says instead of what was saved: the shortcut is set in Dockhand.
            const uint PresentNotSaved = 2 | 4;
            var got = await _bus!.CallAsync(Kde, KdePath, KdeInterface, "setShortcutKeys", "asa(ai)u", (ref MessageWriter w) =>
            {
                w.WriteArray(action);
                var keys = w.WriteArrayStart(DBusType.Struct);
                w.WriteStructureStart();
                w.WriteArray(sequence);
                w.WriteArrayEnd(keys);
                w.WriteUInt32(PresentNotSaved);
            }, static (m, _) =>
            {
                var reader = m.GetBodyReader();
                var end = reader.ReadArrayStart(DBusType.Struct);
                var first = 0;
                while (reader.HasNext(end))
                {
                    reader.AlignStruct();
                    if (reader.ReadArrayOfInt32() is [var k, ..] && first == 0)
                        first = k;
                }
                return first;
            });
            if (got == 0)
                log.LogWarning("The shortcut for '{Text}' is taken by another program", s.Text);
        }
        else if (_x11)
            screen.Post(() => screen.GrabKey(LinuxKeys.X(s.Hotkey.Key), ModifiersOf(s.Hotkey), true));
    }

    private async Task UnregisterAsync(Shortcut s)
    {
        if (_kde)
            await _bus!.CallAsync(Kde, KdePath, KdeInterface, "unregister", "ss", (ref MessageWriter w) => { w.WriteString(Component); w.WriteString(s.Id); }, static (m, _) => m.GetBodyReader().ReadBool());
        else if (_x11)
            screen.Post(() => screen.GrabKey(LinuxKeys.X(s.Hotkey.Key), ModifiersOf(s.Hotkey), false));
    }

    private static string ReadAction(Message message, object? _)
    {
        var reader = message.GetBodyReader();
        reader.ReadString();
        return reader.ReadString();
    }

    private void Press(string id)
    {
        Shortcut? s;
        lock (_gate)
            if (!_all.TryGetValue(id, out s) || (!_held.Add(id) && !s.Repeats))
                return;
        Run(s.Down);
    }

    private void LetGo(string id)
    {
        Shortcut? s;
        lock (_gate)
            if (!_held.Remove(id) || !_all.TryGetValue(id, out s))
                return;
        if (s.Up is { } up)
            Run(up);
    }

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            log.LogError(ex, "A shortcut failed");
        }
    }

    // ---- X11 ----

    private void OnX11(uint keysym, uint modifiers, bool down)
    {
        string? id;
        lock (_gate)
            // Letting go counts whatever modifiers are still down.
            id = _all.Values.FirstOrDefault(s => LinuxKeys.X(s.Hotkey.Key) == keysym && (down ? ModifiersOf(s.Hotkey) == modifiers : _held.Contains(s.Id)))?.Id;
        if (id is null)
            return;
        if (down)
            Press(id);
        else
            LetGo(id);
    }

    private static uint ModifiersOf(Hotkey hotkey) => ((hotkey.Modifiers & Hotkey.Shift) != 0 ? 1u : 0) | ((hotkey.Modifiers & Hotkey.Ctrl) != 0 ? 4u : 0)
        | ((hotkey.Modifiers & Hotkey.Alt) != 0 ? 8u : 0) | ((hotkey.Modifiers & Hotkey.Win) != 0 ? 0x40u : 0);
}
