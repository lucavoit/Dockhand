using System.Runtime.Versioning;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.ShareNot;

/// <summary>Screenshots by the desktop: KDE's Spectacle, elsewhere whatever the portal starts. Where they go is set there.</summary>
[SupportedOSPlatform("linux")]
internal static class LinuxScreenshot
{
    private const string Spectacle = "org.kde.Spectacle";
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(10);

    public static void Take(string mode) => Task.Run(async () => await TakeAsync(mode, await LinuxBus.ConnectAsync())).GetAwaiter().GetResult();

    internal static async Task TakeAsync(string mode, DBusConnection? bus)
    {
        if (bus is null)
            throw new InvalidOperationException(T("No desktop to take a picture of.", "Kein Desktop, von dem es ein Bild geben könnte."));
        try
        {
            await SpectacleAsync(bus, mode);
            bus.Dispose();
        }
        catch (DBusErrorReplyException ex) when (ex.ErrorName is "org.freedesktop.DBus.Error.ServiceUnknown" or "org.freedesktop.DBus.Error.NameHasNoOwner" or "org.freedesktop.DBus.Error.AccessDenied")
        {
            _ = PortalAsync(bus, mode);
        }
        catch
        {
            bus.Dispose();
            throw;
        }
    }

    private static async Task SpectacleAsync(DBusConnection bus, string mode)
    {
        const int AsSetThere = -1;
        Task Call(string method, int count) => bus.CallAsync(Spectacle, "/", Spectacle, method, new string('i', count), (ref MessageWriter w) =>
        {
            for (var i = 0; i < count; i++)
                w.WriteInt32(AsSetThere);
        }).WaitAsync(Start);
        switch (mode)
        {
            case "screen":
                await Call("CurrentScreen", 1);
                break;
            case "clipboard":
                await Call("FullScreen", 1);
                break;
            case "window":
                try
                {
                    await Call("ActiveWindow", 3);
                }
                catch (DBusErrorReplyException ex) when (ex.ErrorName is "org.freedesktop.DBus.Error.UnknownMethod" or "org.freedesktop.DBus.Error.InvalidArgs")
                {
                    await Call("ActiveWindow", 2); // before 2024 it knew no shadow
                }
                break;
            default:
                await Call("RectangularRegion", 1);
                break;
        }
    }

    /// <summary>The desktop's own window, in which the user picks and saves. Nobody waits for it.</summary>
    private static async Task PortalAsync(DBusConnection bus, string mode)
    {
        try
        {
            await bus.AskAsync("org.freedesktop.portal.Screenshot", "Screenshot", "sa{sv}", (ref MessageWriter w) => w.WriteString(""), new() { ["interactive"] = mode is not ("screen" or "clipboard") });
        }
        catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
        {
            // The user closed it, or the desktop has no portal.
        }
        finally
        {
            bus.Dispose();
        }
    }
}
