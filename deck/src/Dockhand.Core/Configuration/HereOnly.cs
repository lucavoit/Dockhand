namespace Dockhand.Core.Configuration;

/// <summary>
/// What only works on Windows isn't offered elsewhere. Keys that have it already, say from a profile
/// of another PC, stay as they are.
/// </summary>
internal static class HereOnly
{
    /// <summary>Tests set it, so that they see the same everywhere.</summary>
    internal static bool Windows { get; set; } = !OperatingSystem.IsLinux();

    public static bool HasAction(string id) => HasAction(id, Windows);

    public static bool HasIntegration(string? id) => HasIntegration(id, Windows);

    internal static bool HasAction(string id, bool windows) => windows || id != "system.script";

    internal static bool HasIntegration(string? id, bool windows) => windows || id != "sharenot";
}
