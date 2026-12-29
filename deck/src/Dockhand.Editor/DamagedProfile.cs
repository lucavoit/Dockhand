using System.Text.Json;
using System.Text.RegularExpressions;
using Dockhand.Core.Configuration;

namespace Dockhand.Editor;

/// <summary>A profile.json that can't be read, and the ways out. The damaged file is always kept.</summary>
internal sealed partial class DamagedProfile(DeckPaths paths, string example)
{
    /// <summary>What reading a broken profile throws: bad JSON, or JSON that makes no profile.</summary>
    public static bool IsDamage(Exception ex) => ex is JsonException or ArgumentException or InvalidOperationException or FormatException or NotSupportedException;

    public string FilePath => paths.ProfilePath;

    /// <summary>The newest backup first.</summary>
    public IReadOnlyList<string> Backups()
    {
        var folders = new List<string> { paths.BackupsDirectory };
        try
        {
            // The folder the user chose is only written down in the damaged file itself.
            var match = ChosenFolder().Match(File.ReadAllText(FilePath));
            if (match.Success && JsonSerializer.Deserialize<string>(match.Groups[1].Value) is { Length: > 0 } chosen)
                folders.Add(chosen);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        var files = new List<string>();
        foreach (var folder in folders)
        {
            try
            {
                files.AddRange(Directory.GetFiles(folder, "profile-*" + ProfileArchive.Extension));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Not there, or not reachable now.
            }
        }
        return [.. files.OrderByDescending(Path.GetFileName, StringComparer.Ordinal)];
    }

    /// <summary>Puts the newest backup in place that can be read. Returns that file, or null if there is none.</summary>
    public string? RestoreBackup()
    {
        foreach (var backup in Backups())
        {
            string json;
            try
            {
                json = ProfileArchive.Import(backup, paths.AssetsDirectory);
            }
            catch (Exception ex) when (IsDamage(ex) || ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                continue; // an older one may be fine
            }
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            KeepDamaged();
            File.Move(temp, FilePath, overwrite: true);
            return backup;
        }
        return null;
    }

    /// <summary>Starts over as after installing, getting started included.</summary>
    public void StartFresh()
    {
        KeepDamaged();
        FirstRun.Seed(paths, example);
    }

    private void KeepDamaged() => File.Move(FilePath, $"{FilePath}.{DateTime.Now:yyyyMMdd-HHmmss}.damaged", overwrite: true);

    [GeneratedRegex("""
        "backup"\s*:\s*\{[^{}]*?"folder"\s*:\s*("(?:[^"\\]|\\.)*")
        """, RegexOptions.IgnoreCase)]
    private static partial Regex ChosenFolder();
}
