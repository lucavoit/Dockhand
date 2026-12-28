using System.Text.Json;
using System.Text.Json.Nodes;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Services;
using Microsoft.Extensions.Logging;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Departures;

/// <summary>What is known about a route. <paramref name="At"/> is when it was asked for; null = not answered yet.</summary>
public sealed record DepartureBoard(IReadOnlyList<Departure> Departures, DateTimeOffset? At = null, string? Error = null)
{
    public static readonly DepartureBoard Empty = new([]);
}

/// <summary>
/// The departures of every route that is on a key or a card. Nothing runs by itself: a route is asked for
/// again only while something draws it, and less often the longer the next departure is away.
/// </summary>
public sealed class DepartureService(IEnumerable<IDepartureSource> sources, TimeProvider? time = null) : DeckService
{
    /// <summary>A normal look ahead, and the one for evenings and weekends, when that finds too little.</summary>
    internal static readonly TimeSpan Near = TimeSpan.FromHours(3), Far = TimeSpan.FromHours(18);

    /// <summary>Departures to have in stock after the walk, so that a card stays full until the next answer.</summary>
    private const int Wanted = 4;

    private readonly IReadOnlyList<IDepartureSource> _sources = [.. sources];
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<string, Entry> _entries = [];

    private sealed class Entry
    {
        public DepartureBoard Board = DepartureBoard.Empty;
        public DateTimeOffset Next = DateTimeOffset.MinValue, Used;
        public bool Busy;
    }

    public IReadOnlyList<string> SourceNames => [.. _sources.Select(s => s.Name)];

    public DateTimeOffset Now => _time.GetLocalNow();

    internal IDepartureSource? Source(string? name) =>
        string.IsNullOrEmpty(name) ? _sources.FirstOrDefault() : _sources.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    protected override Task StartAsync(CancellationToken cancellationToken)
    {
        Ready();
        return Task.CompletedTask;
    }

    /// <summary>The last answer for a route, at once. If that is old, it asks again and raises <see cref="DeckService.Changed"/>.</summary>
    /// <param name="from">For a ride later today: only departures from then on count.</param>
    public DepartureBoard Board(RouteSettings settings, DateTimeOffset? from = null)
    {
        var now = Now;
        // In steps of ten minutes, so that a workday that moves by a minute doesn't ask again.
        var start = from is { } later && later - now > TimeSpan.FromMinutes(20) ? new DateTimeOffset(later.Ticks - later.Ticks % TimeSpan.FromMinutes(10).Ticks, later.Offset) : (DateTimeOffset?)null;
        var route = settings.RouteAt(now);
        if (!route.IsSet)
            return DepartureBoard.Empty;
        var key = JsonSerializer.Serialize(new { settings.Source, From = route.From.Select(f => f.Stop), route.To, settings.Show, settings.Lines, Walk = route.From.Max(f => f.Walk), Start = start });
        lock (_entries)
        {
            if (!_entries.TryGetValue(key, out var entry))
                _entries[key] = entry = new Entry();
            entry.Used = now;
            foreach (var old in _entries.Where(e => now - e.Value.Used > TimeSpan.FromHours(1) && !e.Value.Busy).Select(e => e.Key).ToList())
                _entries.Remove(old);
            if (!entry.Busy && now >= entry.Next)
            {
                entry.Busy = true;
                _ = Task.Run(() => RefreshAsync(entry, settings, route, now, start));
            }
            return entry.Board;
        }
    }

    private async Task RefreshAsync(Entry entry, RouteSettings settings, Route route, DateTimeOffset now, DateTimeOffset? start)
    {
        DepartureBoard board;
        try
        {
            var source = Source(settings.Source) ?? throw new DepartureException(T($"No data source \u201C{settings.Source}\u201D", $"Keine Datenquelle „{settings.Source}“"));
            board = new DepartureBoard(await FindAsync(source, settings, route, start ?? now, Stopping), now);
        }
        catch (Exception ex)
        {
            if (ex is not (DepartureException or OperationCanceledException))
                Log.LogWarning(ex, "Departures from {Source} failed", settings.Source);
            lock (_entries)
                board = entry.Board with { Error = ex is DepartureException ? ex.Message : T("Departures failed", "Abfahrten laden hat nicht geklappt") }; // the last answer is better than none
        }
        lock (_entries)
        {
            (entry.Board, entry.Busy) = (board, false);
            entry.Next = Now + Pause(board, now);
        }
        NotifyChanged();
    }

    /// <summary>Delays only matter shortly before a departure, and every request costs the source something.</summary>
    internal static TimeSpan Pause(DepartureBoard board, DateTimeOffset now)
    {
        if (board.Error is not null)
            return TimeSpan.FromMinutes(3);
        var next = board.Departures.Where(d => d.Leaves > now).Select(d => d.Leaves - now).DefaultIfEmpty(Far).Min();
        return next <= TimeSpan.FromMinutes(45) ? TimeSpan.FromMinutes(2)
            : next <= TimeSpan.FromHours(3) ? TimeSpan.FromMinutes(10)
            : TimeSpan.FromMinutes(30);
    }

    private static async Task<IReadOnlyList<Departure>> FindAsync(IDepartureSource source, RouteSettings settings, Route route, DateTimeOffset now, CancellationToken ct)
    {
        IReadOnlyList<Departure> Fitting(IReadOnlyList<Departure> all) => [.. all
            .Where(settings.Fits)
            // One trip can call at two of the stops: keep the one you can leave for later.
            .GroupBy(d => d.Trip).Select(g => g.MaxBy(d => d.Leaves - route.WalkTo(d.From))!)
            .OrderBy(d => d.Leaves)];
        // A few minutes back: something late may still be there.
        var after = now - TimeSpan.FromMinutes(1);
        IReadOnlyList<Stop> from = [.. route.From.Select(f => f.Stop)];
        var found = Fitting(await source.DeparturesAsync(from, route.To, after, Near, ct));
        return found.Count(d => !d.Cancelled && d.Leaves - route.WalkTo(d.From) >= now) >= Wanted
            ? found : Fitting(await source.DeparturesAsync(from, route.To, after, Far, ct));
    }
}

/// <summary>The search field for stops, in whatever source the form has picked.</summary>
public sealed class StopSearch(IEnumerable<IDepartureSource> sources) : ISettingSearch
{
    public string Hint => T("Type a stop or station", "Tipp eine Haltestelle ein");

    public async Task<IReadOnlyList<SearchResult>> FindAsync(string text, Func<string, string?> setting, CancellationToken ct = default)
    {
        var name = setting("source");
        var source = sources.FirstOrDefault(s => string.IsNullOrEmpty(name) || string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        return source is null ? [] : [.. (await source.FindStopsAsync(text, ct)).DistinctBy(f => f.Stop.Id).Take(8)
            .Select(f => new SearchResult(f.Stop.Name, f.Area, JsonSerializer.SerializeToNode(f.Stop, ProfileJson.Options)!.AsObject()))];
    }
}
