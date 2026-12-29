using System.ComponentModel;
using Dockhand.Actions.Departures;
using Dockhand.Actions.Info;
using Dockhand.Actions.Media;
using Dockhand.Core.Actions;
using Dockhand.Core.Companion;
using Dockhand.Core.Configuration;
using Dockhand.Core.Connect;
using Dockhand.Core.Rendering;
using Microsoft.Extensions.DependencyInjection;
using OtterKit;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Now;

[SharedSettings(HomeSettings.Name, typeof(HomeSettings))]
public sealed class NowSettings
{
    /// <summary>Called "heli" since the time when Helpmut lived here.</summary>
    public const string Otter = "heli", Clock = "clock", Song = "song";

    [DisplayName("While nothing needs you")]
    [Choices(Otter + "|Dockmar works there", Clock + "|The time", Song + "|The song that plays")]
    public string Quiet { get; set; } = Otter;

    [DisplayName("What may speak up")]
    [Description("One at a time, the topmost first. A press deals with it, a long press sends it away for 15 minutes.")]
    [Choices("ride|Time to go|10 minutes before you have to leave for your ride home. A press clocks you out.",
        "timer|Timer ended|A countdown on this page is done. A press stops it.",
        "in|Clock in?|The PC is in use, but you aren't clocked in. A press clocks you in.",
        "break|Break is due|You have worked long enough without one. A press starts it.",
        "rain|Rain on your way|Rain is likely when you leave. A press opens Glance.",
        "water|Drink something|Your next glass is due. A press adds it.")]
    public List<string> Order { get; set; } = ["ride", "timer", "in", "break", "rain", "water"];

    [DisplayName("Lock the PC when it is time to go")]
    [Description("The press that clocks you out locks the PC too.")]
    public bool LockPc { get; set; }
}

/// <summary>
/// deck.now: shows whatever needs you right now, and a press deals with it. One thing at a time; dots say how many
/// more wait. While there is nothing, Dockmar does his work there.
/// </summary>
public sealed class NowAction(NowBoard board, OtterLife otters, Together together, RainReason rain, IServiceProvider services, ProfileStore profiles, FinishedTimers timers) : DeckAction<NowSettings>
{
    public const string Id = "deck.now";

    /// <summary>A press this soon after the key changed is meant for what it showed before.</summary>
    private const int AimMs = 400;

    private readonly object _gate = new();
    /// <summary>Only when the song is wanted: a service in the constructor is one the key waits for, and this one starts on demand.</summary>
    private NowPlayingService? _media;
    private NowCall? _shown, _before;
    private long _changedAt;
    private Timer? _hold;
    private bool _down, _sentAway;
    private DateTimeOffset? _over;

    /// <summary>What needed you a while ago must not show up at the next start.</summary>
    public override bool IsAnimated => true;

    private bool HasOtter => Settings.Quiet == NowSettings.Otter;

    public override Task OnAppearAsync()
    {
        together.Changed += Look;
        timers.Changed += Look;
        if (Settings.Quiet == NowSettings.Song)
        {
            _media = services.GetRequiredService<NowPlayingService>();
            _media.Changed += Redraw;
            _ = _media.EnsureStartedAsync();
        }
        _hold = new Timer(_ => SendAway());
        RedrawEvery(TimeSpan.FromSeconds(2));
        Look();
        if (HasOtter)
            otters.MoveIn(Control, Redraw);
        return Task.CompletedTask;
    }

    public override Task OnDisappearAsync()
    {
        together.Changed -= Look;
        timers.Changed -= Look;
        if (_media is not null)
            _media.Changed -= Redraw;
        _hold?.Dispose();
        otters.MoveOut(Control);
        return Task.CompletedTask;
    }

    private void Look()
    {
        TellOtters(Calls());
        Redraw();
    }

    private IReadOnlyList<NowCall> Calls()
    {
        var calls = board.Calls(Settings.Order);
        lock (_gate)
        {
            if (calls.FirstOrDefault()?.Reason != _shown?.Reason)
                (_before, _changedAt) = (_shown, Environment.TickCount64);
            _shown = calls.FirstOrDefault();
        }
        return calls;
    }

    private void TellOtters(IReadOnlyList<NowCall> calls)
    {
        if (HasOtter && otters.LivesOn(Control))
            otters.Update(DayOf(together.Day, board.Now) with { Calling = calls.Count > 0, HomeTime = calls.Count > 0 && calls[0].Reason == "ride", Rain = rain.RainsWhenLeaving(board.Now) });
    }

    /// <summary>He sleeps before and after work, and has a cup while you have a break.</summary>
    private OtterDay DayOf(WorkdayStatus? day, DateTimeOffset now)
    {
        _over = day?.Status != WorkdayStatus.Over ? null : day.InReward ? now : _over ?? now; // the goodbye comes after the reward
        var late = day?.DayEnds is { } end ? end - now < TimeSpan.FromMinutes(70) : now.Hour >= 17;
        var mood = day?.Status switch
        {
            null => now.Hour is >= 22 or < 6 ? OtterMood.Asleep : OtterMood.Awake,
            WorkdayStatus.OnBreak => OtterMood.Drinking,
            WorkdayStatus.Over => now - _over < TimeSpan.FromSeconds(20) ? OtterMood.Waving : OtterMood.Asleep,
            WorkdayStatus.NotIn => OtterMood.Asleep,
            _ => OtterMood.Awake,
        };
        return new OtterDay(mood, Late: late,
            Off: day?.DayOff switch { "vacation" => DayOff.Vacation, "sick" => DayOff.Sick, "rest" => DayOff.Rest, _ => null },
            Win: day?.Cheer switch { "goal" => SmallWin.Goal, "plus" => SmallWin.BackInPlus, _ => null }, Calm: day?.Calm == true);
    }

    // ---- pressing ----

    private NowCall? _aimed;

    public override Task OnKeyDownAsync()
    {
        lock (_gate)
        {
            (_down, _sentAway) = (true, false);
            _aimed = Environment.TickCount64 - _changedAt < AimMs ? _before : _shown;
        }
        _hold?.Change(profiles.Current.Presses?.LongHold ?? new PressSettings().LongHold, Timeout.Infinite);
        return Task.CompletedTask;
    }

    public override async Task OnKeyUpAsync()
    {
        _hold?.Change(Timeout.Infinite, Timeout.Infinite);
        NowCall? call;
        lock (_gate)
        {
            if (!_down)
                return;
            _down = false;
            if (_sentAway)
                return;
            call = _aimed ?? (_hold is null ? Calls().FirstOrDefault() : null); // pressed from elsewhere, without a key that showed it
        }
        if (call is null)
        {
            otters.React(together.Day?.DayOff == "sick" ? "blink2" : "giggle");
            return;
        }
        await call.Act(new NowPress(Deck, Control, Settings.LockPc));
        otters.React(call.Move);
        Look();
    }

    /// <summary>Held long enough: not now.</summary>
    private void SendAway()
    {
        lock (_gate)
        {
            if (!_down || _aimed is not { } call)
                return;
            _sentAway = true;
            board.SendAway(call.Reason);
        }
        Look();
    }

    // ---- drawing ----

    public override void RenderPlaceholder(KeyCanvas canvas) => DrawQuiet(canvas);

    public override void Render(KeyCanvas canvas)
    {
        var calls = Calls();
        TellOtters(calls);
        if (calls.FirstOrDefault() is not { } call)
        {
            DrawQuiet(canvas);
            return;
        }
        DrawCall(canvas, call, calls, HasOtter ? otters : null, Control);
    }

    internal static void DrawCall(KeyCanvas canvas, NowCall call, IReadOnlyList<NowCall> calls, OtterLife? otters, Dockhand.Device.Control key)
    {
        // Dark and tinted, so that the color says from afar what it is about.
        var face = KeyCanvas.Mix(new SKColor(0x10, 0x14, 0x1D), call.Color, 0.22f);
        canvas.Canvas.Clear(face);
        canvas.StandOn(face);
        otters?.DrawCalling(canvas, key);
        canvas.RoundRectOutline(3, 3, 138, 138, 15, 6, call.Color);
        canvas.Text(canvas.Fit(call.Label, 122, 20, FontWeight.SemiBold), KeyCanvas.Center, 32, 20, Theme.Text, FontWeight.SemiBold);
        canvas.Text(call.Value, KeyCanvas.Center, otters is not null ? 70 : 90, canvas.FitSize(call.Value, 122, 38, 22, FontWeight.Bold), call.Color, FontWeight.Bold);
        for (var i = 1; i < calls.Count; i++)
            canvas.Circle(KeyCanvas.Center + (i - calls.Count / 2f) * 13, 130, 4, calls[i].Color);
    }

    private void DrawQuiet(KeyCanvas canvas)
    {
        switch (Settings.Quiet)
        {
            case NowSettings.Song when _media?.Tracks.FirstOrDefault(t => t.Playing) is { } track:
                canvas.Surface(Theme.Accent);
                if (track.Cover is { } cover)
                    canvas.Photo(cover, 0.55f);
                canvas.TextBlock(track.Title, 62, 21, Theme.Text, 2, 24, FontWeight.Bold);
                canvas.Text(canvas.Fit(track.Artist, 124, 16), KeyCanvas.Center, 122, 16, Theme.Text);
                break;
            case NowSettings.Song or NowSettings.Clock:
                new ClockAction().Render(canvas);
                break;
            default:
                otters.DrawHome(canvas, Control);
                break;
        }
    }
}
