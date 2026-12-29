using Dockhand.Actions;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Core.Rings;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Dockhand.Tests;

/// <summary>The ring at the mouse pointer: what opens it, what the pointer chooses and what runs.</summary>
public sealed class RingTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-ring-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    // ---- inputs ----

    [Theory]
    [InlineData("ctrl+alt+space", "Ctrl+Alt+space", "Ctrl + Alt + space")]
    [InlineData("MiddleClick", "MiddleClick", "Middle mouse button")]
    [InlineData("Shift+Ctrl+rightclick", "Ctrl+Shift+RightClick", "Ctrl + Shift + Right mouse button")]
    [InlineData("F9", "F9", "F9")]
    [InlineData("Ctrl+k", "Ctrl+K", "Ctrl + K")]
    public void An_input_reads_and_writes(string text, string written, string shown)
    {
        Assert.True(RingInput.TryParse(text, out var input));
        Assert.Equal(written, input.Value.ToString());
        Assert.Equal(shown, input.Value.Describe());
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Foo+A")]
    [InlineData(null)]
    public void What_is_no_input_is_refused(string? text) => Assert.False(RingInput.TryParse(text, out _));

    [Fact]
    public void The_left_button_needs_a_modifier()
    {
        Assert.True(RingInput.TryParse("LeftClick", out var alone));
        Assert.False(alone.Value.IsAllowed);
        Assert.True(RingInput.TryParse("Alt+LeftClick", out var with));
        Assert.True(with.Value.IsAllowed);
    }

    // ---- hold, press, double ----

    private static readonly RingInput Middle = new(RingModifiers.None, RingButton.Middle, null);
    private static readonly RingInput Keys = new(RingModifiers.Ctrl, null, "Space");
    private static RingStep[] Steps(IReadOnlyList<(RingStep Step, RingInput Input)> steps) => [.. steps.Select(s => s.Step)];

    [Fact]
    public void Holding_a_button_opens_and_letting_go_chooses()
    {
        var presses = new RingPresses();
        Assert.Empty(presses.Down(Middle, [MenuTrigger.Hold], 0, 0, 1000));
        Assert.Empty(presses.Tick(1100));
        Assert.Equal([RingStep.OpenHeld], Steps(presses.Tick(presses.DueAt!.Value)));
        Assert.Null(presses.DueAt);
        Assert.Equal([RingStep.Release], Steps(presses.Up(RingButton.Middle, 1500, out var mine)));
        Assert.True(mine);
    }

    [Fact]
    public void Moving_a_held_button_opens_at_once()
    {
        var presses = new RingPresses();
        presses.Down(Middle, [MenuTrigger.Hold], 100, 100, 0);
        Assert.Empty(presses.Move(105, 100)); // a shaky click
        Assert.Equal([RingStep.OpenHeld], Steps(presses.Move(112, 100)));
        Assert.Empty(presses.Move(140, 100));
    }

    [Fact]
    public void A_quick_click_of_a_hold_button_still_reaches_the_program()
    {
        var presses = new RingPresses();
        presses.Down(Middle, [MenuTrigger.Hold], 0, 0, 0);
        Assert.Equal([(RingStep.PassClick, Middle)], presses.Up(RingButton.Middle, 90, out var mine));
        Assert.True(mine); // the click is sent again as a whole, so this release must not arrive too
    }

    [Fact]
    public void A_click_opens_in_place_of_the_normal_click()
    {
        var presses = new RingPresses();
        Assert.Empty(presses.Down(Middle, [MenuTrigger.Press], 0, 0, 0));
        Assert.Null(presses.DueAt);
        Assert.Equal([RingStep.OpenStaying], Steps(presses.Up(RingButton.Middle, 400, out _)));
    }

    [Fact]
    public void Two_clicks_open_and_one_still_works_as_usual()
    {
        var presses = new RingPresses();
        presses.Down(Middle, [MenuTrigger.Double], 0, 0, 0);
        Assert.Empty(presses.Up(RingButton.Middle, 80, out _));
        Assert.Equal([RingStep.OpenStaying], Steps(presses.Down(Middle, [MenuTrigger.Double], 0, 0, 200)));
        Assert.Empty(presses.Up(RingButton.Middle, 260, out var mine));
        Assert.True(mine);
        Assert.Null(presses.DueAt);

        presses.Down(Middle, [MenuTrigger.Double], 0, 0, 1000);
        presses.Up(RingButton.Middle, 1080, out _);
        Assert.Empty(presses.Tick(1200));
        Assert.Equal([RingStep.PassClick], Steps(presses.Tick(1380)));
    }

    [Fact]
    public void A_drag_with_a_button_that_only_opens_by_clicks_goes_to_the_program()
    {
        var presses = new RingPresses();
        presses.Down(Middle, [MenuTrigger.Double], 0, 0, 0);
        Assert.Equal([RingStep.PassDown], Steps(presses.Move(20, 0)));
        Assert.Empty(presses.Up(RingButton.Middle, 500, out var mine));
        Assert.False(mine); // the program got the press, so it needs the release
        Assert.Null(presses.DueAt);
    }

    [Fact]
    public void Another_input_settles_a_click_that_waited_for_its_second()
    {
        var presses = new RingPresses();
        presses.Down(Middle, [MenuTrigger.Double], 0, 0, 0);
        presses.Up(RingButton.Middle, 50, out _);
        Assert.Equal([(RingStep.PassClick, Middle), (RingStep.OpenHeld, Keys)], presses.Down(Keys, [MenuTrigger.Hold], 0, 0, 100));
    }

    [Fact]
    public void A_shortcut_can_hold_press_and_double()
    {
        var presses = new RingPresses();
        Assert.Equal([RingStep.OpenHeld], Steps(presses.Down(Keys, [MenuTrigger.Hold], 0, 0, 0))); // nothing to wait for
        Assert.Equal([RingStep.Release], Steps(presses.Up(null, 500, out _)));

        // Hold and press together: a short press opens it to stay.
        Assert.Empty(presses.Down(Keys, [MenuTrigger.Hold, MenuTrigger.Press], 0, 0, 1000));
        Assert.Equal([RingStep.OpenStaying], Steps(presses.Up(null, 1080, out _)));

        // One press of a shortcut that only opens by two does nothing, and there is no click to pass on.
        presses.Down(Keys, [MenuTrigger.Double], 0, 0, 2000);
        presses.Up(null, 2050, out _);
        Assert.Empty(presses.Tick(2400));
    }

    // ---- choosing ----

    private static (int Slice, int Entry) Go(RingChoice ring, params (float Radius, float Angle)[] path)
    {
        foreach (var (radius, angle) in path)
        {
            var at = RingShape.At(radius, angle);
            ring.Point(at.X, at.Y);
        }
        return (ring.Slice, ring.Entry);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(8)]
    public void The_pointer_chooses_the_slice_in_its_direction(int count)
    {
        var ring = new RingChoice(new int[count]);
        for (var i = 0; i < count; i++)
        {
            Assert.Equal((i, -1), Go(ring, (80, i * 360f / count)));
            Assert.Equal((i, -1), Go(ring, (400, i * 360f / count + 150f / count))); // a fast move ends up far outside
        }
        Assert.Equal((-1, -1), Go(ring, (20, 90)));
        Assert.False(ring.IsComplete);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    public void Every_entry_of_a_fan_can_be_reached_in_a_straight_line(int slice)
    {
        const int entries = 4;
        var fans = new int[8];
        fans[slice] = entries;
        for (var entry = 0; entry < entries; entry++)
        {
            var ring = new RingChoice(fans);
            var from = RingShape.At(70, RingShape.Middle(slice, 8));
            var to = RingShape.At(155, RingShape.FanMiddle(slice, 8, entry, entries));
            for (var t = 0f; t <= 1.001f; t += 0.05f)
                ring.Point(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);
            Assert.Equal((slice, entry), (ring.Slice, ring.Entry));
            Assert.True(ring.IsComplete);
        }
    }

    [Fact]
    public void A_fan_closes_for_a_pointer_that_rests_on_the_next_slice_or_comes_back()
    {
        var ring = new RingChoice([4, 0, 0, 0, 0, 0, 0, 0]);
        Assert.Equal((0, -1), Go(ring, (70, 0), (100, 40)));
        Assert.False(ring.IsComplete);
        var at = RingShape.At(100, 40);
        ring.Point(at.X, at.Y, still: true);
        Assert.Equal((1, -1), (ring.Slice, ring.Entry));

        ring = new RingChoice([4, 0, 0, 0, 0, 0, 0, 0]);
        Assert.Equal((0, 3), Go(ring, (70, 0), (150, 40)));
        Assert.Equal((1, -1), Go(ring, (110, 40)));
    }

    [Fact]
    public void Fan_entries_read_from_left_to_right_and_turn_in_their_order()
    {
        foreach (var slice in new[] { 0, 4 })
        {
            var xs = Enumerable.Range(0, 4).Select(e => RingShape.At(150, RingShape.FanMiddle(slice, 8, e, 4)).X).ToList();
            Assert.Equal(xs.Order(), xs);
        }
        var ring = new RingChoice([0, 0, 3, 0]);
        ring.Turn(1);
        Assert.Equal(0, ring.Slice);
        ring.Turn(2);
        Assert.Equal(2, ring.Slice);
        Assert.True(ring.EnterFan());
        ring.Turn(1);
        Assert.Equal((2, 1), (ring.Slice, ring.Entry));
        ring.Turn(-2);
        Assert.Equal((2, 2), (ring.Slice, ring.Entry));
        Assert.False(ring.EnterFan());
        ring = new RingChoice([0, 0, 3, 0]);
        ring.Turn(-1);
        Assert.Equal(3, ring.Slice);
    }

    [Fact]
    public void It_opens_inside_the_monitor()
    {
        var area = new RingArea(-1920, 0, 0, 1080, 1.5f);
        var corner = ActionRing.PlaceIn(area, (-1919, 1079), 1);
        Assert.Equal((-1920 + 282, 1080 - 282, 1.5f), (corner.X, corner.Y, corner.Scale));
        Assert.Equal((-900, 500), (ActionRing.PlaceIn(area, (-900, 500), 1).X, ActionRing.PlaceIn(area, (-900, 500), 1).Y));
        Assert.Equal(300, ActionRing.PlaceIn(new RingArea(0, 0, 600, 600, 2), (10, 10), 1.2f).X); // larger than the screen: in its middle
    }

    // ---- profile ----

    [Fact]
    public void Every_profile_has_the_ready_made_rings()
    {
        var profile = ProfileJson.Parse("{}");
        Assert.Equal(["Everywhere", "Code", "Browser", "Music"], profile.Menus.Where(m => m.Value.Look == DeckMenu.Ring).Select(m => m.Key));
        Assert.Equal([("MiddleClick", "hold"), ("Ctrl+Alt+Space", "press")], profile.FindMenu("Everywhere")!.OpenWith!.Select(t => (t.Input, t.How)));
        Assert.All(["Everywhere", "Code", "Browser", "Music"], m => Assert.True(profile.IsReadyMade(m)));

        // Changes stay, what was removed on purpose doesn't come back, and a menu that has the name keeps it.
        var changed = ProfileJson.Parse("""
            { "menus": { "Music": {}, "Editor": { "preset": "code", "look": "list", "apps": ["rider64"], "entries": [ { "title": "Go", "action": "x" } ] },
                         "All": { "preset": "everywhere" } } }
            """);
        Assert.Null(changed.FindMenu("All")!.OpenWith);
        Assert.Null(changed.FindMenu("Everywhere"));
        Assert.Equal("music", changed.FindMenu("Music 2")!.Preset);
        Assert.False(changed.IsReadyMade("Music"));
        Assert.Equal("Editor", changed.InPlaceOf("All", "C:\\bin\\Rider64.exe"));
        Assert.Equal("All", changed.InPlaceOf("All", "Code"));
        Assert.Equal("All", changed.InPlaceOf("All", null));
        Assert.Equal("Music", changed.InPlaceOf("Music", "rider64"));
        var again = ProfileJson.Parse(System.Text.Json.JsonSerializer.Serialize(changed, ProfileJson.Options));
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(changed, ProfileJson.Options), System.Text.Json.JsonSerializer.Serialize(again, ProfileJson.Options));
    }

    [Fact]
    public void The_ready_made_rings_only_use_what_exists()
    {
        using var services = Services();
        var registry = services.GetRequiredService<ActionRegistry>();
        foreach (var entry in ReadyMadeMenus.All().SelectMany(m => m.Menu.AllEntries))
        {
            Assert.True(entry.Icon is null || IconLibrary.Contains(entry.Icon), entry.Icon);
            if (entry.Fan is not null)
                continue;
            Assert.NotNull(registry.Find(entry.Action));
            if (entry.Settings is { } settings && settings.TryGetProperty("keys", out var keys))
                Assert.All(keys.EnumerateArray(), k => Assert.NotEmpty(Dockhand.Actions.Desktop.WindowsInput.ParseChord(k.GetString()!)));
        }
    }

    [Fact]
    public void What_does_not_fit_on_the_ring_goes_under_more()
    {
        static MenuChoice Make(string name, params MenuChoice[] fan) => new(name, SKColors.Red, () => "") { Fan = fan };
        Assert.Equal(8, ActionRing.Arrange([.. Enumerable.Range(0, 8).Select(i => Make($"{i}"))]).Count);
        var many = ActionRing.Arrange([.. Enumerable.Range(0, 9).Select(i => Make($"{i}")), Make("Fan", Make("a"), Make("b")), .. Enumerable.Range(10, 9).Select(i => Make($"{i}"))]);
        Assert.Equal(8, many.Count);
        Assert.Equal("More", many[7].Name);
        Assert.Equal(["7", "8", "a", "b", "10", "11"], many[7].Fan.Select(c => c.Name));
    }

    private ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDeckRuntime(new DeckPaths(Path.Combine(_dir, "none.json"), Path.Combine(_dir, "data")));
        services.AddBuiltInActions();
        return services.BuildServiceProvider();
    }

    // ---- the whole thing ----

    private sealed class FakeScreen : IRingScreen
    {
        public volatile IOverlayPicture? Picture;
        public bool IsAvailable => true;
        public (int X, int Y) Pointer { get; set; } = (1000, 500);
        public RingArea AreaAt(int x, int y) => new(0, 0, 1920, 1080, 1);
        public string? FrontApp { get; set; }
        public volatile bool Modifiers;
        public bool ModifiersHeld => Modifiers;
        public void Show(IOverlayPicture picture) => Picture = picture;
        public void Hide() => Picture = null;
    }

    private sealed class FakeDisplay : IPopupDisplay
    {
        public bool IsAvailable => true;
        public volatile PopupPicture? Picture;
        public void Show(PopupPicture picture) => Picture = picture;
        public void Hide() => Picture = null;
    }

    public sealed class Ran
    {
        private readonly List<string> _lines = [];
        public void Add(string line) { lock (_lines) _lines.Add(line); }
        public string[] All { get { lock (_lines) return [.. _lines]; } }
    }

    public sealed class NoteSettings { public string What { get; set; } = ""; }

    public sealed class NoteAction(Ran ran) : DeckAction<NoteSettings>
    {
        public override Task OnKeyDownAsync()
        {
            if (Settings.What == "fail")
                ShowAlert();
            ran.Add(Settings.What);
            return Task.CompletedTask;
        }

        public override Task OnTurnAsync(int ticks) { ran.Add("turn"); return Task.CompletedTask; }
    }

    private const string Profile = """
        { "menus": {
            "Own": { "knob": 1, "seconds": 0, "openWith": [ { "input": "F9" } ], "entries": [ { "action": "note", "title": "One", "settings": { "what": "one" } }, { "action": "note", "title": "Two", "settings": { "what": "two" } },
                { "title": "More things", "fan": [ { "action": "note", "title": "Deep", "settings": { "what": "deep" } }, { "action": "note", "title": "Deeper", "settings": { "what": "deeper" } } ] } ] },
            "All": { "preset": "everywhere", "look": "ring", "entries": [
                { "title": "Top", "action": "note", "settings": { "what": "top" } }, { "title": "Right", "menu": "Own" }, { "title": "Gone", "action": "note", "hidden": true },
                { "title": "Bottom", "fan": [ { "title": "Left", "action": "note", "settings": { "what": "left" } }, { "title": "Middle", "action": "note", "settings": { "what": "middle" } } ] },
                { "title": "West", "action": "note", "settings": { "what": "fail" } } ] },
            "Keys": { "show": "keys", "source": "main", "look": "ring", "apps": ["game"] } },
          "pages": { "main": { "keys": [ { "action": "note", "title": "First", "settings": { "what": "key" } }, null, { "menu": "All" }, { "action": "note", "title": "Third", "settings": { "what": "third" } }, { "menu": "Own" } ],
                               "knobs": [ { "action": "note" }, { "menu": "All" }, { "action": "note" } ] } } }
        """;

    private SteeredMenu _menu = null!;

    private bool Open(bool held) => _menu.Open("All", held);

    private async Task WithRing(Func<DeckRuntime, ActionRing, FakeScreen, Ran, FakeDisplay, Task> test)
    {
        var path = Path.Combine(_dir, "profile.json");
        File.WriteAllText(path, Profile);
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        var (screen, display) = (new FakeScreen(), new FakeDisplay());
        builder.Services.AddSingleton<IRingScreen>(screen);
        builder.Services.AddSingleton<IPopupDisplay>(display);
        builder.Services.AddSingleton<Ran>();
        builder.Services.AddDeckRuntime(new DeckPaths(path, Path.Combine(_dir, "data")), new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!));
        builder.Services.AddBuiltInActions();
        builder.Services.AddDeckAction<NoteAction>("note");
        using var host = builder.Build();
        await host.StartAsync();
        var runtime = host.Services.GetRequiredService<DeckRuntime>();
        await Wait.Until(() => runtime.Model is not null);
        _menu = host.Services.GetRequiredService<SteeredMenu>();
        await test(runtime, host.Services.GetRequiredService<ActionRing>(), screen, host.Services.GetRequiredService<Ran>(), display);
        await host.StopAsync();
    }

    [Fact]
    public Task Holding_moving_and_letting_go_runs_the_slice() => WithRing(async (_, ring, screen, ran, _) =>
    {
        Assert.True(Open(held: true));
        Assert.True(ring.IsHeld);
        Assert.Equal("All", ring.Title);
        await Wait.Until(() => screen.Picture is not null);
        ring.Move(1003, 498); // a trembling hand chooses nothing
        Assert.Null(ring.Chosen);
        ring.Move(1000, 420);
        Assert.Equal("Top", ring.Chosen);
        ring.Release();
        Assert.False(ring.IsOpen);
        Assert.Null(screen.Picture);
        await Wait.Until(() => ran.All is ["top"]);

        Open(held: true); // back in the middle: nothing
        ring.Move(1000, 420);
        ring.Move(1000, 495);
        ring.Release();
        Open(held: true); // a slice with a fan alone: nothing
        ring.Move(1000, 580);
        Assert.Equal("Bottom", ring.Chosen);
        ring.Release();
        Open(held: true);
        ring.Move(1000, 580);
        ring.Move(970, 650);
        Assert.Equal("Left", ring.Chosen);
        ring.Release();
        await Wait.Until(() => ran.All.Length == 2);
        Assert.Equal(["top", "left"], ran.All);
    });

    [Fact]
    public Task A_ring_shows_up_on_a_busy_PC_too() => WithRing(async (_, ring, screen, _, _) =>
    {
        var asked = 0;
        ring.Clock = () => Interlocked.Increment(ref asked) == 1 ? 1000 : 2000; // its first picture is a second late
        Assert.True(Open(held: true));
        await Wait.Until(() => screen.Picture is not null);
        ring.Cancel();
    });

    [Fact]
    public Task A_staying_ring_runs_on_a_click_and_closes_on_one_far_away() => WithRing(async (_, ring, screen, ran, _) =>
    {
        Open(held: false);
        ring.Release(); // the key that opened it
        Assert.True(ring.IsOpen);
        ring.Click(1080, 500);
        Assert.Equal("One", ring.Chosen); // your own menu opens as a fan
        ring.Click(1150, 535);
        await Wait.Until(() => ran.All is ["two"]);
        Open(held: false);
        ring.Click(1000, 100);
        Assert.False(ring.IsOpen);
        Open(held: false);
        ring.Cancel();
        await Task.Delay(50);
        Assert.Equal(["two"], ran.All);
    });

    [Fact]
    public Task An_action_waits_until_the_modifiers_are_up() => WithRing(async (_, ring, screen, ran, _) =>
    {
        screen.Modifiers = true;
        Open(held: true);
        ring.Move(1000, 420);
        ring.Release();
        await Task.Delay(120);
        Assert.Empty(ran.All);
        screen.Modifiers = false;
        await Wait.Until(() => ran.All is ["top"]);
    });

    [Fact]
    public Task The_ring_follows_the_program_and_can_offer_a_page() => WithRing(async (_, ring, screen, ran, _) =>
    {
        screen.FrontApp = "Game";
        Open(held: true);
        Assert.Equal("Keys", ring.Title);
        ring.Move(1000, 420);
        Assert.Equal("First", ring.Chosen);
        ring.Release();
        await Wait.Until(() => ran.All is ["key"]);
    });

    [Fact]
    public Task Any_knob_turns_and_takes_the_choice() => WithRing(async (runtime, ring, _, ran, _) =>
    {
        void Press(Control control)
        {
            runtime.Simulate(new InputEvent(control, InputKind.Down));
            runtime.Simulate(new InputEvent(control, InputKind.Up));
        }
        Press(Control.Knob(1));
        await Wait.Until(() => ring.IsOpen);
        runtime.Simulate(new InputEvent(Control.Knob(1), InputKind.Turn, 3));
        Assert.Equal("Bottom", ring.Chosen);
        Press(Control.Knob(1)); // into the fan
        Assert.Equal("Left", ring.Chosen);
        runtime.Simulate(new InputEvent(Control.Knob(0), InputKind.Turn, 1));
        Press(Control.Knob(0));
        Assert.False(ring.IsOpen);
        await Wait.Until(() => ran.All is ["middle"]); // the knob's own turn and press stay out of it

        Press(Control.Key(2));
        await Wait.Until(() => ring.IsOpen);
        Press(Control.Key(2)); // the same key closes it
        await Task.Delay(60);
        Assert.False(ring.IsOpen);
        Press(Control.Key(2));
        await Wait.Until(() => ring.IsOpen);
        Press(Control.Key(0)); // another key closes it and does its job
        Assert.False(ring.IsOpen);
        await Wait.Until(() => ran.All is ["middle", "key"]);
    });

    [Fact]
    public Task A_failure_shows_and_locking_closes_the_ring() => WithRing(async (runtime, ring, _, ran, display) =>
    {
        Open(held: true);
        ring.Move(920, 500);
        Assert.Equal("West", ring.Chosen);
        ring.Release();
        await Wait.Until(() => display.Picture is not null);
        Open(held: true);
        runtime.SetLocked(true);
        Assert.False(ring.IsOpen);
        Assert.False(Open(held: false));
        runtime.SetLocked(false);
        Assert.True(Open(held: false));
        ring.Cancel();
    });

    // ---- lists and dials ----

    [Fact]
    public Task A_shortcut_opens_a_list_that_the_pc_steers() => WithRing(async (runtime, ring, screen, ran, display) =>
    {
        List<bool> open = [];
        _menu.OpenChanged += open.Add;
        Assert.True(_menu.Open("Own", held: false));
        Assert.True(_menu.IsOpen);
        Assert.False(ring.IsOpen);
        await Wait.Until(() => display.Picture is not null);
        _menu.Turn(1);
        _menu.Click(5, 5);
        Assert.False(_menu.IsOpen);
        await Wait.Until(() => ran.All is ["two"]);
        Assert.Equal([true, false], open);

        // Held: letting go takes what was turned to, and nothing without a turn.
        _menu.Open("Own", held: true);
        Assert.True(_menu.IsHeld);
        _menu.Release();
        Assert.False(_menu.IsOpen);
        _menu.Open("Own", held: true);
        _menu.Turn(1);
        _menu.Release();
        await Wait.Until(() => ran.All is ["two", "two"]);

        // One opened on the deck leaves the mouse and keyboard to the programs.
        runtime.Simulate(new InputEvent(Control.Key(4), InputKind.Down));
        runtime.Simulate(new InputEvent(Control.Key(4), InputKind.Up));
        Assert.False(_menu.IsOpen);
        runtime.Simulate(new InputEvent(Control.Key(4), InputKind.Down));
        runtime.Simulate(new InputEvent(Control.Key(4), InputKind.Up));

        runtime.SetLocked(true);
        Assert.False(_menu.Open("Own", held: false));
        runtime.SetLocked(false);
        Assert.False(_menu.Open("Nothing", held: false));
    });

    [Fact]
    public Task A_press_goes_into_the_fan_of_a_list_and_out_again() => WithRing(async (runtime, _, _, ran, display) =>
    {
        void Press(Control control)
        {
            runtime.Simulate(new InputEvent(control, InputKind.Down));
            runtime.Simulate(new InputEvent(control, InputKind.Up));
        }
        void Turn(int by) => runtime.Simulate(new InputEvent(Control.Knob(1), InputKind.Turn, by));
        Press(Control.Key(4));
        Turn(-1); // the fan is last
        Press(Control.Knob(1));
        Turn(-1); // "Back" is at the end of it
        Press(Control.Knob(1));
        Press(Control.Knob(1)); // still on the fan, so in again
        Turn(1);
        await Wait.Until(() => display.Picture is not null);
        Assert.Empty(ran.All);
        Press(Control.Knob(1));
        await Wait.Until(() => ran.All is ["deeper"]);
    });

    [Theory]
    [InlineData("list")]
    [InlineData("dial")]
    public void A_fan_is_left_alone_when_the_time_runs_out(string look)
    {
        using var services = Services();
        var menu = new Dockhand.Actions.Popups.OwnMenu(services.GetRequiredService<ActionRegistry>(), services);
        var ran = new List<string>();
        menu.Press = (_, name) => { ran.Add(name); return Task.CompletedTask; };
        menu.Bind("Tools", new DeckMenu { Look = look, Entries = [new Slot { Title = "Plain", Action = "x" }, new Slot { Title = "Empty", Fan = [] }, new Slot { Title = "Git", Icon = "git-branch", Fan = [new Slot { Title = "Push", Action = "x" }, new Slot { Title = "Pull", Action = "x" }, new Slot { Title = "Off", Action = "x", Hidden = true }] }] });
        menu.Turn(1);
        Assert.Equal("Git", menu.Selected); // an empty fan isn't offered
        Assert.Null(menu.Choose(pressed: false));
        DrawTo(menu, $"fan-{look}-closed.png");
        Assert.True(menu.Enter());
        Assert.Equal("Push", menu.Selected);
        Assert.Null(menu.Choose(pressed: false)); // entered, but not turned
        DrawTo(menu, $"fan-{look}-open.png");
        menu.Turn(1);
        Assert.False(menu.Enter());
        menu.Choose(pressed: false)!();
        Assert.Equal(["Pull"], ran);
        menu.Turn(1);
        Assert.Equal("Back", menu.Selected);
        Assert.Null(menu.Choose(pressed: false));
        Assert.True(menu.Enter());
        Assert.Equal("Git", menu.Selected);
    }

    private static void DrawTo(PopupMenu menu, string file)
    {
        var picture = new PopupPicture(menu.Size, menu.Round, 1, 0.7f, false, menu.Draw);
        using var bitmap = new SKBitmap((int)picture.Size.Width * 2, (int)picture.Size.Height * 2);
        using (var canvas = new SKCanvas(bitmap))
            picture.Paint(canvas, 2);
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is not { Length: > 0 } folder)
            return;
        using var stream = File.Create(Path.Combine(folder, file));
        bitmap.Encode(stream, SKEncodedImageFormat.Png, 100);
    }

    // ---- the picture ----

    [Theory]
    [InlineData("modern")]
    [InlineData("glass")]
    [InlineData("cartoon")]
    public void It_draws_in_every_look(string look)
    {
        using var services = Services();
        var registry = services.GetRequiredService<ActionRegistry>();
        var profile = ProfileJson.Parse("{}");
        var pictures = new List<SKBitmap>();
        foreach (var (name, settings) in profile.Menus.Where(m => m.Value.Look == DeckMenu.Ring))
        {
            var menu = new Dockhand.Actions.Popups.OwnMenu(registry, services);
            menu.Bind(name, settings);
            var faces = ActionRing.Arrange(menu.OnRing()).Select(ActionRing.FaceOf).ToList();
            var open = Math.Max(0, faces.FindIndex(f => f.Fan.Count > 0));
            var picture = new RingPicture(name, KeyCanvas.Color(settings.Color!), faces, open, faces[open].Fan.Count > 0 ? 1 : -1, new KeyStyle { Preset = look });
            var bitmap = new SKBitmap((int)picture.Size.Width * 2, (int)picture.Size.Height * 2);
            using (var canvas = new SKCanvas(bitmap))
                picture.Paint(canvas, 2);
            Assert.Equal(0, bitmap.GetPixel(4, 4).Alpha);
            Assert.True(bitmap.GetPixel(bitmap.Width / 2 + 60, bitmap.Height / 2).Alpha > 150);
            pictures.Add(bitmap);
        }
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } folder)
        {
            using var sheet = new SKBitmap(pictures.Sum(p => p.Width), pictures[0].Height);
            using (var canvas = new SKCanvas(sheet))
            {
                canvas.Clear(new SKColor(0x5B, 0x6B, 0x82));
                var x = 0;
                foreach (var p in pictures)
                {
                    canvas.DrawBitmap(p, x, 0);
                    x += p.Width;
                }
            }
            using var file = File.Create(Path.Combine(folder, $"ring-{look}.png"));
            sheet.Encode(file, SKEncodedImageFormat.Png, 100);
        }
        pictures.ForEach(p => p.Dispose());
    }
}
