using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Departures;

[SharedSettings(HomeSettings.Name, typeof(HomeSettings))]
public sealed class WayHomeKeySettings;

/// <summary>info.home: your ride home, picked to fit the end of your workday if Feierabend shares it.</summary>
[LiveState("later", "There is time", "#ff7a59")]
[LiveState("go", "Time to go", "#f59e0b", LiveLook.Frame)]
[LiveState("none", "Nothing leaves", "#8c97ab")]
public sealed class WayHomeAction(WayHome home, DepartureService departures) : DeckAction<WayHomeKeySettings>
{
    public const string Id = "info.home";

    public override bool IsAnimated => true;

    public override Task OnAppearAsync()
    {
        home.Changed += Redraw;
        RedrawEvery(TimeSpan.FromSeconds(15));
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        home.Changed -= Redraw;
        return Task.CompletedTask;
    }

    public override void RenderPlaceholder(KeyCanvas canvas) => Message(canvas, home.Settings.IsSet ? "…" : T("Pick your stops", "Wähl deine Haltestellen"));

    private static void Message(KeyCanvas canvas, string text)
    {
        if (!canvas.Live("none", out _))
            canvas.Surface(Theme.Dim);
        canvas.Icon("train-front", KeyCanvas.Center, 46, 44, Now.RideReason.Color);
        canvas.TextBlock(text, 96, 17, Theme.Text, 2, 20);
    }

    public override void Render(KeyCanvas canvas)
    {
        if (!home.Settings.IsSet)
        {
            RenderPlaceholder(canvas);
            return;
        }
        var (rides, now) = (home.Rides(), departures.Now);
        if (rides.FirstOrDefault() is not { } ride)
        {
            var board = home.Board;
            Message(canvas, board.Error ?? (board.At is null ? "…" : T("Nothing leaves soon", "Bald fährt nichts")));
            return;
        }
        var go = ride.Leave - now < TimeSpan.FromMinutes(3);
        if (!canvas.Live(go ? "go" : "later", out _))
            canvas.Surface(go ? Theme.Warn : Now.RideReason.Color);
        canvas.Icon("train-front", 40, 32, 30, Now.RideReason.Color);
        canvas.Text(canvas.Fit(ride.Departure.Line, 66, 20, FontWeight.Bold), 62, 39, 20, Theme.Text, FontWeight.Bold, SkiaSharp.SKTextAlign.Left);
        canvas.Text(DepartureText.Clock(ride.Departure.Leaves), KeyCanvas.Center, 88, 42, Theme.Text, FontWeight.Bold);
        var leave = go ? T("go now", "jetzt los") : T($"leave {DepartureText.Clock(ride.Leave)}", $"los um {DepartureText.Clock(ride.Leave)}");
        canvas.Text(leave, KeyCanvas.Center, 120, 17, go ? Theme.Warn : Theme.Dim, FontWeight.SemiBold);
    }
}
