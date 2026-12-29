using System.Text.Json;
using Dockhand.Core.Linux;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

namespace Dockhand.Host.Linux;

/// <summary>
/// Shortcuts through the desktop's portal: GNOME from version 48 on, and other Wayland desktops. The desktop shows the
/// new ones in one dialog and keeps what the user allowed, so it asks only when a shortcut is new. After a "no" Dockhand
/// doesn't ask for that shortcut again until it is changed.
/// </summary>
internal sealed class PortalShortcuts(DBusConnection bus, string stateFile, TimeSpan settle, Action<string> press, Action<string> letGo, ILogger log) : IDisposable
{
    private const string Portal = "org.freedesktop.portal.GlobalShortcuts", AppId = "io.github.madebyotters.Dockhand";

    /// <param name="Trigger">Also its id: the desktop keeps the keys of an id, so another shortcut must be another id.</param>
    public sealed record Wanted(string Trigger, string Text);

    private sealed record State(HashSet<string> Allowed, HashSet<string> Refused);

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _changed = new(0);
    private readonly CancellationTokenSource _stop = new();
    private readonly List<IDisposable> _watches = [];
    private IReadOnlyList<Wanted> _wanted = [];
    private string? _session;
    private Task? _worker;

    /// <summary>False when this desktop's portal has no shortcuts (GNOME before 48).</summary>
    public async Task<bool> StartAsync()
    {
        if (!OutsideSandbox.InFlatpak)
        {
            try
            {
                // Outside a Flatpak a program has to say who it is, before anything else.
                await bus.CallAsync(LinuxPortal.Name, LinuxPortal.Root, "org.freedesktop.host.portal.Registry", "Register", "sa{sv}", (ref MessageWriter w) =>
                {
                    w.WriteString(AppId);
                    w.WriteDictionary(new Dictionary<string, VariantValue>());
                });
            }
            catch (DBusErrorReplyException)
            {
                // An older portal finds out by itself.
            }
        }
        try
        {
            await bus.GetAsync(LinuxPortal.Name, LinuxPortal.Root, Portal, "version");
        }
        catch (DBusErrorReplyException)
        {
            return false;
        }
        _watches.Add(await bus.OnAsync(LinuxPortal.Name, LinuxPortal.Root, Portal, "Activated", ReadId, id => Tell(id, press)));
        _watches.Add(await bus.OnAsync(LinuxPortal.Name, LinuxPortal.Root, Portal, "Deactivated", ReadId, id => Tell(id, letGo)));
        var first = true;
        _watches.Add(await bus.WatchServiceAsync(LinuxPortal.Name, there =>
        {
            if (there && !first)
                _changed.Release();
            first = false;
        }));
        _worker = Task.Run(WorkAsync);
        return true;
    }

    public void Want(IReadOnlyList<Wanted> shortcuts)
    {
        lock (_gate)
            _wanted = shortcuts;
        _changed.Release();
    }

    private static (string Session, string Id) ReadId(Message message, object? _)
    {
        var reader = message.GetBodyReader();
        return (reader.ReadObjectPathAsString(), reader.ReadString());
    }

    private void Tell((string Session, string Id) pressed, Action<string> what)
    {
        if (pressed.Session == Volatile.Read(ref _session))
            what(pressed.Id);
    }

    private async Task WorkAsync()
    {
        try
        {
            while (true)
            {
                await _changed.WaitAsync(_stop.Token);
                // Settings change in several steps, and each new set may be a dialog.
                while (await _changed.WaitAsync(settle, _stop.Token))
                {
                }
                IReadOnlyList<Wanted> wanted;
                lock (_gate)
                    wanted = _wanted;
                try
                {
                    await BindAsync(wanted);
                }
                catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    log.LogWarning("The desktop didn't take the shortcuts: {Message}", ex.Message);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Dockhand ends.
        }
    }

    private async Task BindAsync(IReadOnlyList<Wanted> wanted)
    {
        var state = Read();
        // Who takes a shortcut away and sets it again wants to be asked again.
        state.Refused.IntersectWith(wanted.Select(w => w.Trigger));
        var ask = wanted.Where(w => !state.Refused.Contains(w.Trigger)).ToList();
        if (await BindSetAsync(ask))
            state.Allowed.UnionWith(ask.Select(w => w.Trigger));
        else
        {
            // One "no" is for the whole dialog. Those the user allowed before stay, and need no dialog.
            state.Refused.UnionWith(ask.Select(w => w.Trigger).Where(t => !state.Allowed.Contains(t)));
            log.LogInformation("The desktop doesn't let Dockhand have these shortcuts: {Shortcuts}. Set them again in Dockhand to be asked again", string.Join(", ", state.Refused));
            await BindSetAsync([.. ask.Where(w => state.Allowed.Contains(w.Trigger))]);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
        await File.WriteAllTextAsync(stateFile, JsonSerializer.Serialize(state));
    }

    /// <summary>Each session takes shortcuts once, so a new set is a new session.</summary>
    private async Task<bool> BindSetAsync(IReadOnlyList<Wanted> set)
    {
        if (Interlocked.Exchange(ref _session, null) is { } old)
        {
            try
            {
                await bus.CallAsync(LinuxPortal.Name, old, "org.freedesktop.portal.Session", "Close");
            }
            catch (DBusErrorReplyException)
            {
                // It went with a restart of the portal.
            }
        }
        if (set.Count == 0)
            return true;
        var created = await bus.AskAsync(Portal, "CreateSession", "a{sv}", (ref MessageWriter _) => { }, new() { ["session_handle_token"] = "dockhand" + Guid.NewGuid().ToString("N") })
            ?? throw new InvalidOperationException("no session");
        var session = created["session_handle"].GetString();
        Volatile.Write(ref _session, session);
        return await bus.AskAsync(Portal, "BindShortcuts", "oa(sa{sv})sa{sv}", (ref MessageWriter w) =>
        {
            w.WriteObjectPath(session);
            var array = w.WriteArrayStart(DBusType.Struct);
            foreach (var one in set)
            {
                w.WriteStructureStart();
                w.WriteString(one.Trigger);
                w.WriteDictionary(new Dictionary<string, VariantValue> { ["description"] = one.Text, ["preferred_trigger"] = one.Trigger });
            }
            w.WriteArrayEnd(array);
            w.WriteString("");
        }, []) is not null;
    }

    private State Read()
    {
        try
        {
            if (File.Exists(stateFile) && JsonSerializer.Deserialize<State>(File.ReadAllText(stateFile)) is { Allowed: not null, Refused: not null } state)
                return state;
        }
        catch (JsonException)
        {
            // Asked again, then.
        }
        return new State([], []);
    }

    public void Dispose()
    {
        _stop.Cancel();
        foreach (var watch in _watches)
            watch.Dispose();
        _ = _worker; // it may wait for the user's answer; the connection ends that
    }
}
