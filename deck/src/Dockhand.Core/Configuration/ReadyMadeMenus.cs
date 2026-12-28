using System.Text.Json;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Configuration;

/// <summary>The rings every profile starts with: menus of actions for the program in front. They can be changed, but not deleted.</summary>
public static class ReadyMadeMenus
{
    public const string Everywhere = "everywhere", Code = "code", Browser = "browser", Music = "music";

    public static DeckMenu? Get(string? preset) => All().FirstOrDefault(m => m.Menu.Preset == preset).Menu;

    internal static IEnumerable<(string Name, DeckMenu Menu)> All()
    {
        yield return (T("Everywhere", "Überall"), new DeckMenu
        {
            Preset = Everywhere, Look = DeckMenu.Ring, Color = "#f59e0b",
            OpenWith = [new MenuTrigger { Input = "MiddleClick", How = MenuTrigger.Hold }, new MenuTrigger { Input = "Ctrl+Alt+Space", How = MenuTrigger.Press }],
            Entries =
            [
                Make(T("Screenshot", "Screenshot"), "camera", "system.screenshot"),
                Make(T("Mic", "Mikro"), null, "audio.mute", new { device = "microphone" }),
                Make("Toggl", "timer", "toggl.timer"),
                Make(T("Sound", "Ton"), null, "audio.mute", new { device = "speakers" }),
                Fan(T("Snap", "Andocken"), "layout-grid",
                    Keys(T("Left half", "Links"), "panel-left", "Win+Left"), Keys(T("Right half", "Rechts"), "panel-right", "Win+Right"), Keys(T("Full", "Voll"), "maximize", "Win+Up")),
                // Windows ignores a synthetic Win+L, so this asks it directly.
                Make(T("Lock", "Sperren"), "lock", "system.launch", new { path = "rundll32.exe", arguments = new[] { "user32.dll,LockWorkStation" } }),
                Keys(T("Desktop", "Desktop"), "monitor", "Win+D"),
                Make("Deck", "layout-dashboard", "deck.screen"),
            ],
        });
        yield return ("Code", new DeckMenu
        {
            Preset = Code, Look = DeckMenu.Ring, Color = "#38bdf8", Apps = ["Code", "Cursor"],
            Entries =
            [
                Keys(T("Run", "Starten"), "play", "Ctrl+F5"),
                Keys(T("Save all", "Sichern"), "save", "Ctrl+K", "S"),
                Keys(T("Find", "Suchen"), "search", "Ctrl+Shift+F"),
                Keys("Terminal", "terminal", "Ctrl+`"),
                Fan("Git", "git-branch", Palette("Commit", "git-commit-horizontal"), Palette("Push", "arrow-up"), Palette("Pull", "arrow-down"), Palette("Stash", "archive")),
                Keys(T("Comment", "Kommentar"), "hash", "Ctrl+/"),
                Keys(T("Format", "Format"), "wand-sparkles", "Shift+Alt+F"),
                Keys("Debug", "bug", "F5"),
            ],
        });
        yield return ("Browser", new DeckMenu
        {
            Preset = Browser, Look = DeckMenu.Ring, Color = "#fb7185", Apps = ["chrome", "msedge", "firefox", "brave", "opera", "vivaldi"],
            Entries =
            [
                Keys(T("New tab", "Neuer Tab"), "plus", "Ctrl+T"),
                Keys(T("Reopen", "Tab zurück"), "undo-2", "Ctrl+Shift+T"),
                Keys(T("Reload", "Neu laden"), "rotate-cw", "Ctrl+R"),
                Keys(T("Dev tools", "Entwickler"), "code", "F12"),
                Keys(T("Copy URL", "Adresse"), "link", "Ctrl+L", "Ctrl+C"),
                Keys(T("Private", "Privat"), "eye-off", "Ctrl+Shift+N"),
                Keys(T("Back", "Zurück"), "arrow-left", "Alt+Left"),
                Keys(T("Bookmark", "Favorit"), "star", "Ctrl+D"),
            ],
        });
        yield return (T("Music", "Musik"), new DeckMenu
        {
            Preset = Music, Look = DeckMenu.Ring, Color = "#34d399", Apps = ["Spotify", "Spotifast"],
            Entries =
            [
                Media(T("Play", "Play"), null, "playPause"),
                Media(T("Next", "Weiter"), "skip-forward", "next"),
                Fan(T("Volume", "Lautstärke"), "volume-2", Media(T("Down", "Leiser"), "volume-1", "volumeDown"), Media(T("Mute", "Stumm"), "volume-x", "mute"), Media(T("Up", "Lauter"), "volume-2", "volumeUp")),
                Media(T("Previous", "Zurück"), "skip-back", "previous"),
            ],
        });
    }

    private static Slot Make(string name, string? icon, string action, object? settings = null) =>
        new() { Title = name, Icon = icon, Action = action, Settings = settings is null ? null : JsonSerializer.SerializeToElement(settings, ProfileJson.Options) };

    private static Slot Keys(string name, string icon, params string[] keys) => Make(name, icon, "system.hotkey", new { keys });

    private static Slot Media(string name, string? icon, string key) => Make(name, icon, "media.key", new { key });

    private static Slot Fan(string name, string icon, params Slot[] entries) => new() { Title = name, Icon = icon, Fan = [.. entries] };

    /// <summary>
    /// VS Code has no shortcuts for these. Types the command into its palette and leaves Enter to the
    /// user: the palette may put a similar one first, such as a forced push.
    /// </summary>
    private static Slot Palette(string name, string icon) => Make(name, icon, "deck.multi", new
    {
        steps = new object[]
        {
            new { action = "system.hotkey", settings = new { keys = new[] { "F1" } }, delayMs = 250 },
            new { action = "system.text", settings = new { text = $"Git: {name}" } },
        },
    });
}
