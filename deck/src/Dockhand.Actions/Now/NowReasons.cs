using System.Collections.Concurrent;
using System.Text.Json;
using Dockhand.Actions.Departures;
using Dockhand.Actions.Info;
using Dockhand.Actions.Water;
using Dockhand.Actions.Weather;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Connect;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Device;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Now;

/// <summary>Something that needs you right now: two short lines for the key, and what a press does about it.</summary>
/// <param name="Move">What Dockmar does after the press.</param>
public sealed record NowCall(string Reason, string Label, string Value, SKColor Color, Func<NowPress, Task> Act, string Move = "giggle");

/// <summary>What a press on the key can use.</summary>
public sealed record NowPress(IDeckController Deck, Control Control, bool LockPc);

/// <summary>One of the things that may speak up on the "right now" key. Adding one = a class, a line in the registration and its name in <see cref="NowSettings.Order"/>.</summary>
public interface INowReason
{
    string Id { get; }

    /// <summary>Null while there is nothing. Asked every few seconds, so it must be quick.</summary>
    NowCall? Check(DateTimeOffset now);
}

/// <summary>Collects what needs you, in the order of the key, and remembers what was sent away.</summary>
public sealed class NowBoard(IEnumerable<INowReason> reasons, TimeProvider? time = null)
{
    public static readonly TimeSpan Pause = TimeSpan.FromMinutes(15);

    private readonly IReadOnlyList<INowReason> _reasons = [.. reasons];
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _away = new();

    public DateTimeOffset Now => _time.GetLocalNow();

    /// <summary>What needs you, the most important first.</summary>
    /// <param name="order">Reasons by id, those that are off with a "-" in front. New ones that aren't listed come last.</param>
    public IReadOnlyList<NowCall> Calls(IReadOnlyList<string> order)
    {
        var now = Now;
        return [.. _reasons.Where(r => !order.Contains("-" + r.Id) && !(_away.TryGetValue(r.Id, out var until) && now < until))
            .OrderBy(r => order.ToList().IndexOf(r.Id) is >= 0 and var at ? at : int.MaxValue)
            .Select(r => r.Check(now)).OfType<NowCall>()];
    }

    /// <summary>Not now: this one stays away for 15 minutes.</summary>
    public void SendAway(string reason) => _away[reason] = Now + Pause;
}

/// <summary>Countdowns on the deck that ended and wait for somebody.</summary>
public sealed class FinishedTimers
{
    private readonly ConcurrentDictionary<TimerAction, DateTimeOffset> _ended = new();

    public event Action? Changed;

    internal void Add(TimerAction timer)
    {
        if (_ended.TryAdd(timer, DateTimeOffset.Now))
            Changed?.Invoke();
    }

    internal void Remove(TimerAction timer)
    {
        if (_ended.TryRemove(timer, out _))
            Changed?.Invoke();
    }

    internal TimerAction? First => _ended.OrderBy(t => t.Value).Select(t => t.Key).FirstOrDefault();
}

public sealed class RideReason(WayHome home, Together together) : INowReason
{
    internal static readonly SKColor Color = KeyCanvas.Color("#ff7a59");
    private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(10);

    public string Id => "ride";

    public NowCall? Check(DateTimeOffset now)
    {
        if (together.DayEnds is null || home.Rides().FirstOrDefault() is not { } ride || ride.Leave - now > Ahead)
            return null;
        var minutes = (int)Math.Ceiling((ride.Leave - now).TotalMinutes);
        return new NowCall(Id, $"{ride.Departure.Line} {DepartureText.Clock(ride.Departure.Leaves)}", minutes > 0 ? $"{minutes} min" : T("Go!", "Los!"), Color, async press =>
        {
            if (together.Day?.AtWork == true) // clocked out in the app meanwhile: the same key would clock in again
                await press.Deck.PressAsync($"app.{Together.Partner}.clock", null);
            if (press.LockPc)
                LockPc();
        }, Move: "hello");
    }

    private static void LockPc()
    {
        if (OperatingSystem.IsWindows())
            LockWorkStation();
        else
            Dockhand.Core.Linux.OutsideSandbox.Start(new System.Diagnostics.ProcessStartInfo("loginctl", "lock-session") { UseShellExecute = false })?.Dispose();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}

public sealed class TimerReason(FinishedTimers timers) : INowReason
{
    public string Id => "timer";

    public NowCall? Check(DateTimeOffset now) => timers.First is not { } timer ? null
        : new NowCall(Id, timer.Name, "0:00", Theme.Warn, _ =>
        {
            timer.Quiet();
            return Task.CompletedTask;
        });
}

public sealed class ClockInReason(Together together) : INowReason
{
    public string Id => "in";

    public NowCall? Check(DateTimeOffset now) => together.Day is not { Status: WorkdayStatus.NotIn, ClockInDue: true } ? null
        : new NowCall(Id, T("Clock in?", "Einstempeln?"), DepartureText.Clock(now), KeyCanvas.Color("#4cc587"), press => press.Deck.PressAsync($"app.{Together.Partner}.clock", null));
}

public sealed class BreakReason(Together together) : INowReason
{
    public string Id => "break";

    public NowCall? Check(DateTimeOffset now) => together.Day is not { Status: WorkdayStatus.Working, BreakDue: true } ? null
        : new NowCall(Id, T("Time for a", "Zeit für die"), T("Break", "Pause"), KeyCanvas.Color("#ffc83d"), press => press.Deck.PressAsync($"app.{Together.Partner}.break", null), Move: "sip");
}

/// <summary>Rain around the time you leave, at the first place that a weather key or card on this deck has.</summary>
public sealed class RainReason(WeatherService weather, WayHome home, Together together, ProfileStore profiles, Integrations integrations, PopupMenus? popups = null) : INowReason
{
    private (Profile? Of, WeatherSettings? Place) _place;
    private DateTimeOffset _seen; // the rain that somebody looked at already

    public string Id => "rain";

    public NowCall? Check(DateTimeOffset now)
    {
        if (together.Day?.AtWork != true || integrations.IsActionOff("info.weather") || Place() is not { } place || weather.Board(place).Forecast is not { } forecast)
            return null;
        var leaves = home.Rides().FirstOrDefault()?.Leave ?? together.DayEnds;
        if (leaves is not { } at || at - now > TimeSpan.FromMinutes(75) || RainAt(place, forecast, at) is not { } rain || rain.Start == _seen)
            return null;
        return new NowCall(Id, T("Rain at", "Regen um"), DepartureText.Clock(rain.Start > now ? rain.Start : at), KeyCanvas.Color("#5bb8f5"), press =>
        {
            _seen = rain.Start;
            var (name, glance) = profiles.Current.Menus.FirstOrDefault(m => m.Value?.Show == DeckMenu.Glance);
            popups?.Handle(new InputEvent(press.Control, InputKind.Down), name ?? "Glance", glance ?? new DeckMenu { Show = DeckMenu.Glance });
            popups?.Handle(new InputEvent(press.Control, InputKind.Up), null, null);
            return Task.CompletedTask;
        });
    }

    /// <summary>For Dockmar's hat: true while it rains when you leave.</summary>
    public bool RainsWhenLeaving(DateTimeOffset now) => together.Day?.AtWork == true && !integrations.IsActionOff("info.weather")
        && (home.Rides().FirstOrDefault()?.Leave ?? together.DayEnds) is { } at && at - now <= TimeSpan.FromMinutes(75)
        && Place() is { } place && weather.Board(place).Forecast is { } forecast && RainAt(place, forecast, at) is not null;

    internal static HourWeather? RainAt(WeatherSettings place, Forecast forecast, DateTimeOffset leaves) => place.NextRain(forecast, leaves, 0.5);

    private WeatherSettings? Place()
    {
        var profile = profiles.Current;
        if (!ReferenceEquals(_place.Of, profile))
            _place = (profile, PlaceIn(profile));
        return _place.Place;
    }

    internal static WeatherSettings? PlaceIn(Profile profile)
    {
        static WeatherSettings? Read(JsonElement? settings)
        {
            try
            {
                return settings is { ValueKind: JsonValueKind.Object } s && s.Deserialize<WeatherSettings>(ProfileJson.Options) is { Place: not null } found ? found : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
        var keys = profile.Pages.Values.SelectMany(p => p.Keys).OfType<Slot>().SelectMany(k => KeyCarousel.Of(k)?.SlotsOn(k) ?? [k]);
        return keys.Where(k => k.Action == "info.weather").Select(k => Read(k.Settings))
            .Concat(profile.Menus.Values.SelectMany(m => m?.Cards ?? []).Where(c => c.Show == "weather").Select(c => Read(c.Settings))).FirstOrDefault(p => p is not null);
    }
}

public sealed class WaterReason(WaterService water, Integrations integrations) : INowReason
{
    public string Id => "water";

    public NowCall? Check(DateTimeOffset now) => integrations.IsActionOff("water.drink") || !water.WasUsed || water.Status() is not { Reminder: Reminder.Due } status ? null
        : new NowCall(Id, T("Drink", "Trinken"), $"{status.Settings.GlassMl} ml", KeyCanvas.Color("#35d0dc"), _ =>
        {
            water.Add();
            return Task.CompletedTask;
        }, Move: "sip");
}
