using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dockhand.Core.Actions;
using Dockhand.Core.Runtime;

namespace Dockhand.Core.Configuration;

/// <summary>The ring of actions at the mouse pointer: what opens it, where, and what each program's ring offers.</summary>
public sealed class RingSettings
{
    public const string AtPointer = "pointer", AtCenter = "center";
    public const int MinSlices = 3, MaxSlices = 8, MaxFan = 6;

    /// <summary>What opens it, besides an "Open the ring" key. Empty = nothing else; missing = <see cref="DefaultOpen"/>.</summary>
    public List<RingTrigger>? Open { get; set; }

    /// <summary>"pointer", or "center" for the middle of the screen the pointer is on.</summary>
    public string At { get; set; } = AtPointer;

    /// <summary>Percent of the normal size: 80, 100 or 120.</summary>
    public int Size { get; set; } = 100;

    /// <summary>Mouse buttons open it in full-screen programs too. Off, so games keep all their buttons.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool InFullScreen { get; set; }

    /// <summary>The rings, in the order of the editor's tabs.</summary>
    public List<AppRing> Rings { get; set; } = [];

    public static List<RingTrigger> DefaultOpen() =>
        [new RingTrigger { Input = "MiddleClick", How = RingTrigger.Hold }, new RingTrigger { Input = "Ctrl+Alt+Space", How = RingTrigger.Press }];

    /// <summary>The ring for a program ("Code.exe" or "Code"), or the one for everything else.</summary>
    public AppRing? For(string? program)
    {
        var app = string.IsNullOrWhiteSpace(program) ? null : DeckRuntime.AppKey(program);
        return Rings.FirstOrDefault(r => app is not null && r.Apps?.Any(a => DeckRuntime.AppKey(a) == app) == true)
            ?? Rings.FirstOrDefault(r => r.Kind == AppRing.Everywhere);
    }

    /// <summary>Adds what every profile has and this one is missing.</summary>
    internal void Complete()
    {
        Open ??= DefaultOpen();
        foreach (var ring in ReadyMadeRings.All())
        {
            if (Rings.All(r => r.Kind != ring.Kind))
                Rings.Insert(ring.Kind == AppRing.Everywhere ? 0 : Rings.Count, ring);
        }
    }

    /// <summary>A name no other ring has.</summary>
    public string NewName(string stem)
    {
        var name = stem;
        for (var i = 2; Rings.Any(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
            name = $"{stem} {i}";
        return name;
    }
}

/// <summary>One way to open the ring.</summary>
public sealed class RingTrigger
{
    public const string Hold = "hold", Press = "press", Double = "double";

    /// <summary>A shortcut ("Ctrl+Alt+Space") or a mouse button ("MiddleClick", "Ctrl+RightClick"); see <see cref="RingInput"/>.</summary>
    public string Input { get; set; } = "";

    /// <summary>"hold": move and let go to choose. "press" or "double" (twice quickly): it stays open until a click.</summary>
    public string How { get; set; } = Press;
}

/// <summary>The ring of one or more programs.</summary>
public sealed class AppRing
{
    public const string Everywhere = "everywhere", Code = "code", Browser = "browser", Music = "music";

    public string Name { get; set; } = "";

    /// <summary>Set for the ready-made rings, which can't be deleted.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Kind { get; set; }

    /// <summary>Programs it belongs to, e.g. "Code" or "chrome.exe", as for <see cref="Page.Apps"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Apps { get; set; }

    /// <summary>#rrggbb: marks what is chosen, and shows in the middle.</summary>
    [Color]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }

    /// <summary>Offers the keys of this page instead of <see cref="Slices"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Page { get; set; }

    /// <summary>Clockwise from the top.</summary>
    public List<RingSlice> Slices { get; set; } = [];

    /// <summary>What the ring shows: its own slices, or the page's keys.</summary>
    public IReadOnlyList<RingSlice> Shown(Profile profile)
    {
        var from = Page is { Length: > 0 } page && profile.Pages.GetValueOrDefault(page) is { } mirrored
            ? mirrored.Keys.OfType<Slot>().Where(k => k.Action.Length > 0 || k.Menu is not null).Select(RingSlice.Of)
            : Slices.Where(s => !s.Hidden);
        return [.. from.Take(RingSettings.MaxSlices)];
    }
}

/// <summary>An action on the ring, a menu, or a fan of further actions. Its look is separate from what it does.</summary>
public sealed class RingSlice
{
    /// <summary>Empty = the action's own name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }

    [Icon]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; set; }

    [Color]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Color { get; set; }

    public string Action { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Settings { get; set; }

    /// <summary>Opens this menu instead. Your own menus open as a fan, the others on the screen.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Menu { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Hidden { get; set; }

    /// <summary>Further actions that open outside this slice. Theirs are ignored: there is one level.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RingSlice>? Fan { get; set; }

    internal static RingSlice Of(Slot slot) => new() { Name = slot.Title, Action = slot.Menu is null ? slot.Action : "", Settings = slot.Settings, Menu = slot.Menu };

    /// <summary>What opens outside the slice; empty for a plain one.</summary>
    public IReadOnlyList<RingSlice> FanOf(Profile? profile) =>
        Fan is { Count: > 0 } own ? [.. own.Where(s => !s.Hidden).Take(RingSettings.MaxFan)]
        : profile?.FindMenu(Menu) is { Show: DeckMenu.Own, Entries: { Count: > 0 } entries } ? [.. entries.Take(RingSettings.MaxFan).Select(Of)]
        : [];

    internal ExtraPress AsPress() => new() { Action = Action, Settings = Settings, Menu = Menu, Label = Name, Icon = Icon, Color = Color };

    /// <summary>Equal for equal slices.</summary>
    public static string KeyOf(RingSlice slice) => JsonSerializer.Serialize(slice, ProfileJson.Options);
}
