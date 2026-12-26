using System.Text.Json;

namespace Dockhand.Core.Configuration;

/// <summary>The rings every profile starts with. They can be changed, but not deleted.</summary>
internal static class ReadyMadeRings
{
    public static AppRing? Get(string? kind) => All().FirstOrDefault(r => r.Kind == kind);

    public static IEnumerable<AppRing> All()
    {
        yield return new AppRing
        {
            Name = "Everywhere", Kind = AppRing.Everywhere, Color = "#f59e0b",
            Slices =
            [
                Make("Screenshot", "camera", "system.screenshot"),
                Make("Mic", null, "audio.mute", new { device = "microphone" }),
                Make("Toggl", "timer", "toggl.timer"),
                Make("Sound", null, "audio.mute", new { device = "speakers" }),
                Fan("Snap", "layout-grid",
                    Keys("Left half", "panel-left", "Win+Left"), Keys("Right half", "panel-right", "Win+Right"), Keys("Full", "maximize", "Win+Up")),
                // Windows ignores a synthetic Win+L, so this asks it directly.
                Make("Lock", "lock", "system.launch", new { path = "rundll32.exe", arguments = new[] { "user32.dll,LockWorkStation" } }),
                Keys("Desktop", "monitor", "Win+D"),
                Make("Deck", "layout-dashboard", "deck.screen"),
            ],
        };
        yield return new AppRing
        {
            Name = "Code", Kind = AppRing.Code, Color = "#38bdf8", Apps = ["Code", "Cursor"],
            Slices =
            [
                Keys("Run", "play", "Ctrl+F5"),
                Keys("Save all", "save", "Ctrl+K", "S"),
                Keys("Find", "search", "Ctrl+Shift+F"),
                Keys("Terminal", "terminal", "Ctrl+`"),
                Fan("Git", "git-branch", Palette("Commit", "git-commit-horizontal"), Palette("Push", "arrow-up"), Palette("Pull", "arrow-down"), Palette("Stash", "archive")),
                Keys("Comment", "hash", "Ctrl+/"),
                Keys("Format", "wand-sparkles", "Shift+Alt+F"),
                Keys("Debug", "bug", "F5"),
            ],
        };
        yield return new AppRing
        {
            Name = "Browser", Kind = AppRing.Browser, Color = "#fb7185", Apps = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi"],
            Slices =
            [
                Keys("New tab", "plus", "Ctrl+T"),
                Keys("Reopen", "undo-2", "Ctrl+Shift+T"),
                Keys("Reload", "rotate-cw", "Ctrl+R"),
                Keys("Dev tools", "code", "F12"),
                Keys("Copy URL", "link", "Ctrl+L", "Ctrl+C"),
                Keys("Private", "eye-off", "Ctrl+Shift+N"),
                Keys("Back", "arrow-left", "Alt+Left"),
                Keys("Bookmark", "star", "Ctrl+D"),
            ],
        };
        yield return new AppRing
        {
            Name = "Music", Kind = AppRing.Music, Color = "#34d399", Apps = ["Spotify", "Spotifast"],
            Slices =
            [
                Media("Play", null, "playPause"),
                Media("Next", "skip-forward", "next"),
                Fan("Volume", "volume-2", Media("Down", "volume-1", "volumeDown"), Media("Mute", "volume-x", "mute"), Media("Up", "volume-2", "volumeUp")),
                Media("Previous", "skip-back", "previous"),
            ],
        };
    }

    private static RingSlice Make(string name, string? icon, string action, object? settings = null) =>
        new() { Name = name, Icon = icon, Action = action, Settings = settings is null ? null : JsonSerializer.SerializeToElement(settings, ProfileJson.Options) };

    private static RingSlice Keys(string name, string icon, params string[] keys) => Make(name, icon, "system.hotkey", new { keys });

    private static RingSlice Media(string name, string? icon, string key) => Make(name, icon, "media.key", new { key });

    private static RingSlice Fan(string name, string icon, params RingSlice[] entries) => new() { Name = name, Icon = icon, Fan = [.. entries] };

    /// <summary>
    /// VS Code has no shortcuts for these. Types the command into its palette and leaves Enter to the
    /// user: the palette may put a similar one first, such as a forced push.
    /// </summary>
    private static RingSlice Palette(string name, string icon) => Make(name, icon, "deck.multi", new
    {
        steps = new object[]
        {
            new { action = "system.hotkey", settings = new { keys = new[] { "F1" } }, delayMs = 250 },
            new { action = "system.text", settings = new { text = $"Git: {name}" } },
        },
    });
}
