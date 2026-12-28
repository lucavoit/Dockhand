using System.Reflection;

namespace Dockhand.Core;

/// <summary>The version the release was made with. The Release workflow hands it to the build (-p:Version), so it is the number typed there.</summary>
public static class AppVersion
{
    /// <summary>"0.5.0"; "0.1.0" in a build that was not made by the Release workflow.</summary>
    public static string Text { get; } = typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? "?";
}
