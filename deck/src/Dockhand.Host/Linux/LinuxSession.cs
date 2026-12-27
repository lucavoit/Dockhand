using Dockhand.Core.Linux;
using Dockhand.Core.Runtime;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

namespace Dockhand.Host.Linux;

/// <summary>Tells the deck when the screen is locked or unlocked and when the PC wakes up.</summary>
internal sealed class LinuxSession(DeckRuntime runtime, ILogger<LinuxSession> log) : IHostedService
{
    private readonly List<IDisposable> _open = [];

    /// <summary>Tests use a bus of their own.</summary>
    internal Func<bool, Task<DBusConnection?>> Connect { get; set; } = LinuxBus.ConnectAsync;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await Connect(false) is { } session)
            {
                _open.Add(session);
                // KDE and most others use the first name, GNOME the second.
                foreach (var name in new[] { "org.freedesktop.ScreenSaver", "org.gnome.ScreenSaver" })
                    _open.Add(await session.OnAsync(name, null, name, "ActiveChanged", static (m, _) => m.GetBodyReader().ReadBool(), runtime.SetLocked));
            }
            if (await Connect(true) is { } system)
            {
                _open.Add(system);
                _open.Add(await system.OnAsync("org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "PrepareForSleep", static (m, _) => m.GetBodyReader().ReadBool(), sleeping =>
                {
                    if (sleeping)
                        return;
                    log.LogInformation("The PC woke up");
                    runtime.OnPcResumed();
                }));
            }
        }
        catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
        {
            log.LogWarning("Locking and waking up go unnoticed: {Message}", ex.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        for (var i = _open.Count - 1; i >= 0; i--)
            _open[i].Dispose();
        _open.Clear();
        return Task.CompletedTask;
    }
}
