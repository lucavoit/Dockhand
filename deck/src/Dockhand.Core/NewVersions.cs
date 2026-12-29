using Dockhand.Core.Configuration;

namespace Dockhand.Core;

/// <summary>New versions of Dockhand. The deck and the editor each have one, and both keep what they know in the same file.</summary>
public static class NewVersions
{
    public static Updates For(DeckPaths paths) => new("madebyotters/dockhand", Version.Parse(AppVersion.Text), paths.DataDirectory,
        known: File.Exists(paths.ProfilePath) && !File.Exists(paths.FirstRunPath));
}
