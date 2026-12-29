using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.Json;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Departures;

/// <summary>
/// Transitous (transitous.org): free timetables for much of the world, with live times where the operator
/// publishes them. It is run by volunteers and needs no key; it asks for few requests and for a name and
/// contact in each of them.
/// </summary>
public sealed class TransitousSource(HttpClient http) : IDepartureSource
{
    public const string Host = "api.transitous.org";
    private const string Base = "https://api.transitous.org/api/";

    /// <summary>Longest ride that is found.</summary>
    private static readonly TimeSpan Ride = TimeSpan.FromHours(3);

    private static readonly string Agent = $"Dockhand/{Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)} (+https://github.com/madebyotters/dockhand)";

    /// <summary>Saved stops whose id is gone, with the one they have now.</summary>
    private readonly ConcurrentDictionary<Stop, Stop> _moved = new();

    public string Name => "Transitous";

    public async Task<IReadOnlyList<FoundStop>> FindStopsAsync(string text, CancellationToken ct)
    {
        using var json = await GetAsync($"v1/geocode?type=STOP&text={Uri.EscapeDataString(text)}", ct);
        return [.. json.RootElement.EnumerateArray().Where(s => Text(s, "type") == "STOP").Select(s =>
        {
            var name = Text(s, "name") ?? "";
            var area = s.TryGetProperty("areas", out var areas)
                ? areas.EnumerateArray().Where(a => a.TryGetProperty("default", out var d) && d.ValueKind == JsonValueKind.True).Select(a => Text(a, "name")).FirstOrDefault() : null;
            return new FoundStop(new Stop(Text(s, "id") ?? "", name, s.GetProperty("lat").GetDouble(), s.GetProperty("lon").GetDouble()), area);
        })];
    }

    public async Task<IReadOnlyList<Departure>> DeparturesAsync(IReadOnlyList<Stop> from, IReadOnlyList<Stop> to, DateTimeOffset after, TimeSpan window, CancellationToken ct)
    {
        // A trip has the same id at every stop, so what leaves here and arrives there later is a direct ride.
        var leaving = from.Select(s => TimesAsync(s, after, window, arrivals: false, ct)).ToList();
        var arriving = to.Select(s => TimesAsync(s, after, window + Ride, arrivals: true, ct)).ToList();
        await Task.WhenAll(leaving.Concat(arriving));

        var arrivals = new Dictionary<string, (string Stop, DateTimeOffset At)>();
        for (var i = 0; i < to.Count; i++)
        {
            foreach (var call in arriving[i].Result.Where(c => !c.Passes))
                arrivals.TryAdd(call.Trip, (to[i].Name, call.At));
        }
        var found = new List<Departure>();
        for (var i = 0; i < from.Count; i++)
        {
            foreach (var call in leaving[i].Result.Where(c => !c.Passes))
            {
                if (arrivals.TryGetValue(call.Trip, out var end) && end.At > call.At)
                    found.Add(new Departure(call.Trip, call.Line, call.Vehicle, from[i], end.Stop, call.Planned, call.At, end.At, call.Live, call.Cancelled, call.Platform));
            }
        }
        return found;
    }

    /// <param name="Passes">It stops, but nobody can get on (or off, for arrivals).</param>
    private sealed record Call(string Trip, string Line, Vehicle Vehicle, DateTimeOffset Planned, DateTimeOffset At, bool Live, bool Cancelled, bool Passes, string? Platform);

    private async Task<IReadOnlyList<Call>> TimesAsync(Stop stop, DateTimeOffset after, TimeSpan window, bool arrivals, CancellationToken ct)
    {
        var known = _moved.GetValueOrDefault(stop, stop);
        string Query(Stop s) => $"v6/stoptimes?stopId={Uri.EscapeDataString(s.Id)}&time={after.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}&window={(int)window.TotalSeconds}"
            + (arrivals ? "&arriveBy=true&direction=LATER" : "");
        JsonDocument json;
        try
        {
            json = await GetAsync(Query(known), ct);
        }
        catch (UnknownStopException)
        {
            // Ids can change with a new timetable: look the stop up again by its name and place.
            var now = (await FindStopsAsync(stop.Name, ct)).Select(f => f.Stop).Where(s => Kilometers(s, stop) < 1).MinBy(s => Kilometers(s, stop))
                ?? throw new DepartureException(T($"{stop.Name} isn't known any more. Pick it again.", $"{stop.Name} ist nicht mehr bekannt. Wähl die Haltestelle neu."));
            try
            {
                json = await GetAsync(Query(now), ct);
            }
            catch (UnknownStopException)
            {
                throw new DepartureException(T($"{stop.Name} isn't known any more. Pick it again.", $"{stop.Name} ist nicht mehr bekannt. Wähl die Haltestelle neu."));
            }
            _moved[stop] = now;
        }
        using (json)
            return [.. json.RootElement.GetProperty("stopTimes").EnumerateArray().Select(t => Read(t, arrivals)).OfType<Call>()];
    }

    private static Call? Read(JsonElement t, bool arrivals)
    {
        var place = t.GetProperty("place");
        var which = arrivals ? "arrival" : "departure";
        if (Time(place, which) is not { } at || Text(t, "tripId") is not { } trip)
            return null;
        var line = Text(t, "displayName") is { Length: > 0 } shown ? shown : Text(t, "routeShortName") ?? "";
        return new Call(trip, line, VehicleOf(Text(t, "mode")), Time(place, arrivals ? "scheduledArrival" : "scheduledDeparture") ?? at, at,
            Flag(t, "realTime"), Flag(t, "cancelled") || Flag(t, "tripCancelled") || Flag(place, "cancelled"),
            Text(place, arrivals ? "dropoffType" : "pickupType") == "NOT_ALLOWED", Text(place, "track"));
    }

    private static Vehicle VehicleOf(string? mode) => mode switch
    {
        "TRAM" => Vehicle.Tram,
        "SUBWAY" => Vehicle.Subway,
        "BUS" or "COACH" => Vehicle.Bus,
        "SUBURBAN" => Vehicle.Train,
        { } m when m.Contains("RAIL", StringComparison.Ordinal) || m == "LONG_DISTANCE" => Vehicle.Train,
        _ => Vehicle.Other,
    };

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static DateTimeOffset? Time(JsonElement e, string name) =>
        DateTimeOffset.TryParse(Text(e, name), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    internal static double Kilometers(Stop a, Stop b)
    {
        var x = (a.Lon - b.Lon) * Math.Cos((a.Lat + b.Lat) / 2 * Math.PI / 180);
        var y = a.Lat - b.Lat;
        return Math.Sqrt(x * x + y * y) * 111.2;
    }

    private sealed class UnknownStopException : Exception;

    private async Task<JsonDocument> GetAsync(string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Base + path);
        request.Headers.TryAddWithoutValidation("User-Agent", Agent);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound && path.Contains("stopId=", StringComparison.Ordinal))
                throw new UnknownStopException();
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new DepartureException(T("Transitous asks to wait", "Transitous bittet um Geduld"));
            if (!response.IsSuccessStatusCode)
                throw new DepartureException(T($"Transitous error {(int)response.StatusCode}", $"Transitous-Fehler {(int)response.StatusCode}"));
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new DepartureException(T("Transitous can't be reached", "Transitous ist nicht erreichbar"));
        }
    }
}
