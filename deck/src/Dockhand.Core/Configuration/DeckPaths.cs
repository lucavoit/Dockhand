namespace Dockhand.Core.Configuration;

/// <summary>Where things live. Config roams (%APPDATA%), caches and logs stay local (%LOCALAPPDATA%).</summary>
public sealed class DeckPaths
{
    public DeckPaths(string? profileOverride = null, string? dataOverride = null)
    {
        ConfigDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "Dockhand");
        DataDirectory = dataOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "Dockhand");
        ProfilePath = profileOverride ?? Path.Combine(ConfigDirectory, "profile.json");
    }

    public string ConfigDirectory { get; }
    public string DataDirectory { get; }
    public string ProfilePath { get; }
    public string FramesDirectory => Path.Combine(DataDirectory, "frames");
    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>Where backups go until a folder is chosen in the settings.</summary>
    public string BackupsDirectory => Path.Combine(DataDirectory, "backups");

    public string StatsPath => Path.Combine(DataDirectory, "stats.json");

    /// <summary>Exists from the very first start until the getting-started wizard was shown (see <see cref="FirstRun"/>).</summary>
    public string FirstRunPath => Path.Combine(DataDirectory, "first-run");

    /// <summary>Dockhand Connect: allowed apps (tokens as hashes) and what each app offers.</summary>
    public string ConnectDirectory => Path.Combine(DataDirectory, "connect");

    /// <summary>One file per connected app with its actions; the editor reads these.</summary>
    public string ConnectAppsDirectory => Path.Combine(ConnectDirectory, "apps");

    /// <summary>Images and scripts that came with an imported profile.</summary>
    public string AssetsDirectory => Path.Combine(ConfigDirectory, "assets");
}
