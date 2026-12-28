using System.ComponentModel;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Departures;

public sealed class NextDepartureSettings : RouteSettings
{
    [Example("Where it goes")]
    public string? Label { get; set; }

    [Color]
    public string? Color { get; set; }
}

/// <summary>info.departure: the next train or bus of a route that can still be reached. A press opens Glance.</summary>
[LiveState("later", "There is time", "#38bdf8")]
[LiveState("go", "Time to go", "#f59e0b", LiveLook.Frame)]
[LiveState("none", "Nothing leaves", "#8c97ab")]
public sealed class NextDepartureAction(DepartureService departures) : DeckAction<NextDepartureSettings>
{
    internal static readonly SKColor Blue = KeyCanvas.Color("#38bdf8");

    /// <summary>Minutes from yesterday are wrong today, so it never comes from the frame cache.</summary>
    public override bool IsAnimated => true;

    public override Task OnAppearAsync()
    {
        departures.Changed += Redraw;
        RedrawEvery(TimeSpan.FromSeconds(15));
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        departures.Changed -= Redraw;
        return Task.CompletedTask;
    }

    private SKColor Accent => Settings.Color is { Length: > 0 } c ? KeyCanvas.Color(c) : Blue;

    private void Surface(KeyCanvas canvas, string state)
    {
        var own = state == "later" && Settings.Color is { Length: > 0 } ? Accent : (SKColor?)null;
        if (!canvas.Live(state, out _, own))
            canvas.Surface(state == "go" ? Theme.Warn : state == "none" ? Theme.Dim : Accent);
    }

    public override void RenderPlaceholder(KeyCanvas canvas)
    {
        var now = DateTimeOffset.Now;
        Message(canvas, Settings.RouteAt(now).IsSet ? "\u2026" : T("Pick your stops", "Wähl deine Haltestellen"), now);
    }

    private void Message(KeyCanvas canvas, string text, DateTimeOffset now)
    {
        Surface(canvas, "none");
        canvas.Icon("train-front", KeyCanvas.Center, 42, 42, Accent);
        canvas.TextBlock(text, 84, 17, Theme.Text, 2, 20);
        if (Name(now) is { } name)
            canvas.Text(canvas.Fit(name, 120, 15, FontWeight.SemiBold), KeyCanvas.Center, 128, 15, Theme.Dim, FontWeight.SemiBold);
    }

    private string? Name(DateTimeOffset now) => Settings.Label is { Length: > 0 } label ? label : Title ?? Settings.Destination(now);

    public override void Render(KeyCanvas canvas)
    {
        var now = departures.Now;
        if (!Settings.RouteAt(now).IsSet)
        {
            RenderPlaceholder(canvas);
            return;
        }
        var board = departures.Board(Settings);
        if (Settings.Next(board, now).FirstOrDefault(r => !r.Departure.Cancelled) is not { } next)
        {
            Message(canvas, board.Error ?? (board.At is null ? "\u2026" : T("Nothing leaves soon", "Bald fährt nichts")), now);
            return;
        }
        var d = next.Departure;
        var old = DepartureText.IsOld(board, now);
        Surface(canvas, next.TimeToGo && !old ? "go" : "later");

        // The line on its badge, and when it leaves.
        // A long name such as "REX 4756" is cut to its first word. Both keep clear of the frame.
        const float side = 19, most = 52;
        var line = canvas.Measure(d.Line, 16, FontWeight.Bold) + 10 <= most ? d.Line : d.Line.Split(' ')[0];
        var width = Math.Clamp(canvas.Measure(line, 16, FontWeight.Bold) + 10, 28, most);
        GlanceBadge.Draw(canvas, line, side, 18, width, 24, 16, Accent);
        canvas.Text(DepartureText.Clock(d.Leaves), KeyCanvas.Size - side, 36, 18, Theme.Text, FontWeight.SemiBold, SKTextAlign.Right);

        var minutes = (int)next.LeavesIn.TotalMinutes;
        var color = old ? Theme.Dim : Theme.Text;
        if (minutes < 60)
        {
            canvas.Text(minutes.ToString(System.Globalization.CultureInfo.InvariantCulture), KeyCanvas.Center, 86, 46, color, FontWeight.Bold);
            canvas.Text("min", KeyCanvas.Center, 103, 14, Theme.Dim, FontWeight.SemiBold);
        }
        else
        {
            canvas.Text(DepartureText.In(next.LeavesIn), KeyCanvas.Center, 84, 32, color, FontWeight.Bold);
        }
        var name = Name(now);
        // Late or leaving is more important than where it goes.
        var note = old ? T("no connection", "keine Verbindung") : next.TimeToGo ? T("go now", "jetzt los") : d is { Live: true, DelayMinutes: not 0 } ? DepartureText.Delay(d) : name is null ? "" : canvas.Fit(name, 120, 16, FontWeight.SemiBold);
        canvas.Text(note, KeyCanvas.Center, 126, 16, !old && (next.TimeToGo || d is { Live: true, DelayMinutes: > 0 }) ? Theme.Warn : Theme.Dim, FontWeight.SemiBold);
    }
}

/// <summary>The number of a line on a colored plate.</summary>
internal static class GlanceBadge
{
    public static void Draw(KeyCanvas canvas, string text, float x, float y, float width, float height, float size, SKColor color)
    {
        canvas.RoundRect(x, y, width, height, 6, color);
        var ink = color.Red * 0.3f + color.Green * 0.59f + color.Blue * 0.11f > 140 ? new SKColor(0x10, 0x14, 0x1D) : SKColors.White;
        var shown = canvas.Fit(text, width - 6, size, FontWeight.Bold);
        canvas.Text(shown, x + width / 2, y + height / 2 + size * 0.36f, size, ink, FontWeight.Bold, exactColor: true);
    }
}
