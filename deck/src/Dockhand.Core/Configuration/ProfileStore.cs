using Microsoft.Extensions.Logging;

namespace Dockhand.Core.Configuration;

/// <summary>Loads profile.json and reloads it live when the file is saved. A broken edit keeps the last good profile.</summary>
public sealed class ProfileStore : IDisposable
{
    private readonly ILogger<ProfileStore> _log;
    private readonly FileSystemWatcher? _watcher;
    private readonly Timer _debounce;
    private readonly bool _setsLanguage;

    /// <param name="setsLanguage">False in the editor, where the profile on screen decides the language and not the saved one.</param>
    public ProfileStore(DeckPaths paths, ILogger<ProfileStore> log, bool setsLanguage = true)
    {
        (_log, _setsLanguage) = (log, setsLanguage);
        Path = paths.ProfilePath;
        Current = LoadOrDefault();
        _debounce = new Timer(_ => Reload());

        var dir = System.IO.Path.GetDirectoryName(Path)!;
        if (Directory.Exists(dir))
        {
            _watcher = new FileSystemWatcher(dir, System.IO.Path.GetFileName(Path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += (_, _) => _debounce.Change(300, Timeout.Infinite);
            _watcher.Created += (_, _) => _debounce.Change(300, Timeout.Infinite);
            _watcher.Renamed += (_, _) => _debounce.Change(300, Timeout.Infinite);
        }
    }

    public string Path { get; }

    public Profile Current { get; private set; }

    public event Action<Profile>? Changed;

    public void Reload()
    {
        try
        {
            var json = File.ReadAllText(Path);
            UseLanguage(ProfileJson.LanguageOf(json));
            var profile = ProfileJson.Parse(json);
            Current = profile;
            _log.LogInformation("Profile reloaded: {Pages} page(s)", profile.Pages.Count);
            Changed?.Invoke(profile);
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            _log.LogWarning("Profile not applied, keeping the previous one: {Message}", ex.Message);
        }
    }

    private void UseLanguage(string? language)
    {
        if (_setsLanguage)
            Texts.Use(language);
    }

    private Profile LoadOrDefault()
    {
        try
        {
            if (File.Exists(Path))
            {
                var json = File.ReadAllText(Path);
                UseLanguage(ProfileJson.LanguageOf(json));
                return ProfileJson.Parse(json);
            }
            _log.LogWarning("No profile at {Path}; starting with an empty deck. See profile.example.json.", Path);
        }
        catch (Exception ex)
        {
            _log.LogError("Could not read {Path}: {Message}", Path, ex.Message);
        }
        UseLanguage(null);
        return ProfileJson.Parse("{}");
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce.Dispose();
    }
}
