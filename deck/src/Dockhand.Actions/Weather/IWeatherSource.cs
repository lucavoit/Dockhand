using Dockhand.Core.Actions;

namespace Dockhand.Actions.Weather;

/// <summary>Where the weather is for. <paramref name="TimeZone"/> is an IANA name; without it the PC's time is used.</summary>
public sealed record Place(string Name, double Lat, double Lon, string? TimeZone = null)
{
    /// <summary>The same moment as clocks there show it.</summary>
    public DateTimeOffset LocalTime(DateTimeOffset time) =>
        TimeZone is { Length: > 0 } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? TimeZoneInfo.ConvertTime(time, zone) : time.ToLocalTime();
}

/// <summary>A place found by its name, with the region it is in.</summary>
public sealed record FoundPlace(Place Place, string? Area);

public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, LightRain, Rain, Showers, Sleet, Snow, Storm }

/// <summary>One hour. Temperatures in °C, wind in km/h, <paramref name="RainChance"/> and <paramref name="Humidity"/> in percent.</summary>
public sealed record HourWeather(DateTimeOffset Start, Sky Sky, double Temperature, double FeelsLike, int RainChance, double Rain, double Wind, int Humidity, double Uv, bool Daylight);

public sealed record DayWeather(DateOnly Date, Sky Sky, double High, double Low, int RainChance, double Rain);

public sealed record Forecast(IReadOnlyList<HourWeather> Hours, IReadOnlyList<DayWeather> Days);

/// <summary>
/// Where forecasts come from. Keys, cards and the editor only know this interface, so another service needs
/// one class and one <c>AddWeatherSource</c> line.
/// </summary>
public interface IWeatherSource
{
    /// <summary>Shown under "Data source" and saved in the profile.</summary>
    string Name { get; }

    /// <summary>The key it needs from the user, or null.</summary>
    ISettingAccount? Account { get; }

    /// <summary>Hours of the day (PC time) at which a new forecast is worth asking for.</summary>
    IReadOnlyList<int> UpdatesAt { get; }

    Task<IReadOnlyList<FoundPlace>> FindPlacesAsync(string text, CancellationToken ct);

    /// <summary>Throws <see cref="WeatherException"/>.</summary>
    Task<Forecast> ForecastAsync(Place place, CancellationToken ct);
}

/// <summary>A problem to show as it is.</summary>
public sealed class WeatherException(string message) : Exception(message);
