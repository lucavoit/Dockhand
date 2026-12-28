using Dockhand.Core;
using System.ComponentModel;
using System.Globalization;
using Dockhand.Actions.AiUsage;
using Dockhand.Actions.Departures;
using Dockhand.Actions.Desktop;
using Dockhand.Actions.Toggl;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Glance;

public sealed class DeparturesCardSettings : RouteSettings
{
    [DisplayName("Departures in the overview")]
    [Description("1 to 4. The card's own page shows more.")]
    public int Count { get; set; } = 2;
}

/// <summary>The next departures of one route. For several routes, add the card several times.</summary>
public sealed class DeparturesCard(DepartureService departures) : GlanceCard<DeparturesCardSettings>
{
    public override int OverviewRows => Math.Clamp(Settings.Count, 1, 4);

    public override string Footer
    {
        get
        {
            var now = departures.Now;
            if (!Settings.RouteAt(now).IsSet || departures.Board(Settings).At is not { } at)
                return "";
            return T($"To {Settings.Destination(now)}. {Settings.Source}, {DepartureText.Clock(at)}", $"Nach {Settings.Destination(now)}. {Settings.Source}, {DepartureText.Clock(at)}");
        }
    }

    public override IReadOnlyList<GlanceRow> Overview() => Rows(full: false);

    public override IReadOnlyList<GlanceRow> Details() => Rows(full: true);

    private IReadOnlyList<GlanceRow> Rows(bool full)
    {
        var now = departures.Now;
        var route = Settings.RouteAt(now);
        if (!route.IsSet)
            return [new GlanceRow(T("Pick your stops in the editor", "Wähl deine Haltestellen im Editor")) { Faded = true }];
        var board = departures.Board(Settings);
        var next = Settings.Next(board, now);
        if (next.Count == 0)
            return [new GlanceRow(board.Error ?? (board.At is null ? T("Loading\u2026", "Lädt…") : T("Nothing leaves soon", "Bald fährt nichts"))) { Faded = true }];
        var old = DepartureText.IsOld(board, now);
        return [.. next.Take(full ? 8 : OverviewRows).Select(r => Row(r, full, old, route.From.Count > 1, now))];
    }

    private static GlanceRow Row(Reachable r, bool full, bool old, bool severalStops, DateTimeOffset now)
    {
        var d = r.Departure;
        var delay = old ? T("no connection", "keine Verbindung") : DepartureText.Delay(d);
        var stop = severalStops ? d.From.Name : "";
        var leave = d.Cancelled || old ? "" : r.TimeToGo ? T("go now", "jetzt los") : r.LeaveIn < r.LeavesIn && r.LeaveIn < TimeSpan.FromHours(1) ? T($"go in {DepartureText.In(r.LeaveIn)}", $"los in {DepartureText.In(r.LeaveIn)}") : "";
        string Join(params string[] parts) => string.Join(" \u00B7 ", parts.Where(p => p.Length > 0));
        var day = d.Leaves.ToLocalTime().Date != now.ToLocalTime().Date ? T("tomorrow", "morgen") : "";
        if (d.Cancelled)
            delay = ""; // the value says so
        return new GlanceRow(full ? $"{DepartureText.Clock(d.Leaves)} \u2013 {DepartureText.Clock(d.Arrives)}" : DepartureText.Clock(d.Leaves),
            Join(delay, day, full && d.Platform is { Length: > 0 } platform ? T($"platform {platform}", $"Gleis {platform}") : "", stop),
            d.Cancelled ? T("cancelled", "fällt aus") : DepartureText.In(r.LeavesIn), leave)
        {
            Badge = d.Line, Faded = old || d.Cancelled,
            ValueColor = d.Cancelled ? Theme.Error : !old && r.TimeToGo ? Theme.Warn : null,
        };
    }
}

public sealed class TogglCardSettings
{
    [DisplayName("Today's hours")]
    public bool Today { get; set; } = true;

    [DisplayName("Goal for the day")]
    [Unit("hours")]
    [Description("Shows a bar. 0 = no bar.")]
    public double Goal { get; set; }
}

public sealed class TogglCard(TogglService toggl) : GlanceCard<TogglCardSettings>
{
    private static string Hours(TimeSpan t) => $"{(int)t.TotalHours}:{t.Minutes:00}";

    public override IReadOnlyList<GlanceRow> Overview() => Rows(full: false);

    public override IReadOnlyList<GlanceRow> Details() => Rows(full: true);

    private List<GlanceRow> Rows(bool full)
    {
        if (toggl.LastError is { } error && toggl.Running is null)
            return [new GlanceRow(toggl.State == Dockhand.Core.Services.ServiceState.Ready ? error : T("Toggl isn't connected", "Toggl ist nicht verbunden")) { Faded = true }];
        var now = DateTimeOffset.Now;
        var today = toggl.Today(now);
        float? level = Settings.Goal > 0 ? (float)(today.TotalHours / Settings.Goal) : null;
        var project = toggl.Running?.ProjectId is { } id ? toggl.Projects.GetValueOrDefault(id) : null;
        var color = project?.Color is { } c ? KeyCanvas.Color(c) : (SKColor?)null;
        var what = toggl.Running is not { } running ? T("Not tracking", "Keine Zeit läuft")
            : project?.Name ?? (running.Description is { Length: > 0 } said ? said : T("No project", "Kein Projekt"));
        var time = toggl.Running?.Elapsed(now) is { } elapsed ? Hours(elapsed) : "";
        if (!full)
            return [new GlanceRow(what, time, Settings.Today ? T($"{Hours(today)} today", $"{Hours(today)} heute") : "") { Color = color, Level = level, Faded = toggl.Running is null }];
        List<GlanceRow> rows = [new GlanceRow(what, toggl.Running?.Description is { Length: > 0 } description && description != what ? description : "", time) { Color = color, Faded = toggl.Running is null }];
        if (Settings.Today)
            rows.Add(new GlanceRow(T("Today", "Heute"), "", Settings.Goal > 0 ? T($"{Hours(today)} of {Hours(TimeSpan.FromHours(Settings.Goal))}", $"{Hours(today)} von {Hours(TimeSpan.FromHours(Settings.Goal))}") : Hours(today)) { Level = level });
        foreach (var p in toggl.RecentProjects.Select(p => (p.Name, p.Color, Time: toggl.Today(p.Id, now))).Where(p => p.Time > TimeSpan.Zero).OrderByDescending(p => p.Time).Take(5))
            rows.Add(new GlanceRow(p.Name, "", Hours(p.Time)) { Level = (float)(p.Time / today), Color = p.Color is { } own ? KeyCanvas.Color(own) : null });
        return rows;
    }
}

public sealed class PcCardSettings
{
    public bool Processor { get; set; } = true;
    public bool Memory { get; set; } = true;
    public bool Graphics { get; set; }
    public bool Temperature { get; set; }
}

public sealed class PcCard : GlanceCard<PcCardSettings>
{
    public override IReadOnlyList<GlanceRow> Overview()
    {
        // One line for all of them: "CPU 23 %   RAM 41 %".
        var shown = Readings(all: false).Select(r => $"{r.Short} {r.Text}").ToList();
        return [new GlanceRow(shown.Count == 0 ? T("Nothing picked", "Nichts gewählt") : string.Join("    ", shown)) { Faded = shown.Count == 0 }];
    }

    public override IReadOnlyList<GlanceRow> Details() => [.. Readings(all: true).Select(r => new GlanceRow(r.Name, "", r.Text)
    {
        Level = (float)((r.Value ?? 0) / 100), Color = r.Value >= 90 ? Theme.Error : r.Value >= 70 ? Theme.Warn : null, Faded = r.Value is null,
    })];

    private IEnumerable<(string Name, string Short, double? Value, string Text)> Readings(bool all)
    {
        var s = SystemStats.Read(); // reads at most once a second
        static string Percent(double? v) => v is { } p ? $"{p:0} %" : "n/a";
        if (all || Settings.Processor)
            yield return (T("Processor", "Prozessor"), "CPU", s.Cpu, Percent(s.Cpu));
        if (all || Settings.Memory)
            yield return (T("Memory", "Speicher"), "RAM", s.Ram, Percent(s.Ram));
        if (all || Settings.Graphics)
            yield return (T("Graphics", "Grafik"), "GPU", s.Gpu, Percent(s.Gpu));
        if (all || Settings.Temperature)
            yield return (T("Temperature", "Temperatur"), T("Temp", "Temp"), s.TemperatureC, s.TemperatureC is { } t ? $"{t:0} °C" : "n/a");
    }
}

public sealed class AiUsageCardSettings
{
    [DisplayName("Usage of")]
    [Choices("claude|Claude Code", "copilot|GitHub Copilot")]
    public string Provider { get; set; } = "claude";

    [DisplayName("Claude limit")]
    [Unit("thousand tokens")]
    [Description("For 5 hours. 0 = your highest so far.")]
    [ShowWhen(nameof(Provider), "claude")]
    public double ClaudeLimit { get; set; }
}

public sealed class AiUsageCard(AiUsageService usage) : GlanceCard<AiUsageCardSettings>
{
    private bool IsClaude => string.Equals(Settings.Provider, "claude", StringComparison.OrdinalIgnoreCase);

    public override IReadOnlyList<GlanceRow> Overview() => [Rows()[0]];

    public override IReadOnlyList<GlanceRow> Details() => Rows();

    private List<GlanceRow> Rows()
    {
        var s = usage.Current;
        if (IsClaude)
        {
            if (s.Claude is not { } c)
                return [new GlanceRow(s.ClaudeError ?? T("No data", "Keine Daten")) { Faded = true }];
            var own = (long)(Settings.ClaudeLimit * 1000);
            return [Row(T("Claude, 5 hours", "Claude, 5 Stunden"), c.Block.Used, own > 0 ? own : c.Block.AutoLimit, c.Block.ResetsAt), Row(T("Claude, today", "Claude, heute"), c.Today.Used, c.Today.AutoLimit, c.Today.ResetsAt), Row(T("Claude, 7 days", "Claude, 7 Tage"), c.Week.Used, c.Week.AutoLimit, c.Week.ResetsAt)];
        }
        if (s.Copilot is not { } q)
            return [new GlanceRow(s.CopilotNeedsSignIn ? T("Copilot needs a sign-in: press its key", "Copilot braucht eine Anmeldung: Drück seine Taste") : s.CopilotError ?? T("No data", "Keine Daten")) { Faded = true }];
        return [Row("Copilot", q.Used, q.Unlimited ? 0 : q.Limit, q.ResetsAt)];
    }

    private static GlanceRow Row(string name, long used, long limit, DateTimeOffset? resets)
    {
        var share = limit > 0 ? used / (double)limit : 0;
        var until = AiUsageAction.UntilReset(resets);
        return new GlanceRow(name, until.Length > 0 ? T($"resets in {until}", $"neu in {until}") : "", limit > 0 ? $"{share * 100:0} %" : AiUsageAction.Fmt(used),
            limit > 0 ? T($"{AiUsageAction.Fmt(used)} of {AiUsageAction.Fmt(limit)}", $"{AiUsageAction.Fmt(used)} von {AiUsageAction.Fmt(limit)}") : "")
        {
            Level = limit > 0 ? (float)share : null, Color = share >= 0.9 ? Theme.Error : share >= 0.7 ? Theme.Warn : null,
        };
    }
}

public sealed class CountdownCardSettings
{
    [Example("2027-07-10")]
    [Description("Year, month and day.")]
    [Needed("Add the date to count to.")]
    public string Date { get; set; } = "";

    [DisplayName("Every year")]
    [Description("For birthdays: counts to the next one.")]
    public bool EveryYear { get; set; }
}

public sealed class CountdownCard : GlanceCard<CountdownCardSettings>
{
    /// <summary>For tests.</summary>
    internal Func<DateOnly> Today { get; init; } = () => DateOnly.FromDateTime(DateTime.Now);

    public override IReadOnlyList<GlanceRow> Overview()
    {
        if (!DateOnly.TryParseExact(Settings.Date.Trim(), "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return [new GlanceRow(T("Set a date in the editor", "Leg im Editor ein Datum fest")) { Faded = true }];
        var today = Today();
        var first = date;
        if (Settings.EveryYear)
        {
            for (var years = Math.Max(0, today.Year - first.Year); date < today; years++)
                date = first.AddYears(years); // from the first one, so 29 February stays that
        }
        var days = date.DayNumber - today.DayNumber;
        return [new GlanceRow(date.ToString(T("d MMMM yyyy", "d. MMMM yyyy"), Texts.Culture), date.ToString("dddd", Texts.Culture),
            days switch { 0 => T("today", "heute"), 1 => T("tomorrow", "morgen"), -1 => T("yesterday", "gestern"), > 1 => T($"{days} days", $"{days} Tage"), _ => T($"{-days} days ago", $"vor {-days} Tagen") }) { ValueColor = days == 0 ? Theme.Warn : null }];
    }
}
