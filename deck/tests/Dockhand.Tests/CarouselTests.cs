using System.Text.Json;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Dockhand.Actions.Info;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Dockhand.Editor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>When a carousel turns, and what a press then means. No waiting: the tests set the time.</summary>
public sealed class CarouselTurnerTests
{
    private static CarouselTurner Four(int seconds = 6, bool attention = true) => new(4, seconds, attention, 0, 0);

    [Fact]
    public void It_turns_by_itself_and_starts_over_at_the_end()
    {
        var c = Four();
        Assert.False(c.Tick(5_999));
        for (var i = 1; i <= 4; i++)
        {
            Assert.True(c.Tick(i * 6_000));
            Assert.Equal(i % 4, c.At);
        }
    }

    [Fact]
    public void A_press_or_a_turn_by_hand_makes_it_stay_ten_seconds()
    {
        var c = Four();
        c.Press(5_000);
        c.Release();
        Assert.False(c.Tick(14_999));
        Assert.True(c.Tick(15_000));
        Assert.True(c.Turn(-1, 16_000));
        Assert.Equal((0, -1), (c.At, c.Direction));
        Assert.True(c.Turn(-1, 16_100));
        Assert.Equal(3, c.At);
        Assert.False(c.Tick(26_099));
        Assert.True(c.Tick(26_100));
    }

    [Fact]
    public void A_press_right_after_it_turned_by_itself_is_for_the_action_before()
    {
        var c = Four();
        c.Tick(6_000);
        Assert.True(c.Press(6_399));
        Assert.Equal(0, c.At);

        c = Four();
        c.Tick(6_000);
        Assert.False(c.Press(6_400));
        Assert.Equal(1, c.At);

        c = Four();
        c.Turn(1, 1_000); // by hand: one sees what one gets
        Assert.False(c.Press(1_050));
        Assert.Equal(1, c.At);
    }

    [Fact]
    public void It_stays_while_the_key_is_held_unless_the_release_got_lost()
    {
        var c = Four();
        c.Press(0);
        c.Call(2, true);
        Assert.False(c.Tick(20_000));
        c.Release();
        Assert.True(c.Tick(20_001));

        c = Four();
        c.Press(0);
        Assert.True(c.Tick(30_500) || c.Tick(37_000));
    }

    [Fact]
    public void What_needs_you_comes_first_and_stays_until_a_press()
    {
        var c = Four();
        c.Call(2, true);
        Assert.True(c.Tick(200));
        Assert.Equal((2, true), (c.At, c.Waits));
        Assert.False(c.Tick(60_000));
        c.Press(61_000);
        c.Release();
        Assert.False(c.Waits);
        c.Call(2, true); // still there, but seen
        Assert.True(c.Tick(71_000));
        Assert.Equal(3, c.At);
        Assert.False(c.Tick(71_200));

        c.Call(2, false);
        c.Call(2, true); // the next time
        Assert.True(c.Tick(73_000));
        Assert.Equal(2, c.At);
        Assert.True(c.Turn(1, 74_000)); // turning away counts as seen
        Assert.False(c.Tick(77_000));
    }

    [Fact]
    public void Nothing_comes_between_two_presses()
    {
        var c = Four();
        c.Press(1_000);
        c.Release();
        c.Call(1, true);
        Assert.False(c.Tick(2_900));
        Assert.True(c.Tick(3_000));
    }

    [Fact]
    public void Settings_switch_both_off()
    {
        var c = Four(seconds: 0, attention: false);
        c.Call(1, true);
        Assert.False(c.Tick(100_000));
        Assert.False(c.Waits);
        Assert.False(new CarouselTurner(1, 3, true, 0, 0).Tick(3_000));
    }

    [Fact]
    public void After_a_sleep_the_wait_starts_over()
    {
        var c = Four();
        Assert.False(c.Tick(3_600_000));
        Assert.True(c.Tick(3_606_000));
    }
}

/// <summary>Carousel keys through the whole runtime.</summary>
public sealed class CarouselTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-carousel-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string A(string label) => $$"""{ "action": "test.say", "settings": { "label": "{{label}}" } }""";

    private static string Carousel(string items, string more) => $$"""{ "action": "deck.carousel", "carousel": { "items": [ {{items}} ], {{more}} } }""";

    private async Task WithDeck(string keys, Func<DeckRuntime, ExtraPressTests.Log, FakeDeviceSource, Task> test, string more = "")
    {
        var path = Path.Combine(_dir, "profile.json");
        File.WriteAllText(path, $$"""{ "startPage": "main", "pages": { "main": { "keys": [ {{keys}} ], "knobs": [ null, {{A("knob")}} ] }, "other": { "keys": [ {{A("other")}} ] } } {{more}} }""");
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<ExtraPressTests.Log>();
        var source = new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!);
        builder.Services.AddDeckRuntime(new DeckPaths(path, Path.Combine(_dir, "data")), source);
        builder.Services.AddDeckAction<ExtraPressTests.Say>("test.say", "Say it");
        builder.Services.AddDeckAction<TimerAction>("info.timer");
        builder.Services.AddDeckAction<CarouselAction>(KeyCarousel.ActionId);
        using var host = builder.Build();
        await host.StartAsync();
        var runtime = host.Services.GetRequiredService<DeckRuntime>();
        await Wait.Until(() => runtime.Model is not null);
        await test(runtime, host.Services.GetRequiredService<ExtraPressTests.Log>(), source);
        await host.StopAsync();
    }

    private static void Down(DeckRuntime runtime, Control control) => runtime.Simulate(new InputEvent(control, InputKind.Down));
    private static void Up(DeckRuntime runtime, Control control) => runtime.Simulate(new InputEvent(control, InputKind.Up));
    private static void Turn(DeckRuntime runtime, int by) => runtime.Simulate(new InputEvent(Control.Knob(1), InputKind.Turn, by));

    private static async Task Tap(DeckRuntime runtime, ExtraPressTests.Log log, string expected)
    {
        Down(runtime, Control.Key(0));
        Up(runtime, Control.Key(0));
        await Wait.Until(() => log.All.Length > 0, because: expected);
        Assert.Equal([expected], log.All);
        log.Clear();
    }

    [Fact]
    public Task A_press_runs_what_shows_and_the_knob_turns() => WithDeck(Carousel($"{A("a")}, {A("b")}, {A("c")}", "\"seconds\": 0"), async (runtime, log, _) =>
    {
        await Tap(runtime, log, "a");
        Turn(runtime, 1);
        await Tap(runtime, log, "b");
        Turn(runtime, -1);
        Turn(runtime, -1);
        await Tap(runtime, log, "c");
        Assert.Empty(log.All); // the knob's own action got no turn

        // The page is as you left it, and there the knob does what it always did.
        runtime.GoToPage("other");
        await Tap(runtime, log, "other");
        runtime.GoToPage("main");
        await Tap(runtime, log, "c");

        // The count is for the key, whichever entry ran.
        Assert.True(runtime.Stats.Get("main", Control.Key(0), KeyCarousel.ActionId)!.Count >= 4);
    });

    [Fact]
    public Task Without_the_knob_the_knob_keeps_its_action() => WithDeck(Carousel($"{A("a")}, {A("b")}", "\"seconds\": 0, \"turn\": \"none\""), async (runtime, log, _) =>
    {
        Turn(runtime, 1);
        await Wait.Until(() => log.All.Length > 0);
        Assert.Equal(["turn"], log.All);
    });

    [Fact]
    public Task Holding_turns_and_a_normal_press_waits_for_the_release() => WithDeck(Carousel($"{A("a")}, {A("b")}", "\"seconds\": 0, \"turn\": \"long\""), async (runtime, log, _) =>
    {
        Down(runtime, Control.Key(0));
        await Task.Delay(100);
        Assert.Empty(log.All);
        await Task.Delay(700);
        Up(runtime, Control.Key(0));
        await Task.Delay(100);
        Assert.Empty(log.All); // it only turned
        await Tap(runtime, log, "b");
    });

    [Fact]
    public Task It_turns_by_itself() => WithDeck(Carousel($"{A("a")}, {A("b")}", "\"seconds\": 1"), async (runtime, log, _) =>
    {
        byte[]? Picture() => runtime.Snapshot().Frames!.GetValueOrDefault(0);
        await Wait.Until(() => Picture() is not null);
        var first = Picture()!;
        await Wait.Until(() => !Picture()!.AsSpan().SequenceEqual(first), because: "it turned");
        await Task.Delay(CarouselTurner.AimMs + 50); // sooner, the press would be for "a"
        await Tap(runtime, log, "b");
    });

    [Fact]
    public Task A_countdown_that_ends_out_of_sight_comes_to_the_front() =>
        WithDeck(Carousel($$"""{{A("a")}}, { "action": "info.timer", "settings": { "mode": "countdown", "minutes": 0, "seconds": 1, "sound": false } }, {{A("c")}}""", "\"seconds\": 0"), async (runtime, log, _) =>
    {
        byte[]? Picture() => runtime.Snapshot().Frames!.GetValueOrDefault(0);
        Turn(runtime, 1);
        Down(runtime, Control.Key(0)); // starts it
        Up(runtime, Control.Key(0));
        Turn(runtime, -1);
        await Tap(runtime, log, "a");
        await Wait.Until(() => IsAmber(Picture()), because: "the finished countdown waits with an amber frame");
        await Task.Delay(CarouselTurner.AimMs + 100); // sooner, the press would be for "a"
        Down(runtime, Control.Key(0)); // quiets it
        Up(runtime, Control.Key(0));
        await Wait.Until(() => !IsAmber(Picture()), because: "the press was the answer");
        Assert.Empty(log.All);
    }, """, "visuals": { "liveStates": false }""");

    private static bool IsAmber(byte[]? png)
    {
        if (png is null)
            return false;
        using var bitmap = SKBitmap.Decode(png);
        var edge = bitmap.GetPixel(bitmap.Width / 2, bitmap.Height * 5 / 144);
        return edge is { Red: > 220, Green: > 120 and < 190, Blue: < 60 };
    }

    [Fact]
    public Task An_empty_one_shows_what_it_is_and_nests_nothing() =>
        WithDeck(Carousel(Carousel(A("deep"), "\"seconds\": 0"), "\"seconds\": 0"), async (runtime, log, _) =>
    {
        Down(runtime, Control.Key(0));
        Up(runtime, Control.Key(0));
        await Task.Delay(150);
        Assert.Empty(log.All);
        await Wait.Until(() => runtime.Snapshot().Frames!.GetValueOrDefault(0) is not null);
    });

    [Fact]
    public Task A_turn_slides_the_next_picture_in() => WithDeck(Carousel($"{A("a")}, {A("b")}", "\"seconds\": 0"), async (runtime, _, source) =>
    {
        await Task.Delay(400);
        int Sent() => source.Stream!.Frames(source.Candidate.Model.PacketSize).Count;
        // A machine that stands still skips pictures, by design: one of five turns has to move.
        for (var i = 0; i < 5; i++)
        {
            var before = Sent();
            Turn(runtime, 1);
            await Task.Delay(600);
            if (Sent() - before >= 2)
                return;
        }
        Assert.Fail("Every turn sent only its last picture.");
    });
}

/// <summary>Carousel keys in the editor.</summary>
public sealed class CarouselEditorTests : EditorWindowTests
{
    private const string Profile = """
        { "startPage": "main", "pages": { "main": { "keys": [
            { "action": "system.hotkey", "settings": { "keys": ["Ctrl+Shift+M"], "label": "Mute", "icon": "mic" } },
            { "action": "info.clock" } ], "knobs": [ null, { "action": "media.volume" } ] }, "work": {} } }
        """;

    [Fact]
    public Task A_carousel_is_made_filled_sorted_and_set()
    {
        var session = Session(Profile);
        return WithWindow(session, async d =>
        {
            KeyCarousel Now() => session.CarouselOf(Control.Key(0))!;
            string[] Items() => [.. Now().Items.Select(i => i.Action)];
            await d.Click("Tile_Action_deck.carousel");
            Assert.Equal(["system.hotkey"], Items()); // what was there is the first entry
            Assert.Equal("Mute", Now().Items[0].Settings!.Value.GetProperty("label").GetString());

            // From now on a tile goes into it.
            await d.Click("Tile_Action_info.stats");
            await d.Click("Tile_Action_info.timer");
            await d.Click("Tile_Action_system.url");
            Assert.Equal(["system.hotkey", "info.stats", "info.timer", "system.url"], Items());
            Assert.Equal("4 entries", d.Find<TextBlock>("RowDetail_Press").Text);
            d.Find<TextBox>("Field_path").Text = "https://example.com"; // the new entry is open
            await d.Settle();
            Assert.Equal("https://example.com", Now().Items[3].Settings!.Value.GetProperty("path").GetString());
            await d.Drag("Grip_3", d.At(d.Find<StackPanel>("MenuEntries"), 0.5, 0.02));
            Assert.Equal(["system.url", "system.hotkey", "info.stats", "info.timer"], Items());
            d.Shot("carousel-entries.png");

            d.Find<ComboBox>("CarouselSeconds").SelectedIndex = 0;
            await d.Settle();
            d.Find<ComboBox>("CarouselTurn").SelectedIndex = 1;
            await d.Settle();
            d.Find<ToggleSwitch>("CarouselAttention").IsChecked = false;
            await d.Settle();
            Assert.Equal((3, KeyCarousel.ByHolding, false), (Now().Seconds, Now().Turn, Now().Attention));
            Assert.Equal("Next entry", d.Find<TextBlock>("RowName_Long").Text);
            d.Find<ComboBox>("CarouselTurn").BringIntoView();
            await d.Settle();
            d.Shot("carousel-turning.png");

            // Written and read again it is the same.
            var read = ProfileJson.Parse(session.Document.Serialize()).Pages["main"].Keys[0]!;
            Assert.Equal(session.SlotOf(Control.Key(0))!.Fingerprint, read.Fingerprint);

            // Its display follows the entries, so there is nothing to link; the rest of the row is there.
            await d.Click("Row_Picture");
            Assert.Null(d.Try<ToggleSwitch>("Link"));
            await d.Click("Tile_Action_info.clock");
            Assert.Equal(5, Items().Length);

            session.Undo();
            await d.Settle();
            Assert.Equal(4, Items().Length);
        });
    }

    [Fact]
    public Task Tiles_dropped_on_the_key_are_added_or_replace_it()
    {
        var session = Session(Profile);
        return WithWindow(session, async d =>
        {
            var key = Control.Key(1);
            await d.DragTo("Tile_Action_deck.carousel", key);
            Assert.Equal("info.clock", Assert.Single(session.CarouselOf(key)!.Items).Action);
            session.Select(Control.Key(0));
            await d.Settle();
            await d.DragTo("Tile_Action_system.url", key, 0.2);
            Assert.Equal(["info.clock", "system.url"], session.CarouselOf(key)!.Items.Select(i => i.Action));
            session.Select(Control.Key(0));
            await d.Settle();
            await d.DragTo("Tile_Action_system.text", key, 0.8);
            Assert.Null(session.CarouselOf(key));
            Assert.Equal(("system.text", null, null), (session.SlotOf(key)!.Action, session.SlotOf(key)!.Carousel, session.SlotOf(key)!.Display));
        });
    }

    [Fact]
    public Task A_double_press_still_takes_tiles_of_its_own()
    {
        var session = Session(Profile);
        return WithWindow(session, async d =>
        {
            await d.Click("Tile_Action_deck.carousel");
            await d.Click("Add_Double");
            await d.Click("Tile_Action_system.text");
            Assert.Single(session.CarouselOf(Control.Key(0))!.Items);
            Assert.Equal("system.text", session.SlotOf(Control.Key(0))!.Double!.Action);
        });
    }

    [Fact]
    public void It_holds_eight_and_no_other_carousel()
    {
        using var session = Session(Profile);
        var key = Control.Key(0);
        session.Assign(key, KeyCarousel.ActionId, KeyPart.Both);
        Assert.False(session.AddToCarousel(key, 0, KeyCarousel.ActionId));
        Assert.False(session.AddToCarousel(key, 0, "media.volume"));
        for (var i = 1; i < KeyCarousel.MaxItems; i++)
            Assert.True(session.AddToCarousel(key, i, "info.clock"));
        Assert.False(session.AddToCarousel(key, 0, "info.clock"));
    }

    [Fact]
    public void Renaming_a_page_reaches_the_entries()
    {
        using var session = Session("""{ "pages": { "main": { "keys": [ { "action": "deck.carousel", "carousel": { "items": [ { "action": "deck.page", "settings": { "page": "work" } } ] } } ] }, "work": {} } }""");
        session.Document.RenamePage("work", "Office");
        Assert.Equal("Office", session.CarouselOf(Control.Key(0))!.Items[0].Settings!.Value.GetProperty("page").GetString());
    }

    [Fact]
    public void Only_the_first_carousel_of_a_page_gets_the_knob()
    {
        const string Two = """{ "action": "deck.carousel", "carousel": { "items": [ { "action": "info.clock" }, { "action": "info.stats" } ] } }""";
        using var session = Session($$"""{ "pages": { "main": { "keys": [ null, {{Two}}, {{Two}} ] } } }""");
        Assert.Equal(Control.Key(1), session.TurnedByKnob);
    }
}
