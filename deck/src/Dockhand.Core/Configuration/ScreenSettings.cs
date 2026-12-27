using System.ComponentModel;
using System.Text.Json.Serialization;
using Dockhand.Core.Actions;

namespace Dockhand.Core.Configuration;

/// <summary>
/// What one key shows on top of the screensaver's picture. Its own small type instead of an action:
/// anyone can see the deck while the PC is locked, so there is no way to put anything private here,
/// not even by hand in profile.json.
/// </summary>
public sealed class SaverTile
{
    public const string Clock = "clock", Date = "date", Text = "text", Picture = "picture";

    /// <summary>Everything a screensaver key can show. Any other value shows only the background.</summary>
    public static readonly IReadOnlyList<string> Kinds = [Clock, Date, Text, Picture];

    [HiddenSetting]
    public string? Show { get; set; }

    [DisplayName("Text")]
    [Description("Anyone can read this while the PC is locked.")]
    public string? Label { get; set; }

    [Description("Shown above the text, or large without one.")]
    [Icon]
    public string? Icon { get; set; }

    [DisplayName("Picture")]
    [Description("A picture or animated GIF that fills this key.")]
    [Icon]
    public string? Image { get; set; }

    [DisplayName("Date below the time")]
    public bool WithDate { get; set; }

    [DisplayName("Background shows through")]
    public bool SeeThrough { get; set; } = true;

    /// <summary>True if <paramref name="setting"/> (as in the JSON) means something for this kind.</summary>
    public static bool Uses(string? kind, string setting) => setting switch
    {
        "label" or "icon" => kind == Text,
        "image" => kind == Picture,
        "withDate" => kind == Clock,
        "seeThrough" => kind is Clock or Date or Text,
        _ => false,
    };
}

/// <summary>profile.json <c>"screen"</c>: what the deck does when nobody touches it.</summary>
public sealed class ScreenSettings
{
    [DisplayName("Without a press")]
    [Description("The screensaver also comes on when you haven't pressed anything for this long.")]
    [Choices("0|Never", "1|After 1 minute", "2|After 2 minutes", "5|After 5 minutes", "10|After 10 minutes", "15|After 15 minutes", "30|After 30 minutes", "60|After 1 hour")]
    public int ScreensaverAfterMinutes { get; set; }

    [DisplayName("Show while Windows is locked")]
    [Description("The deck ignores presses until you unlock.")]
    public bool ScreensaverWhenLocked { get; set; } = true;

    [DisplayName("Picture")]
    [Description("One picture or animated GIF, spread across all keys.")]
    [Icon]
    public string? ScreensaverImage { get; set; }

    public const string Fill = "fill", Fit = "fit", Stretch = "stretch", Tile = "tile", Center = "center";

    [DisplayName("How it fits")]
    [Choices(Fill + "|Fill all keys, cut off the edges", Fit + "|Show the whole picture", Stretch + "|Stretch over all keys", Tile + "|Repeat in its own size", Center + "|Once, in its own size")]
    [ShowWhen(nameof(ScreensaverImage), "!")]
    public string ScreensaverFit { get; set; } = Fill;

    [DisplayName("Size")]
    [Unit("%")]
    [ShowWhen(nameof(ScreensaverImage), "!")]
    public int ScreensaverScale { get; set; } = 100;

    [DisplayName("Background color")]
    [Description("Without one: black.")]
    [Color]
    public string? ScreensaverBackground { get; set; }

    /// <summary>Time and date in the middle column, for profiles from before <see cref="Keys"/>; not used once that is set.</summary>
    [HiddenSetting]
    public bool ScreensaverClock { get; set; } = true;

    /// <summary>What the keys show on top of the picture, by key; null entries show only the picture.</summary>
    [HiddenSetting]
    public List<SaverTile?>? Keys { get; set; }

    /// <summary>The tiles of a deck with this many columns and rows, with the time and date older profiles have.</summary>
    public IReadOnlyList<SaverTile?> Tiles(int columns, int rows)
    {
        var tiles = new SaverTile?[columns * rows];
        if (Keys is not null)
        {
            for (var i = 0; i < Math.Min(tiles.Length, Keys.Count); i++)
                tiles[i] = Keys[i];
        }
        else if (ScreensaverClock)
        {
            tiles[columns / 2] = new SaverTile { Show = SaverTile.Clock };
            if (rows > 1)
                tiles[columns + columns / 2] = new SaverTile { Show = SaverTile.Date };
        }
        return tiles;
    }

    [DisplayName("Turn the screen off")]
    [Description("Counts from the last press. The next press turns it on again.")]
    [Choices("0|Never", "1|After 1 minute", "5|After 5 minutes", "10|After 10 minutes", "15|After 15 minutes", "30|After 30 minutes", "60|After 1 hour", "120|After 2 hours")]
    public int SleepAfterMinutes { get; set; }

    [JsonIgnore]
    public bool IsDefault => ScreensaverAfterMinutes == 0 && ScreensaverWhenLocked && string.IsNullOrEmpty(ScreensaverImage) && ScreensaverClock && Keys is null && SleepAfterMinutes == 0 &&
        ScreensaverFit == Fill && ScreensaverScale == 100 && string.IsNullOrEmpty(ScreensaverBackground);
}
