using Dockhand.Core;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Dockhand.Core.Actions;
using Dockhand.Core.Security;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Weather;

/// <summary>
/// meteoblue (docs.meteoblue.com). The free key lasts a year and has 10 million credits; a forecast by the hour
/// costs 8,000 of them, the days with it nothing more. Three a day for one place fit in.
/// </summary>
public sealed class MeteoblueSource(HttpClient http, ISecretStore secrets) : IWeatherSource, ISettingAccount
{
    public const string SecretName = "meteoblue";
    public static readonly string[] Hosts = ["my.meteoblue.com", "www.meteoblue.com"];

    public string Name => "meteoblue";
    public ISettingAccount Account => this;
    public IReadOnlyList<int> UpdatesAt { get; } = [6, 12, 18];

    public string TokenLabel => T("meteoblue key", "meteoblue-Schlüssel");
    public string TokenHelp => T($"Free for a year: search for \u201Cmeteoblue free weather API\u201D and sign up. The key is kept in {Dockhand.Core.Security.SecretStore.Place} and shared by all weather keys and cards.", $"Ein Jahr gratis: Such nach „meteoblue free weather API“ und registriere dich. Der Schlüssel liegt in {Dockhand.Core.Security.SecretStore.Place}, und alle Wettertasten und -karten verwenden ihn.");
    public bool Connected => secrets.Get(SecretName) is { Length: > 0 };

    public async Task ConnectAsync(string token, CancellationToken ct = default)
    {
        await FindPlacesAsync("Basel", token.Trim(), ct); // a search takes no forecast from the year's credits
        secrets.Set(SecretName, token.Trim());
    }

    private string Key => secrets.Get(SecretName) is { Length: > 0 } key ? key : throw new WeatherException(T("Add your meteoblue key", "Füg deinen meteoblue-Schlüssel hinzu"));

    public Task<IReadOnlyList<FoundPlace>> FindPlacesAsync(string text, CancellationToken ct) => FindPlacesAsync(text, Key, ct);

    private async Task<IReadOnlyList<FoundPlace>> FindPlacesAsync(string text, string key, CancellationToken ct)
    {
        using var json = await GetAsync($"https://www.meteoblue.com/en/server/search/query3?query={Uri.EscapeDataString(text)}&itemsPerPage=8&apikey={Uri.EscapeDataString(key)}", ct);
        return Read(() => json.RootElement.GetProperty("results").EnumerateArray().Select(r => new FoundPlace(
            new Place(Text(r, "name") ?? "", r.GetProperty("lat").GetDouble(), r.GetProperty("lon").GetDouble(), Text(r, "timezone")),
            string.Join(", ", new[] { Text(r, "admin1"), Text(r, "country") }.Where(t => t is { Length: > 0 })))).ToList());
    }

    public async Task<Forecast> ForecastAsync(Place place, CancellationToken ct)
    {
        var zone = place.TimeZone is { Length: > 0 } id ? $"&timezone={Uri.EscapeDataString(id)}" : "";
        using var json = await GetAsync(string.Create(CultureInfo.InvariantCulture,
            $"https://my.meteoblue.com/packages/basic-1h,basic-day?lat={place.Lat:0.####}&lon={place.Lon:0.####}{zone}&timeformat=iso8601&temperatureUnit=C&windSpeedUnit=km%2Fh&precipitationUnit=metric&format=json&apikey={Uri.EscapeDataString(Key)}"), ct);
        return Read(() => ReadForecast(json.RootElement, place));
    }

    private static Forecast ReadForecast(JsonElement root, Place place)
    {
        var h = root.GetProperty("data_1h");
        var hours = new List<HourWeather>();
        for (var i = 0; i < h.GetProperty("time").GetArrayLength(); i++)
        {
            // A model that ends earlier leaves nulls at the end.
            if (Number(h, "temperature", i) is not { } temperature || Number(h, "pictocode", i) is not { } code)
                continue;
            hours.Add(new HourWeather(Time(h.GetProperty("time")[i].GetString()!, place), HourSky((int)code), temperature, Number(h, "felttemperature", i) ?? temperature,
                (int)(Number(h, "precipitation_probability", i) ?? 0), Number(h, "precipitation", i) ?? 0, Number(h, "windspeed", i) ?? 0,
                (int)(Number(h, "relativehumidity", i) ?? 0), Number(h, "uvindex", i) ?? 0, Number(h, "isdaylight", i) is not 0));
        }
        var d = root.GetProperty("data_day");
        var days = new List<DayWeather>();
        for (var i = 0; i < d.GetProperty("time").GetArrayLength(); i++)
        {
            if (Number(d, "temperature_max", i) is { } high && Number(d, "temperature_min", i) is { } low && Number(d, "pictocode", i) is { } code)
                days.Add(new DayWeather(DateOnly.ParseExact(d.GetProperty("time")[i].GetString()![..10], "yyyy-MM-dd", CultureInfo.InvariantCulture), DaySky((int)code), high, low,
                    (int)(Number(d, "precipitation_probability", i) ?? 0), Number(d, "precipitation", i) ?? 0));
        }
        return hours.Count == 0 ? throw new WeatherException(T("meteoblue has no forecast for this place", "meteoblue hat keine Vorhersage für diesen Ort")) : new Forecast(hours, days);
    }

    /// <summary>With an offset as it is; without one it is the time at the place.</summary>
    private static DateTimeOffset Time(string text, Place place)
    {
        var time = DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (time.Kind != DateTimeKind.Unspecified)
            return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
        return place.TimeZone is { } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? new DateTimeOffset(time, zone.GetUtcOffset(time)) : new DateTimeOffset(time, TimeZoneInfo.Local.GetUtcOffset(time));
    }

    /// <summary>The pictocodes for hours, 1 to 35.</summary>
    internal static Sky HourSky(int code) => code switch
    {
        <= 6 or >= 13 and <= 15 => Sky.Clear,
        <= 12 => Sky.PartlyCloudy,
        <= 18 => Sky.Fog,
        <= 22 => Sky.Cloudy,
        23 or 25 => Sky.Rain,
        24 or 26 or 32 or 34 => Sky.Snow,
        27 or 28 or 30 => Sky.Storm,
        29 => Sky.Snow,
        31 => Sky.Showers,
        33 => Sky.LightRain,
        35 => Sky.Sleet,
        _ => Sky.Cloudy,
    };

    /// <summary>The pictocodes for days, 1 to 17 and 20 to 25. They mean other things than those for hours.</summary>
    internal static Sky DaySky(int code) => code switch
    {
        1 => Sky.Clear,
        2 or 3 or 21 or 22 => Sky.PartlyCloudy,
        5 => Sky.Fog,
        6 or 14 => Sky.Rain,
        7 => Sky.Showers,
        8 or 23 or 24 or 25 => Sky.Storm,
        9 or 10 or 13 or 15 or 17 => Sky.Snow,
        11 => Sky.Sleet,
        12 or 16 => Sky.LightRain,
        _ => Sky.Cloudy,
    };

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Number(JsonElement data, string name, int index) =>
        data.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array && index < list.GetArrayLength() && list[index].ValueKind == JsonValueKind.Number ? list[index].GetDouble() : null;

    private static T Read<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new WeatherException(Texts.T("meteoblue answered in an unknown way", "meteoblue hat unverständlich geantwortet"));
        }
    }

    private async Task<JsonDocument> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new WeatherException(T("meteoblue refused the key", "meteoblue lehnt den Schlüssel ab"));
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new WeatherException(T("The meteoblue key is used up for now", "Der meteoblue-Schlüssel ist vorerst aufgebraucht"));
            if (!response.IsSuccessStatusCode)
                throw new WeatherException(T($"meteoblue error {(int)response.StatusCode}", $"meteoblue-Fehler {(int)response.StatusCode}"));
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        }
        // Without the exception's own text: the address in it would carry the key.
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new WeatherException(T("meteoblue can't be reached", "meteoblue ist nicht erreichbar"));
        }
    }
}
