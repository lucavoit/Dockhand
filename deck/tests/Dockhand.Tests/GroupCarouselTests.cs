using Avalonia.Controls;
using Dockhand.Actions.Info;
using Dockhand.Core;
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

/// <summary>Key groups whose picture takes turns, through the whole runtime.</summary>
public sealed class GroupCarouselTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-group-carousel-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class Songs : IGroupData
    {
        public string? Song { get; set; }
        public void Prepare(string show) { }
        public IReadOnlyList<GroupMetric> Metrics() => [new("CPU", 42, "%"), new("RAM", 68, "%"), new("GPU", 17, "%")];
        public GroupTrack? Track() => Song is null ? null : new(Song, "Someone", null, true, TimeSpan.Zero, TimeSpan.Zero);
    }

    private static string A(string label) => $$"""{ "action": "test.say", "settings": { "label": "{{label}}" } }""";

    /// <summary>Clock with the keys' own actions, song with one per key (none for the last), stats with one for all.</summary>
    private static string Group(string turning) => $$"""
        "groups": [ { "column": 0, "row": 0, "columns": 3, "rows": 1, "show": "clock", "indicator": "icon", "carousel": { {{turning}} }, "more": [
            { "show": "media", "press": "each", "actions": [ {{A("previous")}}, {{A("play")}} ] },
            { "show": "stats", "press": "one", "actions": [ {{A("tasks")}} ] } ] } ]
        """;

    private async Task WithDeck(string group, Func<DeckRuntime, ExtraPressTests.Log, FakeDeviceSource, Songs, Task> test, string? keys = null)
    {
        var path = Path.Combine(_dir, "profile.json");
        File.WriteAllText(path, $$"""{ "startPage": "main", "pages": { "main": { {{group}}, "keys": [ {{keys ?? $"{A("one")}, null, {A("three")}, {A("four")}"}} ], "knobs": [ null, {{A("knob")}} ] }, "other": { "keys": [ {{A("other")}} ] } } }""");
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<ExtraPressTests.Log>();
        var songs = new Songs();
        builder.Services.AddSingleton<IGroupData>(songs);
        var source = new FakeDeviceSource(DeviceModels.Find(0x0300, 0x3002)!);
        builder.Services.AddDeckRuntime(new DeckPaths(path, Path.Combine(_dir, "data")), source);
        builder.Services.AddDeckAction<ExtraPressTests.Say>("test.say", "Say it");
        using var host = builder.Build();
        await host.StartAsync();
        var runtime = host.Services.GetRequiredService<DeckRuntime>();
        await Wait.Until(() => runtime.Model is not null);
        await test(runtime, host.Services.GetRequiredService<ExtraPressTests.Log>(), source, songs);
        await host.StopAsync();
    }

    private static void Touch(DeckRuntime runtime, int key, InputKind kind) => runtime.Simulate(new InputEvent(Control.Key(key), kind));
    private static void Turn(DeckRuntime runtime, int by) => runtime.Simulate(new InputEvent(Control.Knob(1), InputKind.Turn, by));

    /// <summary>Presses a key; <paramref name="expected"/> null = nothing may happen.</summary>
    private static async Task Tap(DeckRuntime runtime, ExtraPressTests.Log log, int key, string? expected)
    {
        Touch(runtime, key, InputKind.Down);
        Touch(runtime, key, InputKind.Up);
        if (expected is null)
        {
            await Task.Delay(120);
            Assert.Empty(log.All);
            return;
        }
        await Wait.Until(() => log.All.Length > 0, because: expected);
        Assert.Equal([expected], log.All);
        log.Clear();
    }

    [Fact]
    public Task A_press_does_what_belongs_to_the_picture() => WithDeck(Group("\"seconds\": 0"), async (runtime, log, _, _) =>
    {
        await Tap(runtime, log, 0, "one");
        await Tap(runtime, log, 1, null); // nothing on it
        Turn(runtime, 1);
        await Tap(runtime, log, 0, "previous");
        await Tap(runtime, log, 1, "play"); // a key that is empty otherwise
        await Tap(runtime, log, 2, "three"); // the song has nothing for it
        Turn(runtime, 1);
        foreach (var key in new[] { 0, 1, 2 })
            await Tap(runtime, log, key, "tasks");
        await Tap(runtime, log, 3, "four"); // not in the group

        // Left as it was.
        runtime.GoToPage("other");
        await Tap(runtime, log, 0, "other");
        runtime.GoToPage("main");
        await Tap(runtime, log, 1, "tasks");
        Turn(runtime, 1);
        await Tap(runtime, log, 0, "one");
    });

    [Fact]
    public Task Holding_any_key_turns_it() => WithDeck(Group("\"seconds\": 0, \"turn\": \"long\""), async (runtime, log, _, _) =>
    {
        Touch(runtime, 1, InputKind.Down); // the empty one
        await Task.Delay(800);
        Touch(runtime, 1, InputKind.Up);
        await Tap(runtime, log, 1, "play");
        Turn(runtime, 1);
        await Wait.Until(() => log.All.Length > 0);
        Assert.Equal(["turn"], log.All); // the knob keeps its action
    });

    [Fact]
    public Task A_new_song_comes_to_the_front() => WithDeck(Group("\"seconds\": 0"), async (runtime, log, _, songs) =>
    {
        songs.Song = "Playing already";
        await Task.Delay(700);
        await Tap(runtime, log, 0, "one"); // it may show, or not yet: what matters comes next
        log.Clear();
        await Task.Delay(CarouselTurner.SettleMs + 100);
        songs.Song = "Next one";
        await Task.Delay(1_000);
        await Tap(runtime, log, 1, "play");
    }, $"{A("one")}, {A("two")}");

    [Fact]
    public Task Songs_can_be_left_alone() => WithDeck(Group("\"seconds\": 0, \"songs\": false"), async (runtime, log, _, songs) =>
    {
        await Task.Delay(500);
        songs.Song = "Next one";
        await Task.Delay(700);
        await Tap(runtime, log, 0, "one");
    });

    [Fact]
    public Task One_picture_can_have_actions_of_its_own() =>
        WithDeck($$""" "groups": [ { "columns": 2, "rows": 1, "show": "stats", "press": "one", "actions": [ {{A("tasks")}} ] } ]""", async (runtime, log, _, _) =>
    {
        await Tap(runtime, log, 1, "tasks");
        Turn(runtime, 1); // nothing to turn
        await Wait.Until(() => log.All.Length > 0);
        Assert.Equal(["turn"], log.All);
    });

    [Fact]
    public Task The_first_carousel_of_a_page_gets_the_knob() => WithDeck(Group("\"seconds\": 0"), async (runtime, log, _, _) =>
    {
        Turn(runtime, 1);
        await Tap(runtime, log, 0, "previous");
        await Tap(runtime, log, 3, "x");
    }, $$"""null, null, null, {{A("x")}}""");

    [Fact]
    public Task All_keys_slide_as_one_picture() => WithDeck(Group("\"seconds\": 0"), async (runtime, _, source, _) =>
    {
        await Task.Delay(500);
        List<(int Key, byte[] Jpeg)> Sent() => source.Stream!.Frames(source.Candidate.Model.PacketSize);
        // A machine that stands still skips pictures, by design: one of five turns has to move.
        for (var i = 0; i < 5; i++)
        {
            var before = Sent().Count;
            Turn(runtime, 1);
            await Task.Delay(700);
            var moved = Sent()[before..];
            Assert.DoesNotContain(moved, f => f.Key > 2 && f.Key < 6);
            if (new[] { 0, 1, 2 }.All(k => moved.Count(f => f.Key == k) >= 2))
                return;
        }
        Assert.Fail("Every turn sent only its last pictures.");
    });

    [Fact]
    public void Something_brought_to_the_front_goes_again()
    {
        var byHand = new CarouselTurner(3, 0, false, 0, 0);
        Assert.True(byHand.Bring(1, 1_000));
        Assert.False(byHand.Tick(10_900));
        Assert.True(byHand.Tick(11_000));
        Assert.Equal(0, byHand.At); // back to where you left it
        Assert.False(byHand.Tick(60_000));

        var timed = new CarouselTurner(3, 6, false, 0, 0);
        Assert.True(timed.Bring(1, 1_000));
        Assert.True(timed.Tick(11_000));
        Assert.Equal(2, timed.At);

        timed.Press(12_000);
        Assert.False(timed.Bring(1, 12_500)); // held
        timed.Release();
        Assert.False(timed.Bring(1, 13_000)); // just pressed
        Assert.True(timed.Bring(1, 14_000));
    }

    [Fact]
    public void The_signs_leave_room_for_the_dots()
    {
        foreach (var show in new[] { "clock", "stats", "media", "text", "app" })
        {
            var group = new KeyGroup { Columns = 3, Rows = 1, Show = show, Text = "Focus time now", More = [new GroupPicture()] }.Showing(0);
            var frame = GroupFrame.Take(group, new Songs { Song = "A long title for a song" }, DateTime.Now, new GroupAppFace("Backup", "64%", 0.6, "timer", null, null));
            foreach (var indicator in new[] { null, new GroupIndicator(GroupLayouts.Both, "Mute mic", "mic", false) })
            {
                // Without the dots (first key) nothing may reach the strip they take on the last one.
                using var bitmap = SKBitmap.Decode(KeyRenderer.RenderPreviewPng(c => GroupPainter.Draw(c, group, 0, 0, frame, indicator, background: false)));
                for (var x = 0; x < bitmap.Width; x++)
                    for (var y = bitmap.Height * 131 / 144; y < bitmap.Height; y++)
                        Assert.True(bitmap.GetPixel(x, y) is { Red: < 24, Green: < 24, Blue: < 24 }, $"{show}, sign {indicator is not null}: {x},{y}");
            }
        }
    }

    [Fact]
    public void Media_keys_have_signs_of_their_own()
    {
        foreach (var (key, icon) in new[] { ("next", "skip-forward"), ("previous", "skip-back"), ("stop", "square"), ("mute", "volume-x"), ("volumeUp", "volume-2"), ("volumeDown", "volume-1"), ("playPause", "play") })
        {
            var slot = new Slot { Action = "media.key", Settings = System.Text.Json.JsonSerializer.SerializeToElement(new { key }) };
            Assert.Equal(icon, GroupPainter.IndicatorOf(slot, new KeyGroup { Indicator = GroupLayouts.IconOnly }, new Dockhand.Core.Actions.ActionRegistry([]))!.Icon);
        }
    }
}

/// <summary>The pictures of a key group in the editor.</summary>
public sealed class GroupCarouselEditorTests : EditorWindowTests
{
    [Fact]
    public Task Pictures_are_added_sorted_and_given_presses()
    {
        var session = Session("""{ "startPage": "main", "pages": { "main": { "keys": [ { "action": "audio.mute" }, null, { "action": "system.screenshot" }, { "action": "info.clock" } ] }, "work": {} } }""");
        return WithWindow(session, async d =>
        {
            session.CreateGroup(0, 3, 1);
            await d.Settle();
            KeyGroup Group() => session.GroupOf(0)!;
            string Kinds() => string.Join(' ', Group().Pictures.Select(p => p.Show));
            async Task Choose(string box, int index)
            {
                d.Find<ComboBox>(box).SelectedIndex = index;
                await d.Settle();
            }
            Assert.Null(d.Try<StackPanel>("GroupPictures"));
            var alone = session.KeyImage(0);
            await Choose("AddPicture", 1);
            Assert.Equal("clock media", Kinds());
            Assert.Equal(GroupLayouts.IconOnly, Group().Indicator);
            Assert.NotEqual(alone, session.KeyImage(0)); // the editor's deck shows the open one
            Assert.Equal(["previous", "playPause", "next"], Group().Pictures[1].Actions!.Select(a => a!.Settings!.Value.GetProperty("key").GetString()));
            Assert.Equal("Next song", d.Find<ComboBox>("GroupAction_2").SelectedItem);
            d.Find<StackPanel>("GroupPictures").BringIntoView();
            await d.Settle();
            d.Shot("group-carousel.png");

            await Choose("AddPicture", 2);
            await d.Click("PictureUp_2");
            Assert.Equal("clock stats media", Kinds());
            Assert.Equal(1, session.PictureAt(Group()));
            Assert.Equal("Task Manager", d.Find<ComboBox>("GroupAction_0").SelectedItem);
            await d.Click("PictureUp_1");
            Assert.Equal("stats clock media", Kinds());
            Assert.Equal(GroupPicture.One, Group().Press); // the first one is written on the group itself
            Assert.Null(Group().More![0].Press);

            await Choose("GroupTurn", 1);
            await Choose("GroupSeconds", 0);
            Assert.Equal((3, KeyCarousel.ByHolding), (Group().Carousel!.Seconds, Group().Carousel!.Turn));
            d.Find<ComboBox>("GroupTurn").BringIntoView();
            await d.Settle();
            d.Shot("group-carousel-turning.png");

            // The clock: one per key, only the last one with something else.
            await d.Click("Picture_1");
            await Choose("GroupPress", 2);
            var box = d.Find<ComboBox>("GroupAction_2");
            await Choose("GroupAction_2", ((IReadOnlyList<string>)box.ItemsSource!).ToList().IndexOf("Go to page"));
            Assert.Null(Group().Pictures[1].ActionOf(0));
            Assert.Equal("deck.page", Group().Pictures[1].ActionOf(2)!.Action);

            var read = ProfileJson.Parse(session.Document.Serialize()).Pages["main"].Groups![0];
            Assert.Equal(Group().Fingerprint, read.Fingerprint);

            await d.Click("PictureRemove_0");
            Assert.Equal("clock media", Kinds());
            session.Undo();
            await d.Settle();
            Assert.Equal("stats clock media", Kinds());
            await d.Click("PictureRemove_2");
            await d.Click("PictureRemove_0");
            Assert.Equal("clock", Kinds());
            Assert.Null(Group().More);
        });
    }

    [Fact]
    public void Renaming_a_page_reaches_the_presses_of_groups()
    {
        using var session = Session("""{ "pages": { "main": { "groups": [ { "columns": 2, "more": [ { "show": "text", "press": "one", "actions": [ { "action": "deck.page", "settings": { "page": "work" } } ] } ] } ], "keys": [] }, "work": {} } }""");
        session.Document.RenamePage("work", "Office");
        Assert.Equal("Office", session.GroupOf(0)!.Pictures[1].ActionOf(0)!.Settings!.Value.GetProperty("page").GetString());
        Assert.Equal(Control.Key(0), session.TurnedByKnob);
    }

    [Fact]
    public void Text_of_the_open_picture_stays_with_it()
    {
        using var session = Session("""{ "pages": { "main": { "groups": [ { "columns": 2, "show": "text", "text": "One" } ], "keys": [] } } }""");
        var group = session.GroupOf(0)!;
        session.AddPicture(group, "text");
        session.SetPictureOptions(group, 1, System.Text.Json.JsonSerializer.SerializeToElement(new GroupOptions { Show = "text", Text = "Two", Gap = 20, Indicator = "both" }, ProfileJson.Options));
        Assert.Equal(["One", "Two"], group.Pictures.Select(p => p.Text));
        Assert.Equal((20, "both"), (group.Gap, group.Indicator));
    }
}
