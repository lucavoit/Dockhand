using System.Globalization;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Weather;

public sealed class WeatherKeySettings : WeatherSettings
{
    [Choices("now|Weather now", "rain|Rain in the next 6 hours", "today|Today", "tomorrow|Tomorrow", "in 2 days|In two days", "wind|Wind", "uv|UV index", "humidity|Humidity", "sun|Sunrise and sunset")]
    public string Show { get; set; } = "now";

    [Example("The place or the day")]
    public string? Label { get; set; }

    [Color]
    public string? Color { get; set; }
}

/// <summary>info.weather: one thing about the weather of a place. A press opens Glance.</summary>
[LiveState("dry", "No rain soon", "#38bdf8")]
[LiveState("rain", "Rain within the hour", "#f59e0b", LiveLook.Frame)]
[LiveState("none", "No forecast", "#8c97ab")]
public sealed class WeatherAction(WeatherService weather) : DeckAction<WeatherKeySettings>
{
    internal static readonly SKColor Blue = KeyCanvas.Color("#38bdf8");

    /// <summary>An old hour is wrong, so it never comes from the frame cache.</summary>
    public override bool IsAnimated => true;

    public override Task OnAppearAsync()
    {
        weather.Changed += Redraw;
        RedrawEvery(TimeSpan.FromMinutes(1));
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        weather.Changed -= Redraw;
        return Task.CompletedTask;
    }

    private SKColor Accent => Settings.Color is { Length: > 0 } c ? KeyCanvas.Color(c) : Blue;

    private void Surface(KeyCanvas canvas, string state)
    {
        var own = state == "dry" && Settings.Color is { Length: > 0 } ? Accent : (SKColor?)null;
        if (!canvas.Live(state, out _, own))
            canvas.Surface(state == "rain" ? Theme.Warn : state == "none" ? Theme.Dim : Accent);
    }

    public override void RenderPlaceholder(KeyCanvas canvas) => Message(canvas, Settings.Place is null ? T("Pick a place", "Wähl einen Ort") : "\u2026");

    private void Message(KeyCanvas canvas, string text)
    {
        Surface(canvas, "none");
        canvas.Icon("cloud-sun", KeyCanvas.Center, 42, 42, Accent);
        canvas.TextBlock(text, 84, 17, Theme.Text, 3, 20);
    }

    private static void Head(KeyCanvas canvas, string text) =>
        canvas.Text(canvas.Fit(text, 112, 16, FontWeight.SemiBold), KeyCanvas.Center, 28, 16, Theme.Dim, FontWeight.SemiBold);

    private static void Foot(KeyCanvas canvas, string text, SKColor? color = null) =>
        canvas.Text(canvas.Fit(text, 116, 15, FontWeight.SemiBold), KeyCanvas.Center, 126, 15, color ?? Theme.Dim, FontWeight.SemiBold);

    /// <summary>As large as fits between the edges.</summary>
    private static void Big(KeyCanvas canvas, string text, float y, float size, SKColor color)
    {
        while (size > 18 && canvas.Measure(text, size, FontWeight.Bold) > 118)
            size -= 2;
        canvas.Text(text, KeyCanvas.Center, y, size, color, FontWeight.Bold);
    }

    public override void Render(KeyCanvas canvas)
    {
        if (Settings.Place is not { } place)
        {
            RenderPlaceholder(canvas);
            return;
        }
        var now = weather.Now;
        var board = weather.Board(Settings);
        if (board.Forecast is not { } forecast || forecast.Current(now) is not { } hour)
        {
            Message(canvas, board.Error ?? "\u2026");
            return;
        }
        var ink = WeatherText.IsOld(board, now) ? Theme.Dim : Theme.Text;
        var label = Settings.Label is { Length: > 0 } own ? own : Title;
        // Only the two that are about the next hours ask for attention.
        var rain = Settings.Show is "now" or "rain" ? Settings.NextRain(forecast, now, 1) : null;
        Surface(canvas, rain is null ? "dry" : "rain");
        switch (Settings.Show)
        {
            case "rain":
                Head(canvas, label ?? T("Rain", "Regen"));
                DrawRain(canvas, forecast, now);
                Foot(canvas, rain is null ? T("next 6 hours", "nächste 6 h") : T($"{WeatherText.Falls(rain.Sky)} soon", $"bald {WeatherText.Falls(rain.Sky)}"), rain is null ? null : Theme.Text);
                break;
            case "today" or "tomorrow" or "in 2 days":
                var ahead = Settings.Show switch { "today" => 0, "tomorrow" => 1, _ => 2 };
                if (forecast.Day(place, now, ahead) is not { } day)
                {
                    Message(canvas, T("No forecast for that day", "Keine Vorhersage für diesen Tag"));
                    return;
                }
                Head(canvas, label ?? WeatherText.DayName(day, ahead));
                canvas.Icon(WeatherText.Icon(day.Sky), KeyCanvas.Center, 58, 40, Accent);
                Big(canvas, $"{Settings.Degrees(day.High)} / {Settings.Degrees(day.Low)}", 104, 26, ink);
                Foot(canvas, day.RainChance >= Settings.RainFrom ? $"{WeatherText.Falls(day.Sky).ToLowerInvariant()} {day.RainChance} %" : WeatherText.Words(day.Sky));
                break;
            case "wind":
                var (speed, unit) = Settings.Speed(hour.Wind);
                Detail(canvas, label ?? T("Wind", "Wind"), "wind", speed, unit, ink);
                break;
            case "uv":
                Detail(canvas, label ?? T("UV index", "UV-Index"), "sun", hour.Uv.ToString("0", CultureInfo.InvariantCulture), WeatherText.UvWords(hour.Uv), ink);
                break;
            case "humidity":
                Detail(canvas, label ?? T("Humidity", "Feuchte"), "droplets", hour.Humidity.ToString(CultureInfo.InvariantCulture), "%", ink);
                break;
            case "sun":
                if (Sun.On(DateOnly.FromDateTime(place.LocalTime(now).DateTime), place.Lat, place.Lon) is not { } sun)
                {
                    Message(canvas, T("The sun doesn't rise or set today", "Die Sonne geht heute nicht auf oder unter"));
                    return;
                }
                var next = now < sun.Rise;
                Detail(canvas, label ?? (next ? T("Sunrise", "Aufgang") : T("Sunset", "Untergang")), next ? "sunrise" : "sunset", WeatherText.Clock(place, next ? sun.Rise : sun.Set),
                    next ? T($"sets {WeatherText.Clock(place, sun.Set)}", $"unter {WeatherText.Clock(place, sun.Set)}") : T($"rose {WeatherText.Clock(place, sun.Rise)}", $"auf {WeatherText.Clock(place, sun.Rise)}"), ink);
                break;
            default:
                Head(canvas, label ?? place.Name);
                canvas.Icon(WeatherText.Icon(hour.Sky, hour.Daylight), KeyCanvas.Center, 56, 38, Accent);
                Big(canvas, Settings.Degrees(hour.Temperature), 108, 40, ink);
                Foot(canvas, rain is null ? WeatherText.Words(hour.Sky) : T($"{WeatherText.Falls(rain.Sky)} soon", $"bald {WeatherText.Falls(rain.Sky)}"), rain is null ? null : Theme.Text);
                break;
        }
    }

    private void Detail(KeyCanvas canvas, string name, string icon, string value, string note, SKColor ink)
    {
        Head(canvas, name);
        canvas.Icon(icon, KeyCanvas.Center, 54, 32, Accent);
        Big(canvas, value, 103, value.Length > 3 ? 32 : 38, ink);
        Foot(canvas, note);
    }

    /// <summary>A bar for each hour, starting with this one.</summary>
    private void DrawRain(KeyCanvas canvas, Forecast forecast, DateTimeOffset now)
    {
        const float left = 22, step = 17, width = 12, bottom = 104, most = 62;
        var wet = canvas.Preset == KeyStyle.Cartoon ? KeyCanvas.Ink : Theme.Warn; // amber can't be seen on its amber face
        var hours = forecast.Hours.Where(h => h.Start.AddHours(1) > now).Take(6).ToList();
        for (var i = 0; i < hours.Count; i++)
        {
            var height = Math.Max(4, hours[i].RainChance / 100f * most);
            canvas.RoundRect(left + i * step, bottom - height, width, height, 3, hours[i].RainChance >= Settings.RainFrom ? wet : Accent.WithAlpha(170));
        }
    }
}
