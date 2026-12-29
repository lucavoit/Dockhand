using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dockhand.Editor;

/// <summary>Finds "Go to page" in an action's settings, also inside actions that run others, such as a multi action.</summary>
internal static class PageLinks
{
    private const string GoToPage = "deck.page";

    public static bool Has(string action, JsonElement? settings, string page) =>
        settings is { ValueKind: JsonValueKind.Object } s && Walk(action, JsonNode.Parse(s.GetRawText()), page, null);

    public static JsonElement? Rename(string action, JsonElement? settings, string from, string to)
    {
        if (settings is not { ValueKind: JsonValueKind.Object } s)
            return settings;
        var node = JsonNode.Parse(s.GetRawText());
        return Walk(action, node, from, to) ? JsonSerializer.SerializeToElement(node) : settings;
    }

    /// <summary>True if the settings lead to the page. With <paramref name="to"/> they lead there afterwards.</summary>
    private static bool Walk(string? action, JsonNode? settings, string page, string? to)
    {
        var found = false;
        switch (settings)
        {
            case JsonObject obj:
                if (action == GoToPage && Text(obj, "page") is { } target && string.Equals(target.Value, page, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    if (to is not null)
                        obj[target.Key] = to;
                }
                var inner = Text(obj, "action")?.Value;
                foreach (var (key, child) in obj.ToList())
                    found |= Walk(string.Equals(key, "settings", StringComparison.OrdinalIgnoreCase) ? inner : null, child, page, to);
                break;
            case JsonArray array:
                foreach (var child in array)
                    found |= Walk(null, child, page, to);
                break;
        }
        return found;
    }

    private static (string Key, string Value)? Text(JsonObject obj, string name)
    {
        foreach (var (key, value) in obj)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase) && value is JsonValue v && v.TryGetValue<string>(out var text))
                return (key, text);
        return null;
    }
}
