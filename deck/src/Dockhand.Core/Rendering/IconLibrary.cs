using System.Collections.Concurrent;
using SkiaSharp;

namespace Dockhand.Core.Rendering;

/// <summary>
/// The built-in icons (<see cref="KitIcons"/>, shared with the other helper apps) as the deck draws them.
/// A key's <c>icon</c> setting names one or gives an image file path.
/// </summary>
public static class IconLibrary
{
    private static readonly ConcurrentDictionary<string, SKPath> Paths = new();

    public static bool Contains(string? name) => KitIcons.Contains(name);

    /// <summary>The icon's outline on the 24×24 grid, or null for an unknown name.</summary>
    public static SKPath? Path(string name) =>
        KitIcons.Find(name) is { } icon ? Paths.GetOrAdd(name, _ => SKPath.ParseSvgPathData(icon.PathData) ?? new SKPath()) : null;

    /// <summary>
    /// A brand's colour made readable on dark keys: near-black logos (GitHub, X…) come back white.
    /// Null for line icons.
    /// </summary>
    public static SKColor? KeyColor(string? name)
    {
        if (KitIcons.Find(name)?.BrandColor is not { } hex)
            return null;
        var c = KeyCanvas.Color(hex);
        var luminance = (0.2126f * c.Red + 0.7152f * c.Green + 0.0722f * c.Blue) / 255f;
        return luminance < 0.22f ? new SKColor(0xEE, 0xF1, 0xF6) : c;
    }
}
