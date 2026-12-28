using Dockhand.Core.Configuration;
using Dockhand.Core.Connect;
using Dockhand.Core.Services;

namespace Dockhand.Actions.Departures;

/// <summary>A ride home, and how it fits the end of the workday.</summary>
/// <param name="Spare">Time between the end of the workday and having to leave, or null while the end isn't known.</param>
public sealed record HomeRide(Departure Departure, DateTimeOffset Leave, TimeSpan? Spare);

/// <summary>
/// The rides home: the first one after the workday ends, as Feierabend says, or simply the next one. Tells Feierabend
/// about it. Asks for departures only while a key shows them or Feierabend is there to show them.
/// </summary>
public sealed class WayHome(DepartureService departures, ProfileStore profiles, Together together, Integrations integrations) : DeckService
{
    public DateTimeOffset Now => departures.Now;

    public HomeSettings Settings => profiles.Current.SharedAs<HomeSettings>(HomeSettings.Name) ?? new HomeSettings();

    private bool IsOff => integrations.IsActionOff(WayHomeAction.Id);

    protected override Task StartAsync(CancellationToken cancellationToken)
    {
        departures.Changed += OnChanged;
        together.Changed += OnChanged;
        Every(TimeSpan.FromSeconds(20), _ =>
        {
            Tell();
            return Task.CompletedTask;
        }, runNow: true);
        Ready();
        return Task.CompletedTask;
    }

    protected override Task StopAsync()
    {
        departures.Changed -= OnChanged;
        together.Changed -= OnChanged;
        return Task.CompletedTask;
    }

    private void OnChanged()
    {
        Tell();
        NotifyChanged();
    }

    private void Tell()
    {
        if (!together.IsOnline)
            return;
        var ride = together.Links.Ride && together.Day is { Status: not WorkdayStatus.NotIn } ? Rides().FirstOrDefault() : null;
        together.Offer(ride is null ? null : new RideHome(ride.Departure.Line, ride.Leave, ride.Departure.Leaves));
    }

    /// <summary>What there was to say when nothing leaves.</summary>
    public DepartureBoard Board => IsOff ? DepartureBoard.Empty : departures.Board(Settings.Route, together.DayEnds);

    /// <summary>The rides that can still be reached, the best one first: those you would have to leave work early for are left out.</summary>
    public IReadOnlyList<HomeRide> Rides()
    {
        var settings = Settings;
        if (IsOff || !settings.IsSet)
            return [];
        var (now, end) = (Now, together.DayEnds);
        return Pick(settings.Route, departures.Board(settings.Route, end), now, end);
    }

    internal static IReadOnlyList<HomeRide> Pick(RouteSettings route, DepartureBoard board, DateTimeOffset now, DateTimeOffset? end)
    {
        // To the minute, as people read it: a day that ends at 16:42 fits a ride to leave for at 16:42.
        static DateTimeOffset Minute(DateTimeOffset t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerMinute, t.Offset);
        return [.. route.Next(board, now).Where(r => !r.Departure.Cancelled)
            .Select(r => new HomeRide(r.Departure, now + r.LeaveIn, end is { } e ? Minute(now + r.LeaveIn) - Minute(e) : null))
            .Where(r => r.Spare is not { } spare || spare >= TimeSpan.Zero || end <= now)];
    }
}
