namespace Dockhand.Actions.Departures;

/// <summary>A stop or station as a source knows it. The id may change with a new timetable, so the name and place are kept too.</summary>
public sealed record Stop(string Id, string Name, double Lat = 0, double Lon = 0);

/// <summary>A stop found by its name, with the town or district it is in.</summary>
public sealed record FoundStop(Stop Stop, string? Area);

public enum Vehicle { Train, Bus, Tram, Subway, Other }

/// <summary>One train or bus that goes from one of the stops asked for to another, without a change.</summary>
/// <param name="Trip">The same for one trip at all its stops.</param>
/// <param name="From">The stop it leaves from, as asked for.</param>
/// <param name="Planned">When the timetable says it leaves.</param>
/// <param name="Leaves">When it leaves as far as known now.</param>
/// <param name="Live">False if only the timetable is known.</param>
public sealed record Departure(string Trip, string Line, Vehicle Vehicle, Stop From, string To,
    DateTimeOffset Planned, DateTimeOffset Leaves, DateTimeOffset Arrives, bool Live = false, bool Cancelled = false, string? Platform = null)
{
    public int DelayMinutes => (int)Math.Round((Leaves - Planned).TotalMinutes);
}

/// <summary>
/// Where departures come from. Keys, cards and the editor only know this interface, so another
/// service needs one class and one <c>AddDepartureSource</c> line.
/// </summary>
public interface IDepartureSource
{
    /// <summary>Shown under "Data source" and saved in the profile.</summary>
    string Name { get; }

    Task<IReadOnlyList<FoundStop>> FindStopsAsync(string text, CancellationToken ct);

    /// <summary>Everything that leaves any of <paramref name="from"/> within the window and stops at any of <paramref name="to"/> later. Throws <see cref="DepartureException"/>.</summary>
    Task<IReadOnlyList<Departure>> DeparturesAsync(IReadOnlyList<Stop> from, IReadOnlyList<Stop> to, DateTimeOffset after, TimeSpan window, CancellationToken ct);
}

/// <summary>A problem to show as it is.</summary>
public sealed class DepartureException(string message) : Exception(message);
