using Dockhand.Core.Popups;
using Dockhand.Core.Rings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dockhand.Host.Linux;

internal static class LinuxScreenServices
{
    /// <summary>Menus, the ring, the on-screen deck, and the shortcuts that open them.</summary>
    public static IServiceCollection AddLinuxScreen(this IServiceCollection services)
    {
        services.AddSingleton<X11Screen>();
        services.AddSingleton<LinuxPointer>();
        services.AddSingleton<IPopupDisplay, LinuxPopupDisplay>();
        services.AddSingleton<IRingScreen, LinuxRingScreen>();
        services.AddSingleton<LinuxDeckOverlay>();
        services.AddSingleton<IDeckOverlay>(sp => sp.GetRequiredService<LinuxDeckOverlay>());
        services.AddSingleton<LinuxFront>();
        services.AddSingleton<LinuxShortcuts>();
        services.AddHostedService(sp => sp.GetRequiredService<LinuxFront>());
        services.AddHostedService(sp => sp.GetRequiredService<LinuxShortcuts>());
        services.AddHostedService<LinuxMenuWatcher>();
        return services;
    }
}
