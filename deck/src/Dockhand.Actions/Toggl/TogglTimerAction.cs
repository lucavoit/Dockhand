using System.ComponentModel;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Toggl;

public sealed class TogglTimerSettings
{
    [DisplayName("Show today's total")]
    public bool ShowToday { get; set; } = true;

    [DisplayName("Show the description")]
    public bool ShowDescription { get; set; } = true;

    [DisplayName("Look for timers started elsewhere")]
    [Description("In Toggl's app or on its website. Its free plan allows about 30 requests an hour; each look uses 1 and each press 2 or 3.")]
    [Advanced]
    [Choices("0|Only when you press a key", "2|Every 2 minutes", "5|Every 5 minutes", "10|Every 10 minutes", "30|Every 30 minutes")]
    public int SyncMinutes { get; set; } = TogglService.DefaultSyncMinutes;
}

/// <summary>
/// toggl.timer: the running Toggl timer on the deck, in place of Toggl's mini timer window.
/// Shows project, description and elapsed time (counted locally, every second). Press stops the
/// timer, or resumes the last entry when nothing runs. A Toggl knob picks a project to start;
/// the pick shows here.
/// </summary>
[LiveState("tracking", "Tracking", "")]
[LiveState("idle", "Not tracking", "#f59e0b", LiveLook.Frame)]
public sealed class TogglTimerAction(TogglService toggl) : DeckAction<TogglTimerSettings>
{
    private Action? _onChanged;
    private bool _busy;

    public override ActionNow? StateNow => toggl.Running is { } running
        ? new ActionNow(ProjectOf(running.ProjectId).Color, Label: Clock(running.Elapsed(DateTimeOffset.UtcNow))) : null;

    public override PressPolicy WhenNotReady => PressPolicy.Reject;

    public override Task OnAppearAsync()
    {
        _onChanged = Redraw;
        toggl.Changed += _onChanged;
        toggl.SetSyncMinutes(Settings.SyncMinutes);
        RedrawEvery(TimeSpan.FromSeconds(1));
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        toggl.Changed -= _onChanged;
        return Task.CompletedTask;
    }

    public override async Task OnKeyDownAsync()
    {
        _busy = true;
        Redraw();
        try
        {
            await toggl.PressAsync();
            ShowOk();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.LogWarning("Toggl timer press failed: {Message}", ex.Message);
            ShowAlert();
        }
        finally
        {
            _busy = false;
            Redraw();
        }
    }

    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t:mm\\:ss}";

    public static string Short(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{t.Minutes}m";

    private (string Name, SKColor Color) ProjectOf(long? id)
    {
        if (id is { } p && toggl.Projects.TryGetValue(p, out var project))
            return (project.Name, project.Color is { Length: 7 } c ? KeyCanvas.Color(c) : Theme.Accent);
        return (id is null ? T("No project", "Kein Projekt") : T("Project", "Projekt"), Theme.Dim);
    }

    public override void RenderPlaceholder(KeyCanvas canvas)
    {
        canvas.Surface(Theme.Dim);
        canvas.Text("Toggl", KeyCanvas.Center, 66, 22, Theme.Text, FontWeight.Bold);
        canvas.Text(T("connecting…", "verbindet…"), KeyCanvas.Center, 92, 15, Theme.Dim, FontWeight.SemiBold);
    }

    public override void Render(KeyCanvas g)
    {
        var now = DateTimeOffset.UtcNow;
        var running = toggl.Running;

        if (toggl.Picked is { } pick)
        {
            var color = pick.Color is { Length: 7 } c ? KeyCanvas.Color(c) : Theme.Accent;
            g.Surface(color, emphasis: 0.4f);
            g.AccentPill(color);
            g.Text(running?.ProjectId == pick.Id ? T("Stop", "Stopp") : T("Start", "Start"), KeyCanvas.Center, 40, 16, Theme.Dim, FontWeight.SemiBold);
            g.TextBlock(pick.Name, 70, 22, Theme.Text, 2, 25, FontWeight.Bold, 128);
            g.Text(T("press", "drücken"), KeyCanvas.Center, 130, 14, Theme.Dim, FontWeight.SemiBold);
            return;
        }

        if (running is not null)
        {
            var (name, color) = ProjectOf(running.ProjectId);
            // In the project's color, unless the key says otherwise.
            var live = g.Live("tracking", out var shown, color, emphasis: 1);
            if (live)
                color = shown.Color;
            else
                g.Surface(color, emphasis: 1);
            if (!live || shown.Look == LiveLook.Icon)
                g.AccentPill(color, 60);
            g.Text(g.Fit(name, KeyCanvas.Size - 20, 17, FontWeight.SemiBold), KeyCanvas.Center, 40, 17, Theme.Text, FontWeight.SemiBold);
            var clock = Clock(running.Elapsed(now));
            g.Text(clock, KeyCanvas.Center, 82, clock.Length > 5 ? 32 : 38, Theme.Text, FontWeight.Bold);
            var line = Settings.ShowDescription && !string.IsNullOrWhiteSpace(running.Description) ? running.Description!
                : Settings.ShowToday ? T($"today {Short(toggl.Today(now))}", $"heute {Short(toggl.Today(now))}") : "";
            if (line.Length > 0)
                g.Text(g.Fit(line, KeyCanvas.Size - 20, 15, FontWeight.SemiBold), KeyCanvas.Center, 110, 15, Theme.Dim, FontWeight.SemiBold);
            if (Settings.ShowDescription && !string.IsNullOrWhiteSpace(running.Description) && Settings.ShowToday)
                g.Text(T($"today {Short(toggl.Today(now))}", $"heute {Short(toggl.Today(now))}"), KeyCanvas.Center, 130, 13, Theme.Dim, FontWeight.SemiBold);
            return;
        }

        if (!g.Live("idle", out _))
            g.Surface(Theme.Dim);
        g.Text(T("No timer", "Kein Timer"), KeyCanvas.Center, 48, 20, Theme.Text, FontWeight.Bold);
        if (toggl.LastError is { } error)
            g.TextBlock(error, 82, 14, Theme.Error, 2, 16, FontWeight.SemiBold, 128);
        else if (_busy)
            g.Text("…", KeyCanvas.Center, 86, 20, Theme.Dim, FontWeight.SemiBold);
        else if (toggl.Last is { } last)
        {
            var (name, color) = ProjectOf(last.ProjectId);
            g.Text(T("press to resume", "drücken: weiter"), KeyCanvas.Center, 78, 14, Theme.Dim, FontWeight.SemiBold);
            g.Text(g.Fit(name, KeyCanvas.Size - 20, 17, FontWeight.SemiBold), KeyCanvas.Center, 100, 17, color, FontWeight.SemiBold);
        }
        if (Settings.ShowToday)
            g.Text(T($"today {Short(toggl.Today(now))}", $"heute {Short(toggl.Today(now))}"), KeyCanvas.Center, 130, 13, Theme.Dim, FontWeight.SemiBold);
    }
}

/// <summary>
/// toggl.knob: opens the project menu (see its registration). What is here runs only where menus
/// can't be shown: turn to pick a project (shown on the Toggl timer key), press to start it. Pressing
/// without a pick stops the running timer, or resumes the last one.
/// </summary>
public sealed class TogglKnobAction(TogglService toggl) : DeckAction
{
    public override PressPolicy WhenNotReady => PressPolicy.Reject;

    public override Task OnTurnAsync(int ticks)
    {
        toggl.MovePick(ticks);
        return Task.CompletedTask;
    }

    public override async Task OnKeyDownAsync()
    {
        try
        {
            await toggl.PressAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.LogWarning("Toggl knob press failed: {Message}", ex.Message);
        }
    }
}
