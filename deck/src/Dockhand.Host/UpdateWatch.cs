using Microsoft.Extensions.Hosting;

namespace Dockhand.Host;

/// <summary>Looks for a new version once a day while the deck runs. The tray menu and the editor show it.</summary>
internal sealed class UpdateWatch(Updates updates) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => updates.KeepLookingAsync(stoppingToken);
}
