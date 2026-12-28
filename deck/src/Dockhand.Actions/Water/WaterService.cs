using System.ComponentModel;
using System.Text.Json;
using Dockhand.Actions.Toggl;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Services;
using Microsoft.Extensions.Logging;

namespace Dockhand.Actions.Water;

/// <summary>What all water keys and the card have in common.</summary>
public sealed class WaterSettings
{
    public const string Name = "water";

    [DisplayName("Goal for the day")]
    [Unit("liters")]
    [Description("2 is only a number to start with. All water keys and the card use the same goal.")]
    public double Goal { get; set; } = 2;

    [Unit("ml")]
    [DisplayName("Your glass")]
    [Description("The same for all water keys.")]
    public int Glass { get; set; } = 250;

    [DisplayName("Remind from")]
    [Unit("o'clock")]
    [Description("The goal is spread evenly from this hour to the next one. The same for all water keys.")]
    [Advanced]
    public int From { get; set; } = 9;

    [DisplayName("Remind until")]
    [Unit("o'clock")]
    [Advanced]
    public int Until { get; set; } = 18;

    [DisplayName("Only while Toggl runs")]
    [Description("No reminders when you aren't tracking time. The same for all water keys.")]
    [Advanced]
    public bool OnlyWithToggl { get; set; }

    internal double GoalMl => Math.Clamp(double.IsFinite(Goal) ? Goal : 2, 0.1, 20) * 1000;
    internal int GlassMl => Math.Clamp(Glass, 10, 3000);
    internal (double From, double Until) Hours => (Math.Clamp(From, 0, 23), Math.Clamp(Until, Math.Clamp(From, 0, 23) + 1, 24));
}

/// <summary>Why there is a reminder or not.</summary>
public enum Reminder { Wait, Due, Reached, Early, Over, Paused, Off }

public sealed record Drink(DateTimeOffset At, int Ml);

/// <summary>Everything to show, at one moment. <paramref name="Days"/> are the last seven, today last.</summary>
public sealed record WaterStatus(int Today, double Goal, Reminder Reminder, TimeSpan Next, IReadOnlyList<Drink> Drinks, IReadOnlyList<(DateOnly Date, int Ml)> Days, int Streak, WaterSettings Settings)
{
    public float Level => (float)Math.Clamp(Today / Goal, 0, 1);

    public static WaterStatus Empty(DateTimeOffset now) => new(0, 2000, Reminder.Wait, TimeSpan.FromHours(1), [],
        [.. Enumerable.Range(-6, 7).Select(d => (DateOnly.FromDateTime(now.LocalDateTime).AddDays(d), 0))], 0, new WaterSettings());
}

/// <summary>
/// What was drunk, in a file on this PC. Drinks are kept one by one for a week and as one number a day after that.
/// Nothing runs by itself: keys and the card ask.
/// </summary>
public sealed class WaterService(DeckPaths? paths = null, ProfileStore? profiles = null, TogglService? toggl = null, TimeProvider? time = null, Integrations? integrations = null) : DeckService
{
    /// <summary>So much of a glass has to be missing before it is time for one.</summary>
    private const double Missing = 0.8;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly string? _file = paths is null ? null : Path.Combine(paths.DataDirectory, "water.json");
    private readonly object _gate = new();
    private (Profile? Of, WaterSettings Values) _settings = (null, new WaterSettings());
    private Book? _book;

    private sealed class Book
    {
        public List<Drink> Drinks { get; set; } = [];
        public Dictionary<DateOnly, int> Days { get; set; } = [];
        public bool Reminders { get; set; } = true;
        public DateTimeOffset? Snoozed { get; set; }
    }

    public DateTimeOffset Now => _time.GetLocalNow();

    /// <summary>For tests, in place of a profile.</summary>
    internal WaterSettings? Fixed { get; set; }

    private WaterSettings Settings
    {
        get
        {
            if (Fixed is not null)
                return Fixed;
            var profile = profiles?.Current;
            if (!ReferenceEquals(profile, _settings.Of))
            {
                WaterSettings? read = null;
                try
                {
                    read = profile?.Shared is { } shared && shared.TryGetValue(WaterSettings.Name, out var values) ? values.Deserialize<WaterSettings>(ProfileJson.Options) : null;
                }
                catch (JsonException ex)
                {
                    Log.LogWarning(ex, "The water settings can't be read");
                }
                _settings = (profile, read ?? new WaterSettings());
            }
            return _settings.Values;
        }
    }

    protected override Task StartAsync(CancellationToken cancellationToken)
    {
        Ready();
        return Task.CompletedTask;
    }

    private static DateOnly Day(DateTimeOffset time) => DateOnly.FromDateTime(time.LocalDateTime);

    public bool RemindersOn
    {
        get
        {
            lock (_gate)
                return Read().Reminders;
        }
    }

    /// <summary>False until the first glass: nobody is reminded who doesn't count what they drink.</summary>
    public bool WasUsed
    {
        get
        {
            lock (_gate)
                return Read() is var book && (book.Drinks.Count > 0 || book.Days.Count > 0);
        }
    }

    /// <summary>Adds a drink; 0 = the usual glass.</summary>
    public void Add(int ml = 0) => Change(book => book.Drinks.Add(new Drink(Now, ml > 0 ? Math.Min(ml, 3000) : Settings.GlassMl)));

    /// <summary>Takes today's last drink back. False if there is none.</summary>
    public bool Undo()
    {
        var done = false;
        Change(book =>
        {
            if (book.Drinks.Count > 0 && Day(book.Drinks[^1].At) == Day(Now))
            {
                book.Drinks.RemoveAt(book.Drinks.Count - 1);
                done = true;
            }
        });
        return done;
    }

    public void Snooze(TimeSpan pause) => Change(book => book.Snoozed = Now + pause);

    public void ToggleReminders() => Change(book => book.Reminders = !book.Reminders);

    public WaterStatus Status()
    {
        lock (_gate)
        {
            var (book, settings, now) = (Read(), Settings, Now);
            var today = Day(now);
            int On(DateOnly day) => book.Days.GetValueOrDefault(day) + book.Drinks.Where(d => Day(d.At) == day).Sum(d => d.Ml);
            var drunk = On(today);
            var (reminder, next) = Remind(book, settings, now, drunk);
            return new WaterStatus(drunk, settings.GoalMl, reminder, next, [.. book.Drinks.Where(d => Day(d.At) == today)],
                [.. Enumerable.Range(-6, 7).Select(i => (today.AddDays(i), On(today.AddDays(i))))], Streak(book, settings, today), settings);
        }
    }

    private (Reminder, TimeSpan) Remind(Book book, WaterSettings settings, DateTimeOffset now, int drunk)
    {
        var goal = settings.GoalMl;
        if (!book.Reminders)
            return (Reminder.Off, default);
        if (drunk >= goal)
            return (Reminder.Reached, default);
        var (from, until) = settings.Hours;
        var hour = now.LocalDateTime.TimeOfDay.TotalHours;
        if (hour < from)
            return (Reminder.Early, default);
        if (hour >= until)
            return (Reminder.Over, default);
        if (settings.OnlyWithToggl && toggl?.Running is null && integrations?.IsOff("toggl") != true)
            return (Reminder.Paused, default);
        // The hour at which so much should be drunk that the next glass is missing.
        var at = from + Math.Min(goal, drunk + settings.GlassMl * Missing) / goal * (until - from);
        var wait = TimeSpan.FromHours(at - hour);
        if (book.Snoozed - now is { } snoozed && snoozed > wait)
            wait = snoozed;
        return wait <= TimeSpan.Zero ? (Reminder.Due, default) : (Reminder.Wait, wait);
    }

    /// <summary>
    /// Days in a row at the goal. Today only counts once it is reached, and days without any drink are skipped:
    /// on those the PC was off.
    /// </summary>
    private static int Streak(Book book, WaterSettings settings, DateOnly today)
    {
        var days = new SortedDictionary<DateOnly, int>(book.Days);
        foreach (var drink in book.Drinks)
            days[Day(drink.At)] = days.GetValueOrDefault(Day(drink.At)) + drink.Ml;
        var count = 0;
        foreach (var (day, ml) in days.Reverse().Where(d => d.Value > 0 && d.Key <= today))
        {
            if (ml >= settings.GoalMl)
                count++;
            else if (day != today)
                break;
        }
        return count;
    }

    private Book Read()
    {
        if (_book is not null)
            return _book;
        try
        {
            if (_file is not null && File.Exists(_file))
                _book = JsonSerializer.Deserialize<Book>(File.ReadAllText(_file), ProfileJson.Options);
        }
        catch (JsonException ex)
        {
            // Not lost: the next drink writes a new file.
            Log.LogWarning(ex, "water.json can't be read; it is kept as water.json.bad");
            File.Copy(_file!, _file + ".bad", overwrite: true);
        }
        _book ??= new Book();
        _book.Drinks ??= [];
        _book.Days ??= [];
        return _book;
    }

    private void Change(Action<Book> change)
    {
        lock (_gate)
        {
            var book = Read();
            change(book);
            var week = Day(Now).AddDays(-7);
            foreach (var old in book.Drinks.Where(d => Day(d.At) < week).ToList())
            {
                book.Days[Day(old.At)] = book.Days.GetValueOrDefault(Day(old.At)) + old.Ml;
                book.Drinks.Remove(old);
            }
            if (_file is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                File.WriteAllText(_file + ".new", JsonSerializer.Serialize(book, ProfileJson.Options));
                File.Move(_file + ".new", _file, overwrite: true);
            }
        }
        NotifyChanged();
    }
}
