using System.Globalization;
using System.Text.Json;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Services;
using Microsoft.Extensions.Logging;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Weather;

/// <summary>What is known about a place. <paramref name="At"/> is when it was asked for; null = not answered yet.</summary>
public sealed record WeatherBoard(Forecast? Forecast, DateTimeOffset? At = null, string? Error = null)
{
    public static readonly WeatherBoard Empty = new(Forecast: null);
}

/// <summary>
/// The forecast of every place that is on a key or a card, shared by all of them. Forecasts are counted by the
/// source, so they are also kept in a file: a restart doesn't cost another one.
/// </summary>
public sealed class WeatherService(IEnumerable<IWeatherSource> sources, DeckPaths? paths = null, TimeProvider? time = null) : DeckService
{
    private readonly IReadOnlyList<IWeatherSource> _sources = [.. sources];
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly string? _file = paths is null ? null : Path.Combine(paths.DataDirectory, "weather.json");
    private readonly object _gate = new();
    private Dictionary<string, Entry>? _entries;

    private sealed class Entry
    {
        public WeatherBoard Board = WeatherBoard.Empty;
        public DateTimeOffset Retry = DateTimeOffset.MinValue;
        public bool Busy;
    }

    private sealed record Saved(DateTimeOffset At, Forecast Forecast);

    public DateTimeOffset Now => _time.GetLocalNow();

    internal IWeatherSource? Source(string? name) =>
        string.IsNullOrEmpty(name) ? _sources.FirstOrDefault() : _sources.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    protected override Task StartAsync(CancellationToken cancellationToken)
    {
        Ready();
        return Task.CompletedTask;
    }

    /// <summary>The last forecast for a place, at once. If a newer one is due, it asks and raises <see cref="DeckService.Changed"/>.</summary>
    public WeatherBoard Board(WeatherSettings settings)
    {
        if (settings.Place is not { } place)
            return WeatherBoard.Empty;
        if (Source(settings.Source) is not { } source)
            return new WeatherBoard(null, Error: T($"No data source \u201C{settings.Source}\u201D", $"Keine Datenquelle „{settings.Source}“"));
        var now = Now;
        lock (_gate)
        {
            _entries ??= Load(now);
            var key = string.Create(CultureInfo.InvariantCulture, $"{source.Name}|{place.Lat:0.###}|{place.Lon:0.###}");
            if (!_entries.TryGetValue(key, out var entry))
                _entries[key] = entry = new Entry();
            if (!entry.Busy && now >= entry.Retry && IsDue(entry.Board.At, now, source.UpdatesAt))
            {
                entry.Busy = true;
                _ = Task.Run(() => RefreshAsync(entry, source, place, now));
            }
            return entry.Board;
        }
    }

    /// <summary>True once an hour for updates has passed since the last answer.</summary>
    internal static bool IsDue(DateTimeOffset? last, DateTimeOffset now, IReadOnlyList<int> hours)
    {
        if (last is not { } at)
            return true;
        var today = now.ToLocalTime().Date;
        var latest = new[] { today.AddDays(-1), today }.SelectMany(day => hours.Select(h => day.AddHours(h))).Where(t => t <= now.LocalDateTime).DefaultIfEmpty(DateTime.MinValue).Max();
        return at.LocalDateTime < latest;
    }

    private async Task RefreshAsync(Entry entry, IWeatherSource source, Place place, DateTimeOffset now)
    {
        WeatherBoard board;
        var pause = TimeSpan.Zero;
        // Asking without a key costs nothing, so a new one works soon.
        var wait = source.Account is { Connected: false } ? TimeSpan.FromSeconds(15) : TimeSpan.FromMinutes(30);
        try
        {
            board = new WeatherBoard(await source.ForecastAsync(place, Stopping), now);
        }
        catch (Exception ex)
        {
            if (ex is not (WeatherException or OperationCanceledException))
                Log.LogWarning(ex, "Weather from {Source} failed", source.Name);
            lock (_gate)
                board = entry.Board with { Error = ex is WeatherException ? ex.Message : T("Weather failed", "Wetter laden hat nicht geklappt") }; // the last forecast still covers days
            pause = wait;
        }
        lock (_gate)
        {
            (entry.Board, entry.Busy, entry.Retry) = (board, false, Now + pause);
            if (board.Error is null)
                Save(now);
        }
        NotifyChanged();
    }

    private Dictionary<string, Entry> Load(DateTimeOffset now)
    {
        try
        {
            if (_file is not null && File.Exists(_file))
                return JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(_file), ProfileJson.Options)!
                    .Where(s => s.Value.At <= now && s.Value.Forecast is { Hours: not null, Days: not null })
                    .ToDictionary(s => s.Key, s => new Entry { Board = new WeatherBoard(s.Value.Forecast, s.Value.At) });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NullReferenceException)
        {
            Log.LogWarning(ex, "Saved forecasts can't be read");
        }
        return [];
    }

    private void Save(DateTimeOffset now)
    {
        if (_file is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var saved = _entries!.Where(e => e.Value.Board is { Forecast: not null, At: { } at } && now - at < TimeSpan.FromDays(7))
                .ToDictionary(e => e.Key, e => new Saved(e.Value.Board.At!.Value, e.Value.Board.Forecast!));
            File.WriteAllText(_file + ".new", JsonSerializer.Serialize(saved, ProfileJson.Options));
            File.Move(_file + ".new", _file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogWarning(ex, "Forecasts can't be saved");
        }
    }
}

/// <summary>The search field for places, in whatever source the form has picked.</summary>
public sealed class PlaceSearch(IEnumerable<IWeatherSource> sources) : ISettingSearch
{
    public string Hint => T("Type a town", "Tipp einen Ort ein");

    private IWeatherSource? Source(Func<string, string?> setting)
    {
        var name = setting("source");
        return sources.FirstOrDefault(s => string.IsNullOrEmpty(name) || string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public ISettingAccount? Account(Func<string, string?> setting) => Source(setting)?.Account;

    public async Task<IReadOnlyList<SearchResult>> FindAsync(string text, Func<string, string?> setting, CancellationToken ct = default) =>
        Source(setting) is not { } source ? [] : [.. (await source.FindPlacesAsync(text, ct)).Take(8)
            .Select(f => new SearchResult(f.Place.Name, f.Area, JsonSerializer.SerializeToNode(f.Place, ProfileJson.Options)!.AsObject()))];
}
