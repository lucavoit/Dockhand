using System.ComponentModel;
using System.Globalization;
using Dockhand.Core.Actions;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Departures;

/// <summary>Where to and from, as it is at some time of the day.</summary>
public sealed record Route(IReadOnlyList<(Stop Stop, int Walk)> From, IReadOnlyList<Stop> To)
{
    public bool IsSet => From.Count > 0 && To.Count > 0;

    public TimeSpan WalkTo(Stop stop) => TimeSpan.FromMinutes(From.FirstOrDefault(f => f.Stop == stop).Walk);
}

/// <summary>A departure that can still be reached. <paramref name="LeaveIn"/> is the time left before the walk has to start.</summary>
public sealed record Reachable(Departure Departure, TimeSpan LeavesIn, TimeSpan LeaveIn)
{
    /// <summary>From here on, keys and cards ask you to go.</summary>
    public bool TimeToGo => !Departure.Cancelled && LeaveIn < TimeSpan.FromMinutes(3);
}

/// <summary>One route, for the "Next departure" key and the "Train and bus" card.</summary>
public class RouteSettings
{
    public const string Never = "never";
    public const string SourceNames = "@departureSources";

    [DisplayName("Data source")]
    [Description("Where timetables and live times come from.")]
    [Advanced]
    [Choices(SourceNames)]
    public string Source { get; set; } = "Transitous";

    [SearchFrom(typeof(StopSearch))]
    [Needed("Pick where you start and where you go.")]
    public Stop? From { get; set; }

    [DisplayName("Your walk there")]
    [Unit("minutes")]
    [Description("Departures you can't reach any more are left out.")]
    public int FromWalk { get; set; }

    [DisplayName("Also from")]
    [Description("A second stop near you, e.g. the bus stop next to the station.")]
    [Advanced]
    [SearchFrom(typeof(StopSearch))]
    public Stop? AlsoFrom { get; set; }

    [DisplayName("Your walk to that one")]
    [Unit("minutes")]
    [Advanced]
    [ShowWhen(nameof(AlsoFrom), "!")]
    public int AlsoFromWalk { get; set; }

    [SearchFrom(typeof(StopSearch))]
    public Stop? To { get; set; }

    [DisplayName("Also to")]
    [Description("A second stop that is as good.")]
    [Advanced]
    [SearchFrom(typeof(StopSearch))]
    public Stop? AlsoTo { get; set; }

    [DisplayName("Show the way back")]
    [Description("From this time until midnight it shows the other direction.")]
    [Choices(Never + "|Never", "10:00", "11:00", "12:00", "13:00", "14:00", "15:00", "16:00", "17:00", "18:00")]
    public string BackFrom { get; set; } = Never;

    [DisplayName("Your walk on the way back")]
    [Unit("minutes")]
    [ShowWhen(nameof(BackFrom), "!" + Never)]
    public int BackWalk { get; set; }

    [Advanced]
    [Choices("trains and buses", "only trains", "only buses and trams")]
    public string Show { get; set; } = T("trains and buses", "Züge und Busse");

    [DisplayName("Only these lines")]
    [Description("For example S1 or 100, one per line. Empty = all.")]
    [Advanced]
    public List<string> Lines { get; set; } = [];

    public bool IsBack(DateTimeOffset now) =>
        TimeOnly.TryParseExact(BackFrom, "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) && TimeOnly.FromDateTime(now.DateTime) >= from;

    public Route RouteAt(DateTimeOffset now)
    {
        var back = IsBack(now);
        List<(Stop?, int)> near = [(From, FromWalk), (AlsoFrom, AlsoFromWalk)], far = [(To, BackWalk), (AlsoTo, BackWalk)];
        return new Route([.. (back ? far : near).Where(s => s.Item1 is not null).Select(s => (s.Item1!, Math.Clamp(s.Item2, 0, 240)))],
            [.. (back ? near : far).Select(s => s.Item1).OfType<Stop>()]);
    }

    /// <summary>The name of where it goes now.</summary>
    public string? Destination(DateTimeOffset now) => (IsBack(now) ? From : To)?.Name;

    public bool Fits(Departure d) =>
        Show switch
        {
            "only trains" => d.Vehicle == Vehicle.Train,
            "only buses and trams" => d.Vehicle != Vehicle.Train,
            _ => true,
        } && (Lines.Count == 0 || Lines.Any(l => string.Equals(Plain(l), Plain(d.Line), StringComparison.OrdinalIgnoreCase)));

    private static string Plain(string line) => line.Replace(" ", "", StringComparison.Ordinal);

    /// <summary>What can still be reached, soonest first. Cancelled ones stay in the list, so nobody waits for them.</summary>
    public IReadOnlyList<Reachable> Next(DepartureBoard board, DateTimeOffset now)
    {
        var route = RouteAt(now);
        return [.. board.Departures.Select(d => new Reachable(d, d.Leaves - now, d.Leaves - now - route.WalkTo(d.From))).Where(r => r.LeaveIn >= TimeSpan.Zero)];
    }
}

/// <summary>How keys and cards word times.</summary>
internal static class DepartureText
{
    public static string Clock(DateTimeOffset t) => t.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"12 min", "1 h 20", or the day for tomorrow.</summary>
    public static string In(TimeSpan t) => t.TotalMinutes < 1 ? T("now", "jetzt") : t.TotalMinutes < 60 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes:00}";

    public static string Delay(Departure d) => d.Cancelled ? T("cancelled", "fällt aus") : !d.Live ? T("timetable", "laut Plan") : d.DelayMinutes switch { 0 => T("on time", "pünktlich"), > 0 and var m => $"+{m} min", var m => $"\u2212{-m} min" };

    /// <summary>Old answers must not pass for live ones.</summary>
    public static bool IsOld(DepartureBoard board, DateTimeOffset now) => board.Error is not null && board.At is { } at && now - at > TimeSpan.FromMinutes(5);
}
