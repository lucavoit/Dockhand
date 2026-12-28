using System.ComponentModel;
using Dockhand.Actions.Glance;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Weather;

public sealed class WeatherCardSettings : WeatherSettings
{
    [DisplayName("Rain in the overview")]
    public bool Rain { get; set; } = true;

    [DisplayName("Days in the overview")]
    [Description("From tomorrow on, 0 to 3. The card's own page shows more.")]
    public int Days { get; set; } = 1;
}

/// <summary>Now, the next rain and the next days of one place.</summary>
public sealed class WeatherCard(WeatherService weather) : GlanceCard<WeatherCardSettings>
{
    private int Ahead => Math.Clamp(Settings.Days, 0, 3);

    public override int OverviewRows => 1 + (Settings.Rain ? 1 : 0) + Ahead;

    public override string Footer => Settings.Place is { } place && weather.Board(Settings).At is { } at
        ? $"{place.Name}. {Settings.Source}, {at.ToLocalTime():ddd HH:mm}" : "";

    public override IReadOnlyList<GlanceRow> Overview() => Rows(Settings.Rain, Ahead, full: false);

    public override IReadOnlyList<GlanceRow> Details() => Rows(rain: true, days: 6, full: true);

    private List<GlanceRow> Rows(bool rain, int days, bool full)
    {
        if (Settings.Place is not { } place)
            return [new GlanceRow(T("Pick a place in the editor", "Wähl einen Ort im Editor")) { Faded = true }];
        var now = weather.Now;
        var board = weather.Board(Settings);
        if (board.Forecast is not { } forecast || forecast.Current(now) is not { } hour)
            return [new GlanceRow(board.Error ?? T("Loading\u2026", "Lädt…")) { Faded = true }];
        var old = WeatherText.IsOld(board, now);
        string Range(DayWeather d) => $"{Settings.Degrees(d.High)} / {Settings.Degrees(d.Low)}";
        var (speed, unit) = Settings.Speed(hour.Wind);
        List<GlanceRow> rows =
        [
            new(Settings.Degrees(hour.Temperature), full ? T($"{WeatherText.Words(hour.Sky)} \u00B7 feels like {Settings.Degrees(hour.FeelsLike)} \u00B7 wind {speed} {unit}", $"{WeatherText.Words(hour.Sky)} · gefühlt {Settings.Degrees(hour.FeelsLike)} · Wind {speed} {unit}") : WeatherText.Words(hour.Sky),
                forecast.Day(place, now, 0) is { } today ? Range(today) : "", full ? T("today", "heute") : "") { Icon = WeatherText.Icon(hour.Sky, hour.Daylight), Faded = old },
        ];
        if (rain)
        {
            var next = Settings.NextRain(forecast, now, 12);
            rows.Add(next is null ? new GlanceRow(T("No rain in the next 12 hours", "Kein Regen in den nächsten 12 Stunden")) { Icon = "umbrella", Faded = true }
                : new GlanceRow(next.Start <= now ? T($"{WeatherText.Falls(next.Sky)} now", $"Jetzt {WeatherText.Falls(next.Sky)}") : T($"{WeatherText.Falls(next.Sky)} from {WeatherText.Clock(place, next.Start)}", $"{WeatherText.Falls(next.Sky)} ab {WeatherText.Clock(place, next.Start)}"), "", $"{next.RainChance} %")
                {
                    Icon = "umbrella", Faded = old, ValueColor = !old && next.Start < now.AddHours(1) ? Theme.Warn : null,
                });
        }
        for (var i = 1; i <= days; i++)
        {
            if (forecast.Day(place, now, i) is { } day)
                rows.Add(new GlanceRow(WeatherText.DayName(day, i), WeatherText.Words(day.Sky), Range(day), full && day.RainChance > 0 ? $"{WeatherText.Falls(day.Sky).ToLowerInvariant()} {day.RainChance} %" : "")
                { Icon = WeatherText.Icon(day.Sky), Faded = old });
        }
        return rows;
    }
}
