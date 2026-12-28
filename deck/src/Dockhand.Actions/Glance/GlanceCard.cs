using System.Text.Json;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using SkiaSharp;

namespace Dockhand.Actions.Glance;

/// <summary>A kind of card, by the id used as "show" in the menu's cards.</summary>
public sealed record GlanceCardKind(string Id, string Name, string Description, string Icon, SKColor Color, Type Type, Type SettingsType)
{
    public string Name { get => Dockhand.Core.Texts.Of(field); init; } = Name;
    public string Description { get => Dockhand.Core.Texts.Of(field); init; } = Description;
}

/// <summary>
/// One row of a card. In the overview it takes one line, on the card's own page two:
/// <paramref name="Text"/> with <paramref name="Note"/> on the left, <paramref name="Value"/> with <paramref name="ValueNote"/> on the right.
/// </summary>
public sealed record GlanceRow(string Text, string Note = "", string Value = "", string ValueNote = "")
{
    /// <summary>On a colored plate in front, e.g. the number of a line.</summary>
    public string? Badge { get; init; }

    /// <summary>In front, if there is no badge, e.g. the sky of a day.</summary>
    public string? Icon { get; init; }

    /// <summary>For the badge, the icon and the bar; null = the card's color.</summary>
    public SKColor? Color { get; init; }

    /// <summary>For the value; null = like the text.</summary>
    public SKColor? ValueColor { get; init; }

    /// <summary>0–1 for a bar below the row.</summary>
    public float? Level { get; init; }

    /// <summary>Old or not so important.</summary>
    public bool Faded { get; init; }
}

/// <summary>
/// Something to read in the Glance menu. A new one is one class and one <c>AddGlanceCard</c> line; constructor
/// parameters come from DI. It is asked for its rows several times a second, so it must answer from memory.
/// </summary>
public abstract class GlanceCard
{
    /// <summary>What it is called in the menu.</summary>
    public string Name { get; internal set; } = "";

    public GlanceCardKind Kind { get; internal set; } = null!;

    /// <summary>Rows it takes in the overview. It stays the same while the menu is open, so nothing jumps.</summary>
    public virtual int OverviewRows => 1;

    /// <summary>The most important rows, for the overview.</summary>
    public abstract IReadOnlyList<GlanceRow> Overview();

    /// <summary>All of it, for the card's own page.</summary>
    public virtual IReadOnlyList<GlanceRow> Details() => Overview();

    /// <summary>Small text at the bottom of the card's own page, e.g. where the data is from.</summary>
    public virtual string Footer => "";

    internal abstract void Bind(JsonElement? settings);
}

/// <summary>A card with settings of its own; the editor makes the form from <typeparamref name="TSettings"/>.</summary>
public abstract class GlanceCard<TSettings> : GlanceCard where TSettings : class, new()
{
    public TSettings Settings { get; private set; } = new();

    internal override void Bind(JsonElement? settings) =>
        Settings = settings is { ValueKind: JsonValueKind.Object } s ? s.Deserialize<TSettings>(ProfileJson.Options) ?? new() : new();
}
