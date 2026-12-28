using Dockhand.Core;
using System.ComponentModel;
using System.Globalization;
using Dockhand.Core.Actions;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Weather;

/// <summary>What the "Weather" key and card have in common.</summary>
public class WeatherSettings
{
    public const string SourceNames = "@weatherSources";
    public const string Fahrenheit = "fahrenheit";

    [DisplayName("Data source")]
    [Description("Where forecasts come from.")]
    [Advanced]
    [Choices(SourceNames)]
    public string Source { get; set; } = "meteoblue";

    [SearchFrom(typeof(PlaceSearch))]
    [Needed("Pick a place.")]
    public Place? Place { get; set; }

    [Choices("celsius|\u00B0C and km/h", Fahrenheit + "|\u00B0F and mph")]
    public string Units { get; set; } = "celsius";

    [DisplayName("Counts as rain from")]
    [Unit("%")]
    [Description("How likely rain has to be before it is mentioned.")]
    [Advanced]
    public int RainFrom { get; set; } = 60;

    private bool IsFahrenheit => string.Equals(Units, Fahrenheit, StringComparison.OrdinalIgnoreCase);

    /// <summary>"4°", with a real minus sign.</summary>
    public string Degrees(double celsius)
    {
        var value = (int)Math.Round(IsFahrenheit ? celsius * 9 / 5 + 32 : celsius, MidpointRounding.AwayFromZero);
        return (value < 0 ? "\u2212" : "") + Math.Abs(value).ToString(CultureInfo.InvariantCulture) + "\u00B0";
    }

    public (string Value, string Unit) Speed(double kmh) =>
        IsFahrenheit ? ((kmh / 1.609344).ToString("0", CultureInfo.InvariantCulture), "mph") : (kmh.ToString("0", CultureInfo.InvariantCulture), "km/h");

    /// <summary>The first hour from <paramref name="now"/> on that counts as rain, within so many hours.</summary>
    public HourWeather? NextRain(Forecast forecast, DateTimeOffset now, double within) =>
        forecast.Hours.FirstOrDefault(h => h.Start.AddHours(1) > now && h.Start < now.AddHours(within) && h.RainChance >= RainFrom);
}

/// <summary>How keys and cards show the weather.</summary>
internal static class WeatherText
{
    public static HourWeather? Current(this Forecast forecast, DateTimeOffset now) => forecast.Hours.LastOrDefault(h => h.Start <= now && h.Start.AddHours(1) > now);

    /// <summary>Today is 0, as counted at the place.</summary>
    public static DayWeather? Day(this Forecast forecast, Place place, DateTimeOffset now, int ahead) =>
        forecast.Days.FirstOrDefault(d => d.Date == DateOnly.FromDateTime(place.LocalTime(now).DateTime).AddDays(ahead));

    public static string DayName(DayWeather day, int ahead) => ahead switch { 0 => T("Today", "Heute"), 1 => T("Tomorrow", "Morgen"), _ => day.Date.ToString("dddd", Texts.Culture) };

    public static string Clock(Place place, DateTimeOffset time) => place.LocalTime(time).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>A forecast that couldn't be renewed for a day.</summary>
    public static bool IsOld(WeatherBoard board, DateTimeOffset now) => board.Error is not null && board.At is { } at && now - at > TimeSpan.FromHours(24);

    public static string Words(Sky sky) => sky switch
    {
        Sky.Clear => T("clear", "klar"),
        Sky.PartlyCloudy => T("partly cloudy", "teils bewölkt"),
        Sky.Cloudy => T("cloudy", "bewölkt"),
        Sky.Fog => T("fog", "Nebel"),
        Sky.LightRain => T("light rain", "leichter Regen"),
        Sky.Rain => T("rain", "Regen"),
        Sky.Showers => T("showers", "Schauer"),
        Sky.Sleet => T("sleet", "Schneeregen"),
        Sky.Snow => T("snow", "Schnee"),
        _ => T("thunderstorms", "Gewitter"),
    };

    /// <summary>What the chance of rain is about when it is cold.</summary>
    public static string Falls(Sky sky) => sky == Sky.Snow ? T("Snow", "Schnee") : T("Rain", "Regen");

    public static string Icon(Sky sky, bool daylight = true) => sky switch
    {
        Sky.Clear => daylight ? "sun" : "moon",
        Sky.PartlyCloudy => daylight ? "cloud-sun" : "cloud-moon",
        Sky.Cloudy => "cloud",
        Sky.Fog => "cloud-fog",
        Sky.LightRain => "cloud-drizzle",
        Sky.Rain => "cloud-rain",
        Sky.Showers => daylight ? "cloud-sun-rain" : "cloud-moon-rain",
        Sky.Sleet => "cloud-hail",
        Sky.Snow => "cloud-snow",
        _ => "cloud-lightning",
    };

    public static string UvWords(double uv) => uv switch { < 3 => T("low", "niedrig"), < 6 => T("moderate", "mäßig"), < 8 => T("high", "hoch"), < 11 => T("very high", "sehr hoch"), _ => T("extreme", "extrem") };
}

/// <summary>Sunrise and sunset from the place and the date (NOAA's short formula, good to a few minutes).</summary>
internal static class Sun
{
    /// <summary>Null where the sun doesn't rise or set on that day.</summary>
    public static (DateTimeOffset Rise, DateTimeOffset Set)? On(DateOnly date, double lat, double lon)
    {
        static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);
        static double Cos(double degrees) => Math.Cos(degrees * Math.PI / 180);
        // Days since noon of 1 January 2000 to the noon of that day at the place.
        var noon = date.DayNumber - new DateOnly(2000, 1, 1).DayNumber - lon / 360;
        var anomaly = (357.5291 + 0.98560028 * noon) % 360;
        var longitude = (anomaly + 1.9148 * Sin(anomaly) + 0.02 * Sin(2 * anomaly) + 0.0003 * Sin(3 * anomaly) + 282.9372) % 360;
        var transit = noon + 0.0053 * Sin(anomaly) - 0.0069 * Sin(2 * longitude);
        var tilt = Sin(longitude) * Sin(23.4397);
        var cos = (Sin(-0.833) - Sin(lat) * tilt) / (Cos(lat) * Math.Cos(Math.Asin(tilt)));
        if (cos is < -1 or > 1 or double.NaN)
            return null;
        var half = Math.Acos(cos) / (2 * Math.PI);
        var epoch = new DateTimeOffset(2000, 1, 1, 12, 0, 0, TimeSpan.Zero);
        return (epoch.AddDays(transit - half), epoch.AddDays(transit + half));
    }
}
