using System.Text.Json;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;

namespace Dockhand.Editor;

/// <summary>What the icon picker shows before a search: by name alone, the first of 6,000 icons are arrows nobody looks for.</summary>
internal static class IconSuggestions
{
    internal static readonly string[] CommonNames =
    [
        "mic", "mic-off", "volume-2", "volume-x", "play", "pause", "skip-back", "skip-forward", "music", "headphones", "camera", "video",
        "globe", "folder", "file-text", "mail", "calendar", "message-circle", "phone", "timer", "clock", "lock", "moon", "sun",
        "power", "settings", "house", "star", "code", "terminal", "bug", "git-branch", "clipboard", "scissors", "printer", "monitor",
    ];

    internal static readonly string[] BrandNames =
    [
        "spotify", "youtube", "discord", "github", "figma", "obsstudio", "twitch", "steam", "googlechrome", "firefoxbrowser", "whatsapp", "telegram",
        "notion", "jira", "docker", "toggl",
    ];

    public static IReadOnlyList<IconLibrary.Entry> Common { get; } = Named(CommonNames);

    public static IReadOnlyList<IconLibrary.Entry> Brands { get; } = Named(BrandNames.Select(n => IconLibrary.BrandPrefix + n));

    /// <summary>The icons picked on the pages and in menus of your own, the most used first.</summary>
    public static IReadOnlyList<IconLibrary.Entry> OnDeck(Profile profile, int max = 16)
    {
        var used = new Dictionary<string, int>();
        void Walk(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
                foreach (var item in value.EnumerateArray())
                    Walk(item);
            if (value.ValueKind != JsonValueKind.Object)
                return;
            foreach (var property in value.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String && property.Name.EndsWith("icon", StringComparison.OrdinalIgnoreCase) && property.Value.GetString() is { Length: > 0 } name)
                    used[name] = used.GetValueOrDefault(name) + 1;
                Walk(property.Value);
            }
        }
        Walk(JsonSerializer.SerializeToElement(profile.Pages, ProfileJson.Options));
        Walk(JsonSerializer.SerializeToElement(profile.Menus.Where(m => !profile.IsReadyMade(m.Key)).Select(m => m.Value).ToList(), ProfileJson.Options));
        return Named(used.OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Select(u => u.Key)).Take(max).ToList();
    }

    private static List<IconLibrary.Entry> Named(IEnumerable<string> names) => [.. names.Select(IconLibrary.Find).OfType<IconLibrary.Entry>()];
}
