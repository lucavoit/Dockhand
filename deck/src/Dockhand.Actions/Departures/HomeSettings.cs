using System.ComponentModel;
using Dockhand.Core.Actions;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Departures;

/// <summary>Your way home. All keys that need it use the same one, and so does Feierabend.</summary>
public sealed class HomeSettings
{
    public const string Name = "home";

    [DisplayName("Stop at work")]
    [SearchFrom(typeof(StopSearch))]
    public Stop? From { get; set; }

    [DisplayName("Your walk there")]
    [Unit("minutes")]
    public int FromWalk { get; set; }

    [DisplayName("Stop at home")]
    [SearchFrom(typeof(StopSearch))]
    public Stop? To { get; set; }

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

    [DisplayName("Only these lines")]
    [Description("For example S1 or 100, one per line. Empty = all.")]
    [Advanced]
    public List<string> Lines { get; set; } = [];

    [DisplayName("Data source")]
    [Description("Where timetables and live times come from.")]
    [Advanced]
    [Choices(RouteSettings.SourceNames)]
    public string Source { get; set; } = "Transitous";

    internal RouteSettings Route => new() { From = From, FromWalk = FromWalk, To = To, AlsoFrom = AlsoFrom, AlsoFromWalk = AlsoFromWalk, Lines = Lines, Source = Source };

    public bool IsSet => From is not null && To is not null;
}
