using System.Text.Json.Nodes;

namespace Dockhand.Core.Actions;

/// <summary>One entry of a dropdown whose choices come from an account. Picking it writes <paramref name="Values"/>.</summary>
public sealed record SettingOption(string Name, string? Color, IReadOnlyDictionary<string, JsonNode?> Values);

/// <summary>The key or token a service needs from the user. The editor asks for it where it is missing.</summary>
public interface ISettingAccount
{
    /// <summary>What the account needs, e.g. "Toggl API token".</summary>
    string TokenLabel { get; }

    string TokenHelp { get; }

    bool Connected { get; }

    /// <summary>Checks the token against the account and keeps it only if it works.</summary>
    Task ConnectAsync(string token, CancellationToken ct = default);
}

/// <summary>
/// Loads the choices for a setting marked with <see cref="OptionsFromAttribute"/>, e.g. Toggl
/// projects. The editor calls it, never the running deck. Register it as a singleton.
/// </summary>
public interface ISettingOptions : ISettingAccount
{
    /// <summary>Setting keys an option fills in. The first one identifies the option.</summary>
    IReadOnlyList<string> Keys { get; }

    /// <summary>The setting that holds the picked option's name, so it can be shown before the list has loaded.</summary>
    string NameKey { get; }

    /// <summary>The setting that holds its colour, or null.</summary>
    string? ColorKey { get; }

    /// <summary>The entry for picking nothing.</summary>
    string NoneLabel { get; }

    /// <summary>The choices, from memory after the first call unless <paramref name="refresh"/> is set.</summary>
    Task<IReadOnlyList<SettingOption>> LoadAsync(bool refresh = false, CancellationToken ct = default);
}

/// <summary>The editor shows a dropdown with the choices from an <see cref="ISettingOptions"/>.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OptionsFromAttribute(Type source) : Attribute
{
    public Type Source { get; } = source;
}

/// <summary>One result of a search. Picking it writes <paramref name="Value"/>, whose "name" is shown from then on.</summary>
public sealed record SearchResult(string Name, string? Detail, JsonObject Value);

/// <summary>
/// Finds the choices for a setting marked with <see cref="SearchFromAttribute"/>, where there are too
/// many for a list, e.g. every train station. The editor calls it. Register it as a singleton.
/// </summary>
public interface ISettingSearch
{
    /// <summary>Shown in the empty field, e.g. "Search for a stop".</summary>
    string Hint { get; }

    /// <summary>What has to be connected before it finds anything, or null. It may depend on the other settings, as in <see cref="FindAsync"/>.</summary>
    ISettingAccount? Account(Func<string, string?> setting) => null;

    /// <summary><paramref name="setting"/> reads the other settings of the form by key, or null if they aren't set.</summary>
    Task<IReadOnlyList<SearchResult>> FindAsync(string text, Func<string, string?> setting, CancellationToken ct = default);
}

/// <summary>The editor shows a search field with the results from an <see cref="ISettingSearch"/>.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SearchFromAttribute(Type source) : Attribute
{
    public Type Source { get; } = source;
}

/// <summary>A setting the editor fills in by itself (see <see cref="ISettingOptions"/>) and doesn't show.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class HiddenSettingAttribute : Attribute;
