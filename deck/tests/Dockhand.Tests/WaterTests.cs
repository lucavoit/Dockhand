using System.Text.Json;
using Avalonia.Controls;
using Dockhand.Actions.Glance;
using Dockhand.Actions.Toggl;
using Dockhand.Actions.Water;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Dockhand.Tests;

/// <summary>The water log, its keys and its card.</summary>
public sealed class WaterTests : EditorWindowTests
{
    private static readonly DateTime Monday = new(2027, 3, 1, 0, 0, 0, DateTimeKind.Local);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Time = new(Monday.AddHours(9));
        public override DateTimeOffset GetUtcNow() => Time.ToUniversalTime();
        public void At(double hour, int day = 0) => Time = new DateTimeOffset(Monday.AddDays(day).AddHours(hour));
    }

    private static (WaterService Water, Clock Clock) New(WaterSettings? settings = null, DeckPaths? paths = null)
    {
        var clock = new Clock();
        return (new WaterService(paths, time: clock) { Fixed = settings ?? new WaterSettings() }, clock);
    }

    // ---- when to drink

    [Fact]
    public void Reminders_follow_the_pace_and_not_a_fixed_timer()
    {
        var (water, clock) = New(); // 2 L from 9 to 18 h, 250 ml a glass
        Assert.Equal((Reminder.Wait, 54), (water.Status().Reminder, WaterText.Minutes(water.Status().Next)));
        clock.At(9.95);
        Assert.Equal(Reminder.Due, water.Status().Reminder);
        water.Add();
        Assert.Equal(Reminder.Wait, water.Status().Reminder);
        // Ahead of the goal's pace, the next one comes later.
        water.Add(500);
        Assert.Equal((750, "next in 3 h 20"), (water.Status().Today, WaterText.Why(water.Status())));
        water.Add(1250);
        Assert.Equal(Reminder.Reached, water.Status().Reminder);
        clock.At(8, day: 1);
        Assert.Equal((0, Reminder.Early, "from 9:00"), (water.Status().Today, water.Status().Reminder, WaterText.Why(water.Status())));
        clock.At(18, day: 1);
        Assert.Equal(Reminder.Over, water.Status().Reminder);
    }

    [Fact]
    public void Reminders_can_be_paused_turned_off_and_tied_to_Toggl()
    {
        var (water, clock) = New();
        clock.At(12);
        water.Snooze(TimeSpan.FromMinutes(15));
        Assert.Equal((Reminder.Wait, 15), (water.Status().Reminder, WaterText.Minutes(water.Status().Next)));
        clock.At(12.3);
        Assert.Equal(Reminder.Due, water.Status().Reminder);
        water.ToggleReminders();
        Assert.Equal(Reminder.Off, water.Status().Reminder);
        Assert.False(water.RemindersOn);

        var secrets = new Dockhand.Core.Security.MemorySecretStore();
        var toggl = new TogglService(new TogglApi(new HttpClient(), secrets));
        var tied = new WaterService(toggl: toggl, time: clock) { Fixed = new WaterSettings { OnlyWithToggl = true } };
        Assert.Equal(Reminder.Paused, tied.Status().Reminder);
        toggl.Apply([new(1, 9, null, "Work", DateTimeOffset.UtcNow.AddMinutes(-5), -1)]);
        Assert.Equal(Reminder.Due, tied.Status().Reminder);
    }

    [Theory]
    [InlineData(double.NaN, 0, 18, 9)]
    [InlineData(-1, -5, 30, 3)]
    [InlineData(1e9, 100000, 24, 24)]
    public void Odd_settings_do_no_harm(double goal, int glass, int from, int until)
    {
        var (water, clock) = New(new WaterSettings { Goal = goal, Glass = glass, From = from, Until = until });
        for (var hour = 0; hour < 24; hour++)
        {
            clock.At(hour);
            water.Add();
            foreach (var show in new[] { "glass", "next", "day", "week", "streak" })
                Draw(water, show, KeyStyle.Modern, out _);
        }
    }

    // ---- the log

    [Fact]
    public void A_drink_can_be_taken_back_but_only_todays()
    {
        var (water, clock) = New();
        water.Add();
        water.Add(330);
        Assert.True(water.Undo());
        Assert.Equal(250, water.Status().Today);
        clock.At(9, day: 1);
        Assert.False(water.Undo());
        Assert.Equal(250, water.Status().Days[^2].Ml);
    }

    [Fact]
    public void A_streak_skips_days_without_the_PC_and_ends_on_a_missed_goal()
    {
        var (water, clock) = New();
        foreach (var (day, ml) in new[] { (0, 2100), (1, 1500), (2, 2000), (3, 2300), (6, 2000) }) // 4 and 5 are a weekend
        {
            clock.At(12, day);
            water.Add(ml);
        }
        clock.At(9, day: 7);
        water.Add();
        Assert.Equal(3, water.Status().Streak);
        water.Add(1750);
        Assert.Equal(4, water.Status().Streak);
    }

    [Fact]
    public void The_log_survives_a_restart_and_old_drinks_become_days()
    {
        var folder = Directory.CreateTempSubdirectory("water").FullName;
        try
        {
            var paths = new DeckPaths(Path.Combine(folder, "profile.json"), folder);
            var (water, clock) = New(paths: paths);
            water.Add(1000);
            water.Add(1000);
            clock.At(10, day: 9);
            water.Add();
            water.ToggleReminders();
            using (var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "water.json"))))
            {
                Assert.Equal(1, file.RootElement.GetProperty("drinks").GetArrayLength());
                Assert.Equal(2000, file.RootElement.GetProperty("days").GetProperty("2027-03-01").GetInt32());
            }

            // The goal comes from the profile, once for all keys.
            File.WriteAllText(paths.ProfilePath, """{ "shared": { "water": { "goal": 1.5, "glass": 330 } }, "pages": { "main": {} } }""");
            using var profiles = new ProfileStore(paths, NullLogger<ProfileStore>.Instance);
            var again = new WaterService(paths, profiles, time: clock);
            Assert.Equal((250, 1500.0, Reminder.Off), (again.Status().Today, again.Status().Goal, again.Status().Reminder));
            again.Add();
            Assert.Equal(580, again.Status().Today);

            File.WriteAllText(Path.Combine(folder, "water.json"), "{ broken");
            Assert.Equal(0, New(paths: paths).Water.Status().Today);
            Assert.Equal("{ broken", File.ReadAllText(Path.Combine(folder, "water.json.bad")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- the keys

    private static void Save(string name, byte[] png)
    {
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
            File.WriteAllBytes(Path.Combine(output, name), png);
    }

    private static byte[] Draw(WaterService water, string show, string preset, out string? state)
    {
        var action = new WaterAction(water);
        action.Setup(null, JsonSerializer.SerializeToElement(new { show }));
        string? seen = null;
        var png = KeyRenderer.RenderPreviewPng(c => { action.Render(c); seen = c.State; }, style: new KeyStyle { Preset = preset, Live = new LiveKey(LiveStateAttribute.Of(typeof(WaterAction)), null) });
        state = seen;
        return png;
    }

    private static WaterService Week(double hour, int today)
    {
        var (water, clock) = New();
        foreach (var (day, ml) in new[] { (0, 1800), (1, 2000), (2, 2100), (3, 1500), (4, 2000), (5, 2250) })
        {
            clock.At(12, day);
            water.Add(ml);
        }
        for (var i = 0; i < today; i++)
        {
            clock.At(9.2 + i * 1.3, day: 6);
            water.Add();
        }
        clock.At(hour, day: 6);
        return water;
    }

    [Theory]
    [InlineData("glass", 13, 3, "fine")] // behind, but only the "next" key says so
    [InlineData("glass", 17, 8, "reached")]
    [InlineData("next", 11, 2, "fine")]
    [InlineData("next", 14, 2, "due")]
    [InlineData("next", 17, 8, "reached")]
    [InlineData("day", 15, 5, "fine")]
    [InlineData("week", 15, 5, "fine")]
    [InlineData("streak", 15, 5, "fine")]
    public void A_key_shows_one_thing_and_only_the_next_drink_asks(string show, double hour, int today, string expected)
    {
        var water = Week(hour, today);
        foreach (var preset in new[] { KeyStyle.Modern, KeyStyle.Glass, KeyStyle.Cartoon })
        {
            Save($"water-{show}-{expected}-{preset}.png", Draw(water, show, preset, out var state));
            Assert.Equal(expected, state);
        }
    }

    [Fact]
    public async Task A_press_does_what_the_key_is_set_to()
    {
        var (water, clock) = New();
        clock.At(12);
        async Task Press(object settings)
        {
            var action = new WaterAction(water);
            action.Setup(null, JsonSerializer.SerializeToElement(settings));
            await action.OnKeyDownAsync();
        }
        await Press(new { });
        await Press(new { amount = 700 });
        Assert.Equal(950, water.Status().Today);
        await Press(new { press = "undo" });
        Assert.Equal(250, water.Status().Today);
        Assert.Equal(Reminder.Due, water.Status().Reminder);
        await Press(new { press = "snooze" });
        Assert.Equal((250, Reminder.Wait), (water.Status().Today, water.Status().Reminder));

        var bell = new WaterRemindersAction(water);
        foreach (var on in new[] { false, true })
        {
            await bell.OnKeyDownAsync();
            Assert.Equal(on, water.RemindersOn);
            foreach (var preset in new[] { KeyStyle.Modern, KeyStyle.Glass, KeyStyle.Cartoon })
                Save($"water-reminders-{on}-{preset}.png", KeyRenderer.RenderPreviewPng(bell.Render, style: new KeyStyle { Preset = preset, Live = new LiveKey(LiveStateAttribute.Of(typeof(WaterRemindersAction)), null) }));
        }
    }

    // ---- the card and the editor

    [Fact]
    public void The_card_shows_today_and_the_week()
    {
        var water = Week(14, 2);
        var card = new WaterCard(water);
        var row = Assert.Single(card.Overview());
        Assert.Equal(("0.5 L", "of 2 L", "drink now", 0.25f), (row.Text, row.Note, row.Value, row.Level));
        var details = card.Details();
        Assert.Equal(("Yesterday", "2.25 L"), (details[1].Text, details[1].Value));
        Assert.Equal(("Friday", "2 L"), (details[2].Text, details[2].Value));
        Assert.Equal("of 2 L \u00b7 2 days in a row", details[0].Note);

        using var services = new ServiceCollection().AddSingleton(water).BuildServiceProvider();
        var menu = new GlanceMenu(services, [new GlanceCardKind("water", "Water", "", "glass-water", WaterText.Blue, typeof(WaterCard), typeof(WaterCardSettings))]);
        menu.Bind("Glance", new DeckMenu { Show = DeckMenu.Glance, Cards = [.. Enumerable.Range(1, 6).Select(_ => new MenuCard("water"))] });
        menu.Turn(1);
        var picture = new PopupPicture(menu.Size, menu.Round, 1, 1, false, menu.Draw, null, WaterText.Blue);
        using var surface = SKSurface.Create(new SKImageInfo((int)picture.Size.Width * 2, (int)picture.Size.Height * 2));
        picture.Paint(surface.Canvas, 2);
        using var data = surface.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
        Save("water-card.png", data.ToArray());
    }

    [Fact]
    public Task The_goal_is_set_once_for_all_keys_and_the_card()
    {
        var session = Session("""{ "startPage": "main", "pages": { "main": { "keys": [ { "action": "water.drink" }, { "action": "water.drink", "settings": { "show": "next" } } ] } }, "menus": { "Glance": { "show": "glance", "cards": [ { "show": "water" } ] } } }""");
        return WithWindow(session, async d =>
        {
            session.Select(new Dockhand.Device.Control(Dockhand.Device.ControlType.Key, 0));
            await d.Settle();
            d.Find<TextBox>("Field_goal").Text = "2.5";
            await d.Settle();
            d.Shot("water-editor.png");
            Assert.Equal(2.5, session.Document.Profile.Shared!["water"].GetProperty("goal").GetDouble());
            Assert.Null(session.SlotOf(new Dockhand.Device.Control(Dockhand.Device.ControlType.Key, 0))!.Settings);

            session.Select(new Dockhand.Device.Control(Dockhand.Device.ControlType.Key, 1));
            await d.Settle();
            Assert.Equal("2.5", d.Find<TextBox>("Field_goal").Text);
            d.Find<TextBox>("Field_glass").Text = "330";
            await d.Settle();

            session.EditMenu("Glance");
            await d.Settle();
            await d.Click("Card_0");
            Assert.Equal(("2.5", "330"), (d.Find<TextBox>("Field_goal").Text, d.Find<TextBox>("Field_glass").Text));
            d.Find<TextBox>("Field_goal").Text = "2";
            d.Find<TextBox>("Field_glass").Text = "250";
            await d.Settle();
            Assert.Null(session.Document.Profile.Shared); // as usual: nothing to write down
            session.Undo();
            Assert.Equal(330, session.Document.Profile.Shared!["water"].GetProperty("glass").GetInt32());
        });
    }
}
