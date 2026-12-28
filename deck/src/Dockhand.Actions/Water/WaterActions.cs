using Dockhand.Core;
using System.ComponentModel;
using System.Globalization;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Water;

[SharedSettings(WaterSettings.Name, typeof(WaterSettings))]
public sealed class WaterKeySettings
{
    [Choices("glass|A glass that fills up", "next|The next drink", "day|Today by the hour", "week|The last 7 days", "streak|Days in a row at your goal")]
    public string Show { get; set; } = "glass";

    [DisplayName("A press")]
    [Choices("add|Adds a glass", "undo|Takes the last one back", "snooze|Pauses reminders for 15 minutes")]
    public string Press { get; set; } = "add";

    [DisplayName("Another amount")]
    [Unit("ml")]
    [Description("For this key only, e.g. a bottle. 0 = your glass.")]
    [Advanced]
    [ShowWhen(nameof(Press), "add")]
    public int Amount { get; set; }

    [Example("What it shows")]
    public string? Label { get; set; }

    [Color]
    public string? Color { get; set; }
}

internal static class WaterText
{
    public static readonly SKColor Blue = KeyCanvas.Color("#22b8cf");

    public static string Liters(double ml) => (ml / 1000).ToString("0.##", Texts.Culture) + " L";

    /// <summary>Whole minutes, never 0: then it would be due.</summary>
    public static int Minutes(TimeSpan next) => Math.Max(1, (int)Math.Ceiling(next.TotalMinutes));

    public static string Why(WaterStatus s) => s.Reminder switch
    {
        Reminder.Due => T("drink now", "jetzt trinken"),
        Reminder.Reached => T("goal reached", "Ziel erreicht"),
        Reminder.Early => T($"from {s.Settings.Hours.From:0}:00", $"ab {s.Settings.Hours.From:0}:00"),
        Reminder.Over => T("done for today", "für heute fertig"),
        Reminder.Paused => T("Toggl isn't running", "Toggl läuft nicht"),
        Reminder.Off => T("reminders off", "Erinnerung aus"),
        _ => T($"next in {In(s.Next)}", $"wieder in {In(s.Next)}"),
    };

    public static string In(TimeSpan next) => Minutes(next) is var m && m < 60 ? $"{m} min" : $"{m / 60} h {m % 60:00}";
}

/// <summary>water.drink: a press adds a glass; it shows one thing about today or the week.</summary>
[LiveState("fine", "On your way", "#22b8cf")]
[LiveState("due", "Time to drink", "#f59e0b", LiveLook.Frame)]
[LiveState("reached", "Goal reached", "#34d399")]
public sealed class WaterAction(WaterService water) : DeckAction<WaterKeySettings>
{
    /// <summary>Yesterday's amount is wrong today, so it never comes from the frame cache.</summary>
    public override bool IsAnimated => true;

    public override ActionFace? Face => new(Settings.Label is { Length: > 0 } l ? l : Settings.Press switch { "undo" => T("Undo drink", "Glas zurücknehmen"), "snooze" => T("Drink later", "Später trinken"), _ => T("Drink water", "Wasser trinken") },
        Accent, ActionFaces.IconOf("glass-water", Accent));

    public override Task OnAppearAsync()
    {
        water.Changed += Redraw;
        RedrawEvery(TimeSpan.FromSeconds(20));
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        water.Changed -= Redraw;
        return Task.CompletedTask;
    }

    public override Task OnKeyDownAsync()
    {
        switch (Settings.Press)
        {
            case "undo":
                if (!water.Undo())
                    ShowAlert();
                break;
            case "snooze":
                water.Snooze(TimeSpan.FromMinutes(15));
                break;
            default:
                water.Add(Settings.Amount);
                break;
        }
        return Task.CompletedTask;
    }

    private SKColor Accent => Settings.Color is { Length: > 0 } c ? KeyCanvas.Color(c) : WaterText.Blue;

    public override void RenderPlaceholder(KeyCanvas canvas) => Draw(canvas, WaterStatus.Empty(DateTimeOffset.Now), known: false);

    public override void Render(KeyCanvas canvas) => Draw(canvas, water.Status());

    /// <param name="known">False before Dockhand runs: then the goal isn't known, so it isn't shown.</param>
    private void Draw(KeyCanvas canvas, WaterStatus s, bool known = true)
    {
        // Only the key about the next drink asks for attention, so a page of water keys stays calm.
        var state = Settings.Show == "next" && s.Reminder == Reminder.Due ? "due" : s.Today >= s.Goal ? "reached" : "fine";
        var own = state == "fine" && Settings.Color is { Length: > 0 } ? Accent : (SKColor?)null;
        if (!canvas.Live(state, out _, own))
            canvas.Surface(state == "due" ? Theme.Warn : state == "reached" ? Theme.Ok : Accent);
        var label = Settings.Label is { Length: > 0 } l ? l : Title;
        // On its own light face, cartoon draws in ink.
        var ink = canvas.Preset == KeyStyle.Cartoon ? KeyCanvas.Ink : state == "reached" ? Theme.Ok : Accent;
        switch (Settings.Show)
        {
            case "next":
                Head(canvas, label ?? T("Next drink", "Nächstes Glas"));
                DrawNext(canvas, s);
                break;
            case "day":
                Head(canvas, label ?? T("Today", "Heute"));
                DrawDay(canvas, s, ink);
                Foot(canvas, known ? T($"{WaterText.Liters(s.Today)} of {WaterText.Liters(s.Goal)}", $"{WaterText.Liters(s.Today)} von {WaterText.Liters(s.Goal)}") : "0 L");
                break;
            case "week":
                Head(canvas, label ?? T("7 days", "7 Tage"));
                DrawWeek(canvas, s, ink);
                Foot(canvas, known ? T($"goal {WaterText.Liters(s.Goal)}", $"Ziel {WaterText.Liters(s.Goal)}") : T("goal", "Ziel"));
                break;
            case "streak":
                Head(canvas, label ?? T("Streak", "Serie"));
                canvas.Icon("flame", KeyCanvas.Center, 54, 34, Accent);
                canvas.Text(s.Streak.ToString(CultureInfo.InvariantCulture), KeyCanvas.Center, 105, 38, Theme.Text, FontWeight.Bold);
                Foot(canvas, s.Streak == 1 ? T("day at goal", "Tag am Ziel") : T("days at goal", "Tage am Ziel"));
                break;
            default:
                Head(canvas, label ?? (known ? T($"of {WaterText.Liters(s.Goal)}", $"von {WaterText.Liters(s.Goal)}") : T("Today", "Heute")));
                DrawGlass(canvas, s.Level, ink);
                canvas.Text(WaterText.Liters(s.Today), KeyCanvas.Center, 128, 20, Theme.Text, FontWeight.Bold);
                break;
        }
    }

    private static void Head(KeyCanvas canvas, string text) =>
        canvas.Text(canvas.Fit(text, 112, 16, FontWeight.SemiBold), KeyCanvas.Center, 28, 16, Theme.Dim, FontWeight.SemiBold);

    private static void Foot(KeyCanvas canvas, string text) =>
        canvas.Text(canvas.Fit(text, 116, 15, FontWeight.SemiBold), KeyCanvas.Center, 126, 15, Theme.Dim, FontWeight.SemiBold);

    private void DrawNext(KeyCanvas canvas, WaterStatus s)
    {
        switch (s.Reminder)
        {
            case Reminder.Wait:
                var minutes = WaterText.Minutes(s.Next);
                canvas.Text(minutes < 60 ? minutes.ToString(CultureInfo.InvariantCulture) : WaterText.In(s.Next), KeyCanvas.Center, 86, minutes < 60 ? 46 : 32, Theme.Text, FontWeight.Bold);
                Foot(canvas, minutes < 60 ? "min" : "");
                break;
            case Reminder.Due:
                canvas.Icon("glass-water", KeyCanvas.Center, 62, 40, Accent);
                canvas.Text(T("Drink", "Trink"), KeyCanvas.Center, 116, 26, Theme.Text, FontWeight.Bold);
                break;
            default:
                canvas.Icon(s.Reminder switch { Reminder.Reached => "check", Reminder.Off => "bell-off", _ => "clock" }, KeyCanvas.Center, 64, 40, s.Reminder == Reminder.Reached ? Theme.Ok : Theme.Dim);
                Foot(canvas, WaterText.Why(s));
                break;
        }
    }

    private static void DrawGlass(KeyCanvas canvas, float level, SKColor ink)
    {
        const float top = 38, bottom = 106;
        using var glass = SKPath.ParseSvgPathData("M50 38H94L90 99Q89.5 106 83 106H61Q54.5 106 54 99Z");
        canvas.Canvas.Save();
        canvas.Canvas.ClipPath(glass, antialias: true);
        var height = (bottom - top) * level;
        canvas.Rect(46, bottom - height, 52, height, ink.WithAlpha(210));
        canvas.Canvas.Restore();
        using var line = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 3.5f, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true, Color = canvas.Preset == KeyStyle.Cartoon ? KeyCanvas.Ink : Theme.Text };
        canvas.Canvas.DrawPath(glass, line);
    }

    private static void DrawDay(KeyCanvas canvas, WaterStatus s, SKColor ink)
    {
        // At most twelve bars, so long days take two hours for each. What is outside counts to the first or last.
        var (from, until) = s.Settings.Hours;
        var step = Math.Ceiling((until - from) / 12);
        var bars = new int[(int)Math.Ceiling((until - from) / step)];
        foreach (var drink in s.Drinks)
            bars[Math.Clamp((int)((drink.At.LocalDateTime.TimeOfDay.TotalHours - from) / step), 0, bars.Length - 1)] += drink.Ml;
        Bars(canvas, [.. bars.Select(b => (b, ink))], Math.Max(2 * s.Settings.GlassMl, bars.Max()), ink);
    }

    private static void DrawWeek(KeyCanvas canvas, WaterStatus s, SKColor ink)
    {
        var most = Math.Max(s.Goal * 1.15, s.Days.Max(d => d.Ml));
        var good = canvas.Preset == KeyStyle.Cartoon ? KeyCanvas.Ink : Theme.Ok;
        Bars(canvas, [.. s.Days.Select(d => (d.Ml, d.Ml >= s.Goal ? good : ink.WithAlpha(170)))], most, ink);
        var y = Bottom - (float)(s.Goal / most) * Tall;
        for (var x = 20f; x < 124; x += 9)
            canvas.Rect(x, y, 5, 1.5f, canvas.Preset == KeyStyle.Cartoon ? KeyCanvas.Ink : Theme.Dim);
    }

    private const float Bottom = 104, Tall = 62;

    private static void Bars(KeyCanvas canvas, IReadOnlyList<(int Ml, SKColor Color)> bars, double most, SKColor ink)
    {
        const float left = 20, width = 104;
        var step = width / bars.Count;
        for (var i = 0; i < bars.Count; i++)
        {
            var height = Math.Max(3, (float)(bars[i].Ml / most) * Tall);
            canvas.RoundRect(left + i * step + step * 0.13f, Bottom - height, step * 0.74f, height, Math.Min(3, height / 2), bars[i].Ml > 0 ? bars[i].Color : ink.WithAlpha(60));
        }
    }
}

public sealed class WaterRemindersSettings
{
    [Example("Reminders")]
    public string? Label { get; set; }
}

/// <summary>water.reminders: on or off, with the red frame that muted things have.</summary>
[LiveState("on", "Reminders on", "#22b8cf")]
[LiveState("off", "Reminders off", "#ef4444", LiveLook.Frame)]
public sealed class WaterRemindersAction(WaterService water) : DeckAction<WaterRemindersSettings>
{
    public override bool IsAnimated => true;

    private string Label => Settings.Label is { Length: > 0 } l ? l : Title ?? T("Reminders", "Erinnerungen");

    public override ActionFace? Face => new(Settings.Label is { Length: > 0 } l ? l : T("Water reminders", "Trinkerinnerungen"), WaterText.Blue, ActionFaces.IconOf("bell", WaterText.Blue));

    public override ActionNow? StateNow => water.RemindersOn ? new(WaterText.Blue, "bell") : new(Theme.Error, "bell-off");

    public override Task OnAppearAsync()
    {
        water.Changed += Redraw;
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        water.Changed -= Redraw;
        return Task.CompletedTask;
    }

    public override Task OnKeyDownAsync()
    {
        water.ToggleReminders();
        return Task.CompletedTask;
    }

    public override void RenderPlaceholder(KeyCanvas canvas) => Draw(canvas, true);

    public override void Render(KeyCanvas canvas) => Draw(canvas, water.RemindersOn);

    private void Draw(KeyCanvas canvas, bool on)
    {
        if (!canvas.Live(on ? "on" : "off", out _))
            canvas.Surface(on ? WaterText.Blue : Theme.Error);
        canvas.Text(canvas.Fit(Label, 112, 16, FontWeight.SemiBold), KeyCanvas.Center, 28, 16, Theme.Dim, FontWeight.SemiBold);
        canvas.Icon(on ? "bell" : "bell-off", KeyCanvas.Center, 64, 42, on ? WaterText.Blue : Theme.Error);
        canvas.Text(on ? T("On", "Ein") : T("Off", "Aus"), KeyCanvas.Center, 118, 26, Theme.Text, FontWeight.Bold);
    }
}
