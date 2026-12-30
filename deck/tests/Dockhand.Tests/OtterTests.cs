#pragma warning disable CS0618 // Bitmap.Save(string): the simple overload is enough for test screenshots
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Dockhand.Actions;
using Dockhand.Actions.Departures;
using Dockhand.Actions.Now;
using Dockhand.Core;
using Dockhand.Core.Companion;
using Dockhand.Core.Configuration;
using Dockhand.Core.Connect;
using Dockhand.Core.Rendering;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Dockhand.Editor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>The otters on the deck, the connection to Feierabend, and what the "right now" and "way home" keys say.</summary>
public sealed class OtterTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-heli-").FullName;
    private readonly ConnectHub _hub;
    private readonly DeckPaths _paths;
    private Together _together;

    private sealed class Yes : IConnectApproval
    {
        public Task<bool> AskAsync(ConnectApprovalRequest request, CancellationToken ct) => Task.FromResult(true);
    }

    public OtterTests()
    {
        _paths = new DeckPaths(Path.Combine(_dir, "profile.json"), Path.Combine(_dir, "data"));
        _hub = new ConnectHub(_paths, new Yes(), NullLogger<ConnectHub>.Instance);
        _together = new Together(_hub, _paths);
    }

    public void Dispose() => TempFolder.Delete(_dir);

    private async Task<Func<List<JsonObject>>> FeierabendStarts()
    {
        await _hub.RegisterAsync(new RegisterRequest { App = Together.Partner, Name = "Feierabend" }, null, default);
        var events = _hub.Subscribe(Together.Partner, out _);
        return () =>
        {
            var got = new List<JsonObject>();
            while (events.TryRead(out var text))
            {
                if (JsonNode.Parse(text) is JsonObject o && (string?)o["event"] == "together")
                    got.Add(o);
            }
            return got;
        };
    }

    private static readonly DateTimeOffset Noon = new(2026, 12, 28, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly WorkdayStatus AtWork = new() { Status = WorkdayStatus.Working, DayEnds = Noon.AddHours(4) };

    // ---- the connection ----

    [Fact]
    public async Task The_switches_are_kept_once_and_sent_to_the_other_app()
    {
        Assert.False(_together.IsOnline);
        var events = await FeierabendStarts();
        var hello = Assert.Single(events());
        Assert.True((bool)hello["links"]!["end"]!);
        Assert.False((bool)hello["met"]!);
        Assert.Null(hello["ride"]);

        _together.Offer(new RideHome("S31", Noon, Noon.AddMinutes(8)));
        Assert.Equal("S31", (string?)events().Single()["ride"]!["line"]);
        _together.Offer(new RideHome("S31", Noon, Noon.AddMinutes(8)));
        Assert.Empty(events()); // no news

        Assert.True(_together.Switch("ride", false));
        Assert.Null(events().Single()["ride"]);
        Assert.False(_together.Switch("tea", true));

        _together = new Together(_hub, _paths);
        Assert.Equal(new TogetherLinks(Ride: false), _together.Links);
    }

    [Fact]
    public async Task What_it_says_counts_only_while_it_runs_and_is_shared()
    {
        _together.Update(AtWork);
        Assert.Null(_together.Day);
        await FeierabendStarts();
        Assert.Equal(AtWork.DayEnds, _together.DayEnds);
        _together.Switch("end", false);
        Assert.Null(_together.DayEnds);
        Assert.NotNull(_together.Day);
    }

    [Fact]
    public void Reads_a_win_the_reward_and_a_day_off()
    {
        // As Feierabend sends it (its test Tells_Dockhand_about_a_win_and_the_reward).
        var day = System.Text.Json.JsonSerializer.Deserialize<WorkdayStatus>("""{"status":"notIn","front":true,"heliLeft":false,"met":true,"inReward":true,"invites":true,"dockmarLeft":true,"dayOff":"sick","cheer":"plus","calm":true}""", ConnectJson.Options)!;
        Assert.Equal((true, true, true, true, "sick", "plus", true), (day.Front, day.InReward, day.Invites, day.DockmarLeft, day.DayOff, day.Cheer, day.Calm));
        Assert.Equal(new WorkdayStatus(), System.Text.Json.JsonSerializer.Deserialize<WorkdayStatus>("{}", ConnectJson.Options));
    }

    // ---- the otters ----

    private sealed class Stage(Together? together)
    {
        public long Now = 1_000_000;
        public int Drawn, Behind;
        public OtterLife Life = null!;

        public Stage Start()
        {
            Life = new OtterLife(together, () => Now, () => Noon.DateTime, runs: false) { Redraw = keys => Behind += keys.Count };
            Life.MoveIn(Control.Key(0), () => Drawn++);
            return this;
        }

        public void Run(double seconds, Func<bool>? until = null)
        {
            for (var end = Now + seconds * 1000; Now < end && until?.Invoke() != true; Now += OtterLife.TickMs)
                Life.Tick();
        }
    }

    [Fact]
    public void He_is_never_still_for_long_and_draws_little()
    {
        var stage = new Stage(null).Start();
        var most = 0;
        for (var i = 0; i < 30; i++)
        {
            var before = stage.Drawn;
            stage.Run(5);
            Assert.True(stage.Drawn > before, $"nothing moved for 5 s after {i * 5} s");
            most = Math.Max(most, stage.Drawn - before);
        }
        Assert.InRange(stage.Drawn / 150.0, 0.5, 2.5);
        Assert.InRange(most, 1, 25);

        stage.Life.Update(new OtterDay(OtterMood.Asleep));
        stage.Run(1);
        var asleep = stage.Drawn;
        stage.Run(60);
        Assert.InRange(stage.Drawn - asleep, 1, 80);

        // Nobody can see him.
        stage.Life.CanBeSeen = () => false;
        var hidden = stage.Drawn;
        stage.Run(60);
        Assert.Equal(hidden, stage.Drawn);
    }

    [Fact]
    public void He_takes_a_walk_behind_the_other_keys_and_comes_back()
    {
        var stage = new Stage(null).Start();
        stage.Run(200, () => stage.Life.IsWalking);
        Assert.True(stage.Life.IsWalking);
        stage.Run(2);
        Assert.True(stage.Behind > 0);
        stage.Run(30, () => !stage.Life.IsWalking);
        stage.Run(1);
        stage.Run(30, () => !stage.Life.IsWalking);
        var after = stage.Behind;
        stage.Run(10);
        Assert.Equal(after, stage.Behind);
    }

    [Fact]
    public async Task Calmilla_joins_him_while_Pensum_is_in_focus_mode()
    {
        var focus = new FocusTogether(_hub);
        var changes = 0;
        focus.Changed += () => changes++;
        var now = 1_000_000L;
        var life = new OtterLife(null, () => now, () => Noon.DateTime, runs: false, focus) { Redraw = _ => { } };
        life.MoveIn(Control.Key(0), () => { });
        void Run(double seconds)
        {
            for (var end = now + seconds * 1000; now < end; now += OtterLife.TickMs)
                life.Tick();
        }
        byte[] Picture() => KeyRenderer.RenderPreviewPng(c => life.DrawHome(c, Control.Key(0)));

        focus.Update(new(On: true, Visits: true, Quiet: true));
        Assert.False(focus.Visiting); // Pensum isn't listening
        await _hub.RegisterAsync(new RegisterRequest { App = FocusTogether.Partner, Name = "Pensum" }, null, default);
        _hub.Subscribe(FocusTogether.Partner, out var stop);
        Assert.True(focus.Visiting);
        Assert.True(focus.Quiet);
        var alone = Picture();
        Run(20);
        Assert.True(life.HasGuest);
        var together = Picture();
        Assert.NotEqual(alone, together);
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
            File.WriteAllBytes(Path.Combine(output, "key-calmilla.png"), together);

        focus.Update(new(On: true, Visits: false, Quiet: true));
        Run(20);
        Assert.False(life.HasGuest);

        focus.Update(new(On: true, Visits: true, Quiet: true));
        Run(20);
        var before = changes;
        stop(); // Pensum was closed
        Assert.False(focus.Quiet);
        Assert.True(changes > before);
        Run(20);
        Assert.False(life.HasGuest);
    }

    [Fact]
    public async Task Dockmar_goes_to_Feierabend_when_invited_and_comes_back_when_something_calls()
    {
        await FeierabendStarts();
        var stage = new Stage(_together).Start();
        _together.Update(AtWork with { Front = true });
        stage.Run(10);
        Assert.False(stage.Life.IsAway); // the window alone is no reason
        Assert.Equal((Together.InApp, Together.OnDeck), (_together.Heli, _together.Dockmar));

        _together.Update(AtWork with { Front = true, Invites = true });
        stage.Run(10, () => stage.Life.IsAway);
        Assert.Equal((Together.InApp, Together.InApp), (_together.Heli, _together.Dockmar));

        stage.Life.Update(new OtterDay(Calling: true));
        stage.Run(1);
        Assert.Equal(Together.OnDeck, _together.Dockmar);
        Assert.True(stage.Life.IsAway); // he is still walking out over there
        _together.Update(AtWork with { Front = true, DockmarLeft = true });
        stage.Run(0.3);
        Assert.False(stage.Life.IsAway);
        stage.Run(10, () => !stage.Life.IsWalking);

        // With the switch off, both stay at home.
        _together.Switch("heli", false);
        _together.Update(AtWork with { Front = true, Invites = true });
        stage.Life.Update(new OtterDay());
        stage.Run(10);
        Assert.False(stage.Life.IsAway);
    }

    [Fact]
    public async Task Helpmut_comes_when_it_is_time_to_go_home_and_leaves_again()
    {
        await FeierabendStarts();
        var stage = new Stage(_together).Start();
        _together.Update(AtWork);
        stage.Life.Update(new OtterDay(Calling: true));
        stage.Run(5);
        Assert.False(stage.Life.HasGuest); // a timer is nothing for him

        stage.Life.Update(new OtterDay(Calling: true, HomeTime: true));
        stage.Run(1);
        Assert.Equal(Together.OnDeck, _together.Heli);
        Assert.False(stage.Life.HasGuest); // he is still walking out over there
        _together.Update(AtWork with { HeliLeft = true });
        stage.Run(6);
        Assert.True(stage.Life.HasGuest);
        Shoot(stage, "both");
        Shoot(stage, "home-time", new NowCall("ride", "S1 16:52", "8 min", KeyCanvas.Color("#ff7a59"), _ => Task.CompletedTask));

        stage.Life.Update(new OtterDay(OtterMood.Waving));
        stage.Run(1);
        Shoot(stage, "goodbye");
        var before = stage.Drawn;
        stage.Run(10);
        Assert.InRange(stage.Drawn - before, 5, 40);

        // Feierabend's window is in use: he is needed there.
        _together.Update(AtWork with { Front = true, HeliLeft = true });
        stage.Run(8);
        Assert.False(stage.Life.HasGuest);
        Assert.Equal(Together.InApp, _together.Heli);
    }

    [Fact]
    public async Task Dockmar_joins_the_reward_even_when_something_calls_and_comes_back()
    {
        await FeierabendStarts();
        var stage = new Stage(_together).Start();
        stage.Life.Update(new OtterDay(Calling: true));
        _together.Update(new WorkdayStatus { Status = WorkdayStatus.Over, Front = true, InReward = true, Invites = true });
        stage.Run(2);
        Assert.True(stage.Life.IsAway);
        Assert.Equal(Together.InApp, _together.Dockmar);
        _together.Update(new WorkdayStatus { Status = WorkdayStatus.Over, DockmarLeft = true });
        stage.Run(1);
        Assert.False(stage.Life.IsAway);
        Assert.Equal(Together.OnDeck, _together.Dockmar);
    }

    [Fact]
    public void He_cheers_once_for_a_win_and_dresses_for_a_day_off()
    {
        var stage = new Stage(null).Start();
        stage.Run(1);
        Shoot(stage, "home");
        stage.Life.Update(new OtterDay(Win: SmallWin.Goal));
        var before = stage.Drawn;
        stage.Run(0.8);
        Assert.InRange(stage.Drawn - before, 5, 8);
        Shoot(stage, "goal");
        stage.Run(3);
        stage.Life.Update(new OtterDay(Win: SmallWin.Goal)); // still told, but over
        before = stage.Drawn;
        stage.Run(5);
        Assert.InRange(stage.Drawn - before, 1, 25);
        stage.Life.Update(new OtterDay());
        stage.Life.Update(new OtterDay(Win: SmallWin.BackInPlus));
        stage.Run(1);
        Shoot(stage, "plus");
        stage.Run(4);

        foreach (var off in Enum.GetValues<DayOff>())
        {
            stage.Life.Update(new OtterDay(OtterMood.Asleep, Off: off));
            before = stage.Drawn;
            stage.Run(10);
            Assert.InRange(stage.Drawn - before, 1, 25); // about two pictures a second at most
            Shoot(stage, off.ToString().ToLowerInvariant());
        }
    }

    private static void Shoot(Stage stage, string name, NowCall? call = null)
    {
        using var bitmap = new SKBitmap(240, 240); // as sharp as four of the deck's pixels each
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Scale(240 / KeyCanvas.Size);
            if (call is not null)
                NowAction.DrawCall(new KeyCanvas(canvas), call, [call], stage.Life, Control.Key(0));
            else
                stage.Life.DrawHome(new KeyCanvas(canvas), Control.Key(0));
        }
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        using var file = File.Create(Path.Combine(folder, $"heli-key-{name}.png"));
        bitmap.Encode(file, SKEncodedImageFormat.Png, 100);
    }

    [Fact]
    public void Every_pose_has_a_picture()
    {
        foreach (var move in new[] { "look", "up", "blink2", "tail", "ear", "scratch", "yawn", "giggle", "nod", "sip", "left", "right", "down", "above", "hello" })
        {
            Assert.NotNull(Moves.During(move, 0));
            for (var ms = 0; Moves.During(move, ms) is { } pose; ms += 60)
            {
                Assert.True(Otter.Dockmar.Picture(pose, out _).Pixels.Count(p => p != 0) > 500, pose);
                Assert.True(ms < 10_000, move);
            }
        }
        for (var ms = 0L; ms < 120_000; ms += 120)
        {
            foreach (var pose in new[] { Moves.Idle(ms), Moves.Idle(ms, late: true), Moves.Asleep(ms), Moves.Drinking(ms) })
                Assert.NotNull(Otter.Dockmar.Picture(pose, out _));
        }
    }

    // ---- what the keys say ----

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = Noon;
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private sealed class Says(string id, bool on = true) : INowReason
    {
        public string Id => id;
        public NowCall? Check(DateTimeOffset now) => on ? new NowCall(id, id, id, SKColors.Red, _ => Task.CompletedTask) : null;
    }

    [Fact]
    public void Reasons_come_in_your_order_and_can_be_sent_away()
    {
        var clock = new Clock();
        var board = new NowBoard([new Says("rain"), new Says("ride"), new Says("water"), new Says("in", on: false)], clock);
        string[] Ids(params string[] order) => [.. board.Calls(order).Select(c => c.Reason)];
        Assert.Equal(["ride", "rain", "water"], Ids("ride", "in", "rain")); // one that isn't listed comes last
        Assert.Equal(["water", "ride"], Ids("water", "-rain", "ride"));
        board.SendAway("ride");
        Assert.Equal(["rain", "water"], Ids("ride", "rain", "water"));
        clock.Now += NowBoard.Pause;
        Assert.Equal(["ride", "rain", "water"], Ids("ride", "rain", "water"));
    }

    private static readonly Stop Work = new("a", "Work", 0, 0);

    private static Departure At(int minutes, bool cancelled = false) =>
        new($"t{minutes}", "S31", Vehicle.Train, Work, "Home", Noon.AddMinutes(minutes), Noon.AddMinutes(minutes), Noon.AddMinutes(minutes + 30), Cancelled: cancelled);

    [Fact]
    public void The_right_now_key_waits_for_no_service() =>
        // It would show its waiting picture until one that starts on demand runs, which may be never.
        Assert.DoesNotContain(typeof(NowAction).GetConstructors().Single().GetParameters(), p => p.ParameterType.IsAssignableTo(typeof(Core.Services.DeckService)));

    [Fact]
    public void The_way_home_is_the_first_ride_after_work()
    {
        var route = new RouteSettings { From = Work, FromWalk = 5, To = new Stop("b", "Home", 0, 0) };
        var board = new DepartureBoard([At(20), At(50), At(80, cancelled: true), At(110)]);
        var free = WayHome.Pick(route, board, Noon, end: null);
        Assert.Equal((Noon.AddMinutes(20), (TimeSpan?)null), (free[0].Departure.Leaves, free[0].Spare));

        var rides = WayHome.Pick(route, board, Noon, Noon.AddMinutes(45)); // exactly in time for the second
        Assert.Equal([Noon.AddMinutes(50), Noon.AddMinutes(110)], rides.Select(r => r.Departure.Leaves));
        Assert.Equal((Noon.AddMinutes(45), TimeSpan.Zero), (rides[0].Leave, rides[0].Spare));
        Assert.Equal(Noon.AddMinutes(110), WayHome.Pick(route, board, Noon, Noon.AddMinutes(46))[0].Departure.Leaves);
    }

    // ---- the whole key ----

    private async Task WithDeck(string profile, Func<IHost, DeckRuntime, Task> test)
    {
        File.WriteAllText(_paths.ProfilePath, profile);
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<IConnectApproval>(new Yes());
        builder.Services.AddDeckRuntime(_paths, new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!));
        builder.Services.AddBuiltInActions();
        using var host = builder.Build();
        await host.StartAsync();
        var runtime = host.Services.GetRequiredService<DeckRuntime>();
        await Wait.Until(() => runtime.Model is not null);
        await test(host, runtime);
        await host.StopAsync();
    }

    [Fact]
    public Task A_finished_countdown_calls_and_a_press_stops_it() => WithDeck("""
        { "startPage": "main", "pages": { "main": { "keys": [ { "action": "deck.now", "settings": { "order": ["timer", "-water"] } },
            { "action": "info.timer", "settings": { "mode": "countdown", "minutes": 0, "seconds": 1, "label": "Tea", "sound": false } } ] } } }
        """, async (host, runtime) =>
    {
        var board = host.Services.GetRequiredService<NowBoard>();
        IReadOnlyList<NowCall> Calls() => board.Calls(["timer", "-water"]);
        Assert.Empty(Calls());
        async Task Tap(int key, int hold = 0)
        {
            runtime.Simulate(new InputEvent(Control.Key(key), InputKind.Down));
            await Task.Delay(hold);
            runtime.Simulate(new InputEvent(Control.Key(key), InputKind.Up));
        }
        await Tap(1);
        await Wait.Until(() => Calls().Count == 1);
        Assert.Equal("Tea", Calls()[0].Label);
        await Task.Delay(700); // a press right after it changed is meant for what was there before
        await Tap(0);
        await Wait.Until(() => Calls().Count == 0, because: "the press stops the timer");

        await Tap(1);
        await Wait.Until(() => Calls().Count == 1);
        await Task.Delay(700);
        await Tap(0, hold: 900);
        await Wait.Until(() => Calls().Count == 0, because: "a long press sends it away");
        Assert.NotNull(host.Services.GetRequiredService<FinishedTimers>().First);
    });

    /// <summary>Pictures of the key, for looking at.</summary>
    [Fact]
    public void What_the_key_looks_like()
    {
        var life = new OtterLife(null, () => 1_000_000, () => Noon.DateTime, runs: false);
        life.MoveIn(Control.Key(0), () => { });
        var pictures = new Dictionary<string, byte[]>();
        void Take(string name, OtterDay day)
        {
            life.Update(day);
            pictures[name] = KeyRenderer.RenderPreviewPng(c => life.DrawHome(c, Control.Key(0)));
        }
        Take("awake", new OtterDay());
        Take("asleep", new OtterDay(OtterMood.Asleep));
        Take("coffee", new OtterDay(OtterMood.Drinking));
        Take("waving", new OtterDay(OtterMood.Waving));
        Take("rain", new OtterDay(Rain: true));
        Assert.Equal(pictures.Count, pictures.Values.Select(Convert.ToBase64String).Distinct().Count());
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
        {
            foreach (var (name, png) in pictures)
                File.WriteAllBytes(Path.Combine(output, $"key-heli-{name}.png"), png);
        }
    }

    [Theory]
    [InlineData("ride", "S1 16:42", "8 min", "#ff7a59")]
    [InlineData("timer", "Tea", "0:00", "#f59e0b")]
    [InlineData("in", "Clock in?", "08:31", "#4cc587")]
    [InlineData("break", "Time for a", "Break", "#ffc83d")]
    [InlineData("rain", "Rain at", "16:00", "#5bb8f5")]
    [InlineData("water", "Drink", "250 ml", "#35d0dc")]
    public async Task What_a_call_looks_like(string id, string label, string value, string color)
    {
        var call = new NowCall(id, label, value, KeyCanvas.Color(color), _ => Task.CompletedTask);
        byte[]? before = null, picture = null;
        await WithDeck("""{ "startPage": "main", "pages": { "main": { "keys": [ { "action": "deck.now", "settings": { "order": ["-water"] } } ] } } }""", async (host, runtime) =>
        {
            var life = host.Services.GetRequiredService<OtterLife>();
            await Wait.Until(() => life.LivesOn(Control.Key(0)));
            before = KeyRenderer.RenderPreviewPng(c => life.DrawHome(c, Control.Key(0)));
            life.Update(new OtterDay(Calling: true)); // right before the picture: the key itself knows of no call
            picture = KeyRenderer.RenderPreviewPng(c => NowAction.DrawCall(c, call, [call], life, Control.Key(0)));
        });
        Assert.NotEqual(before, picture);
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
            File.WriteAllBytes(Path.Combine(output, $"key-call-{id}.png"), picture!);
    }
}

/// <summary>The settings of the "right now" key and the card "Together with Feierabend".</summary>
public sealed class OtterEditorTests : EditorWindowTests
{
    private static async Task Shot(Driver d, Window window, string name)
    {
        await d.Settle();
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is not { Length: > 0 } output)
            return;
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.CaptureRenderedFrame()!.Save(Path.Combine(output, name));
    }

    private static T Named<T>(ILogical root, string name) where T : Avalonia.Controls.Control => root.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);

    [Fact]
    public Task What_may_speak_up_is_sorted_and_switched_off_in_its_settings() => WithWindow(
        Session("""{ "pages": { "main": { "keys": [ { "action": "deck.now" } ] } } }"""), async d =>
    {
        d.Session.Select(Control.Key(0));
        await d.Settle();
        d.Shot("now-key-settings.png");
        string[] Saved() => [.. d.Session.SlotOf(Control.Key(0))!.Settings!.Value.GetProperty("order").EnumerateArray().Select(e => e.GetString()!)];
        Assert.False(Named<Button>(d.Window, "Up_ride").IsEnabled);
        await d.Click("Up_timer");
        Assert.Equal(["timer", "ride", "in", "break", "rain", "water"], Saved());
        Named<ToggleSwitch>(d.Window, "Order_rain").IsChecked = false;
        await d.Settle();
        Assert.Equal(["timer", "ride", "in", "break", "-rain", "water"], Saved());
        await d.Click("Down_ride");
        Assert.Equal(["timer", "in", "ride", "break", "-rain", "water"], Saved());
    });

    [Fact]
    public void The_editor_can_draw_every_action()
    {
        using var catalog = new ActionCatalogView();
        foreach (var id in new[] { "deck.now", "info.home" })
            Assert.NotNull(ActivatorUtilities.CreateInstance(catalog.Services, catalog.Registry.All.Single(a => a.Id == id).ActionType));
    }

    [Fact]
    public Task Without_Feierabend_the_switches_are_gray_and_say_what_it_is() => WithWindow(Session("""{ "pages": { "main": { "keys": [] } } }"""), async d =>
    {
        var settings = new SettingsWindow(d.Session);
        settings.Show(d.Window);
        settings.Show(SettingsTab.Apps);
        for (var i = 0; i < 50 && settings.GetLogicalDescendants().OfType<TextBlock>().All(t => t.Name != "TogetherWhy"); i++)
        {
            await Task.Delay(50);
            await d.Settle();
        }
        Assert.Contains("work time tracker", Named<TextBlock>(settings, "TogetherWhy").Text);
        foreach (var link in new[] { "end", "ride", "heli" })
            Assert.False(Named<ToggleSwitch>(settings, "Link_" + link).IsEnabled);
        Named<ToggleSwitch>(settings, "Link_heli").BringIntoView();
        await Shot(d, settings, "together-gray.png");
        settings.Close();
    });
}
