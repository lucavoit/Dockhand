#pragma warning disable CS0618 // Bitmap.Save(string): the simple overload is enough for test screenshots
using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Dockhand.Actions.Departures;
using Dockhand.Actions.Glance;
using Dockhand.Actions.Toggl;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Editor;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Dockhand.Tests;

/// <summary>Departures, the "Next departure" key and the Glance menu with its cards.</summary>
public sealed class GlanceTests : EditorWindowTests
{
    private static readonly DateTimeOffset Morning = new(new DateTime(2027, 3, 1, 7, 40, 0, DateTimeKind.Local));
    private static readonly Stop Station = new("a:1", "Riverside Station", 47, 15), BusStop = new("a:2", "Riverside School", 47.002, 15.002), Town = new("b:1", "Old Town", 47.1, 15.1);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = Morning;
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    /// <summary>A second kind of source, as an own one would be.</summary>
    private sealed class FakeSource : IDepartureSource
    {
        public string Name { get; init; } = "Transitous";
        public List<Departure> All { get; set; } = [];
        public List<(string From, TimeSpan Window)> Asked { get; } = [];
        public string? Problem { get; set; }

        public Task<IReadOnlyList<FoundStop>> FindStopsAsync(string text, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FoundStop>>([.. new[] { Station, BusStop, Town }.Where(s => s.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).Select(s => new FoundStop(s, "Sampleville"))]);

        public Task<IReadOnlyList<Departure>> DeparturesAsync(IReadOnlyList<Stop> from, IReadOnlyList<Stop> to, DateTimeOffset after, TimeSpan window, CancellationToken ct)
        {
            lock (Asked)
                Asked.Add((from[0].Name, window));
            if (Problem is not null)
                throw new DepartureException(Problem);
            return Task.FromResult<IReadOnlyList<Departure>>([.. All.Where(d => from.Contains(d.From) && d.Leaves >= after && d.Leaves < after + window)]);
        }
    }

    private static Departure Leaves(string line, int minutes, Stop? from = null, int delay = 0, bool live = true, bool cancelled = false, string? trip = null) =>
        new(trip ?? $"{line}-{minutes}", line, line[0] == 'S' ? Vehicle.Train : Vehicle.Bus, from ?? Station, "Old Town",
            Morning.AddMinutes(minutes - delay), Morning.AddMinutes(minutes), Morning.AddMinutes(minutes + 14), live, cancelled, line[0] == 'S' ? "2" : null);

    private static List<Departure> Day() =>
        [Leaves("S1", 2), Leaves("100", 9, BusStop, delay: 3), Leaves("S1", 32, live: false), Leaves("100", 39, BusStop, cancelled: true), Leaves("S1", 62), Leaves("100", 69, BusStop), Leaves("S1", 92)];

    private static T Home<T>() where T : RouteSettings, new() => new() { From = Station, FromWalk = 6, AlsoFrom = BusStop, AlsoFromWalk = 2, To = Town, BackWalk = 4 };

    private static async Task<DepartureBoard> Answer(DepartureService service, RouteSettings route)
    {
        service.Board(route);
        await Wait.Until(() => service.Board(route) is { At: not null } or { Error: not null });
        return service.Board(route);
    }

    // ---- which departures

    [Fact]
    public async Task It_offers_what_can_still_be_reached_from_either_stop()
    {
        var service = new DepartureService([new FakeSource { All = Day() }], new Clock());
        var route = Home<RouteSettings>();
        var next = route.Next(await Answer(service, route), Morning);
        // The S1 in 2 minutes is gone: the station is 6 minutes away. The cancelled one stays, so nobody waits for it.
        Assert.Equal(["100", "S1", "100", "S1", "100", "S1"], next.Select(n => n.Departure.Line));
        Assert.Equal((9, 7), ((int)next[0].LeavesIn.TotalMinutes, (int)next[0].LeaveIn.TotalMinutes));
        Assert.True(next[2].Departure.Cancelled);

        route.Show = "only trains";
        Assert.All((await Answer(service, route)).Departures, d => Assert.Equal("S1", d.Line));
        (route.Show, route.Lines) = ("trains and buses", ["S 1"]);
        Assert.All((await Answer(service, route)).Departures, d => Assert.Equal("S1", d.Line));
    }

    [Fact]
    public async Task A_trip_that_calls_at_both_stops_counts_once()
    {
        var source = new FakeSource { All = [Leaves("100", 10, Station, trip: "x"), Leaves("100", 11, BusStop, trip: "x")] };
        var route = Home<RouteSettings>();
        var only = Assert.Single((await Answer(new DepartureService([source], new Clock()), route)).Departures);
        Assert.Equal(BusStop, only.From); // 9 minutes left there, 4 at the station
        Assert.Equal([DepartureService.Near, DepartureService.Far], source.Asked.Select(a => a.Window)); // too few, so it looked further ahead
    }

    [Fact]
    public void In_the_afternoon_it_turns_around()
    {
        var route = Home<RouteSettings>();
        route.BackFrom = "13:00";
        Assert.Equal("Old Town", route.Destination(Morning));
        var back = route.RouteAt(Morning.AddHours(7));
        Assert.Equal((Town, 4), Assert.Single(back.From));
        Assert.Equal([Station, BusStop], back.To);
        Assert.Equal("Riverside Station", route.Destination(Morning.AddHours(7)));
    }

    [Fact]
    public async Task It_asks_only_when_shown_and_keeps_the_last_answer_when_offline()
    {
        var (source, clock) = (new FakeSource { All = Day() }, new Clock());
        var service = new DepartureService([source], clock);
        var route = Home<RouteSettings>();
        await Answer(service, route);
        for (var i = 0; i < 50; i++)
            service.Board(route);
        Assert.Single(source.Asked);

        source.Problem = "Transitous can't be reached";
        clock.Now = Morning.AddMinutes(2.5);
        service.Board(route);
        await Wait.Until(() => service.Board(route).Error is not null);
        Assert.Equal(7, service.Board(route).Departures.Count);
        Assert.False(DepartureText.IsOld(service.Board(route), clock.Now));
        Assert.True(DepartureText.IsOld(service.Board(route), Morning.AddMinutes(8)));

        Assert.Equal(TimeSpan.FromMinutes(2), DepartureService.Pause(new([Leaves("S1", 20)]), Morning));
        Assert.Equal(TimeSpan.FromMinutes(10), DepartureService.Pause(new([Leaves("S1", 120)]), Morning));
        Assert.Equal(TimeSpan.FromMinutes(30), DepartureService.Pause(new([]), Morning));
    }

    [Fact]
    public async Task The_route_says_which_source_to_ask()
    {
        var (first, own) = (new FakeSource { All = Day() }, new FakeSource { Name = "My own", All = [Leaves("7", 20)] });
        var service = new DepartureService([first, own], new Clock());
        var route = Home<RouteSettings>();
        route.Source = "My own";
        Assert.Equal("7", Assert.Single((await Answer(service, route)).Departures).Line);
        Assert.Empty(first.Asked);
        route.Source = "Gone";
        Assert.Contains("Gone", (await Answer(service, route)).Error);
    }

    // ---- Transitous

    private sealed class FakeWeb(Func<Uri, string?> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Requests)
                Requests.Add(request);
            var text = answer(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(text is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = new StringContent(text ?? "{}", Encoding.UTF8, "application/json") });
        }
    }

    private static string Times(params string[] calls) => $$"""{ "stopTimes": [ {{string.Join(',', calls)}} ] }""";

    private static string Call(string trip, string line, string mode, string kind, string planned, string? now = null, string extra = "", string place = "") =>
        $$"""{ "tripId": "{{trip}}", "displayName": "{{line}}", "mode": "{{mode}}", "realTime": {{(now is null ? "false" : "true")}} {{extra}}, "place": { "scheduled{{kind}}": "2027-03-01T{{planned}}:00Z", "{{kind.ToLowerInvariant()}}": "2027-03-01T{{now ?? planned}}:00Z" {{place}} } }""";

    [Fact]
    public async Task Transitous_joins_what_leaves_with_what_arrives()
    {
        var web = new FakeWeb(uri => uri.Query.Contains("arriveBy=true", StringComparison.Ordinal)
            ? Times(Call("t1", "S1", "SUBURBAN", "Arrival", "07:14"), Call("t2", "100", "BUS", "Arrival", "07:25", "07:28"), Call("t3", "100", "BUS", "Arrival", "06:50"), Call("t5", "5", "TRAM", "Arrival", "07:30", place: """, "dropoffType": "NOT_ALLOWED" """))
            : Times(Call("t1", "S1", "SUBURBAN", "Departure", "07:00", place: """, "track": "2" """), Call("t2", "100", "BUS", "Departure", "07:05", "07:08", """, "cancelled": true """),
                Call("t3", "100", "BUS", "Departure", "07:06"), Call("t4", "9", "BUS", "Departure", "07:07"), Call("t5", "5", "TRAM", "Departure", "07:09")));
        var found = await new TransitousSource(new HttpClient(web)).DeparturesAsync([Station], [Town], Morning, TimeSpan.FromHours(3), default);

        // t3 comes from there, t4 doesn't go there, and nobody can get off t5.
        Assert.Equal(["t1", "t2"], found.Select(d => d.Trip));
        Assert.Equal((Vehicle.Train, "2", false, 0), (found[0].Vehicle, found[0].Platform, found[0].Live, found[0].DelayMinutes));
        Assert.Equal((Vehicle.Bus, true, true, 3), (found[1].Vehicle, found[1].Live, found[1].Cancelled, found[1].DelayMinutes));
        Assert.Equal(2, web.Requests.Count);
        Assert.All(web.Requests, r => Assert.StartsWith("Dockhand/", string.Join(' ', r.Headers.GetValues("User-Agent"))));
    }

    [Fact]
    public async Task A_stop_with_a_new_id_is_found_again_by_its_name()
    {
        const string Found = """[ { "type": "STOP", "id": "far", "name": "Riverside Station", "lat": 50, "lon": 15 }, { "type": "STOP", "id": "new:1", "name": "Riverside Station", "lat": 47.0001, "lon": 15, "areas": [ { "name": "Country" }, { "name": "Sampleville", "default": true } ] } ]""";
        var web = new FakeWeb(uri => uri.AbsolutePath.EndsWith("geocode", StringComparison.Ordinal) ? Found : uri.Query.Contains("a%3A1", StringComparison.Ordinal) ? null
            : Times(uri.Query.Contains("arriveBy", StringComparison.Ordinal) ? Call("t", "S1", "SUBURBAN", "Arrival", "07:14") : Call("t", "S1", "SUBURBAN", "Departure", "07:00")));
        var source = new TransitousSource(new HttpClient(web));
        Assert.Equal("Sampleville", (await source.FindStopsAsync("Riverside", default))[1].Area);
        web.Requests.Clear();
        for (var i = 0; i < 2; i++)
            Assert.Equal(Station, Assert.Single(await source.DeparturesAsync([Station], [Town], Morning, TimeSpan.FromHours(3), default)).From);
        Assert.Single(web.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("geocode", StringComparison.Ordinal)); // and remembered
        var gone = new Stop("a:1", "Riverside Station", 10, 10);
        Assert.Contains("Pick it again", (await Assert.ThrowsAsync<DepartureException>(() => source.DeparturesAsync([gone], [Town], Morning, TimeSpan.FromHours(3), default))).Message);
    }

    // ---- the menu

    private static ServiceProvider Services(params FakeSource[] sources)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new Clock());
        services.AddLogging();
        Dockhand.Actions.DeckActionsRegistration.AddBuiltInActions(services);
        foreach (var old in services.Where(s => s.ServiceType == typeof(IDepartureSource)).ToList())
            services.Remove(old);
        foreach (var source in sources)
            services.AddSingleton<IDepartureSource>(source);
        services.AddSingleton<Dockhand.Core.Security.ISecretStore>(new Dockhand.Core.Security.MemorySecretStore());
        return services.BuildServiceProvider();
    }

    private static MenuCard Card(string show, object? settings = null, string? name = null, bool hidden = false) =>
        new(show) { Name = name, Hidden = hidden, Settings = settings is null ? null : JsonSerializer.SerializeToElement(settings, settings.GetType(), ProfileJson.Options) };

    private static GlanceMenu Open(IServiceProvider services, string? look, params MenuCard[] cards)
    {
        var menu = ActivatorUtilities.CreateInstance<GlanceMenu>(services);
        menu.Bind("Glance", new DeckMenu { Show = DeckMenu.Glance, Look = look, Cards = cards });
        return menu;
    }

    private static void Shot(string name, PopupMenu menu, KeyStyle? style = null)
    {
        var picture = new PopupPicture(menu.Size, menu.Round, 1, 0.7f, false, menu.Draw, style, NextDepartureAction.Blue);
        using var surface = SKSurface.Create(new SKImageInfo((int)picture.Size.Width * 2, (int)picture.Size.Height * 2));
        picture.Paint(surface.Canvas, 2); // drawing must work on every system
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is not { Length: > 0 } output)
            return;
        using var back = SKSurface.Create(new SKImageInfo((int)picture.Size.Width * 2, (int)picture.Size.Height * 2));
        back.Canvas.Clear(new SKColor(0x33, 0x3b, 0x4d));
        using var drawn = surface.Snapshot();
        back.Canvas.DrawImage(drawn, 0, 0);
        using var image = back.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(output, name), data.ToArray());
    }

    [Fact]
    public async Task Turning_goes_from_all_cards_to_each_one_and_a_press_only_closes()
    {
        using var services = Services(new FakeSource { All = Day() });
        var route = Home<DeparturesCardSettings>();
        await Answer(services.GetRequiredService<DepartureService>(), route);
        var toggl = services.GetRequiredService<TogglService>();
        toggl.SetProjects([new(1, 9, "Website", "#e57cd8", true), new(2, 9, "Planning", "#06aaf5", true)]);
        toggl.Apply([new(2, 9, 1, "Start page", DateTimeOffset.UtcNow.AddMinutes(-42), -1), new(1, 9, 2, null, DateTimeOffset.UtcNow.AddHours(-3), 6300)]);
        MenuCard[] cards = [Card("departures", route, "To work"), Card("pc", hidden: true), Card("countdown", new CountdownCardSettings { Date = "2027-07-10" }, "Holiday"), Card("toggl", new TogglCardSettings { Goal = 8 }), Card("from-the-future")];
        var menu = Open(services, null, cards);
        Assert.Null(menu.Open);
        Shot("glance-all.png", menu);
        var size = menu.Size;
        List<string?> seen = [];
        for (var i = 0; i < 4; i++)
        {
            menu.Turn(1);
            seen.Add(menu.Open);
            Shot($"glance-{i}.png", menu, i == 0 ? null : new KeyStyle { Preset = i == 1 ? KeyStyle.Glass : KeyStyle.Cartoon });
        }
        Assert.Equal(["To work", "Holiday", "Toggl", null], seen);
        menu.Turn(-1);
        Assert.Equal("Toggl", menu.Open);
        Assert.Equal(size, menu.Size);
        Assert.Null(menu.Choose(pressed: true));
        Assert.Null(menu.Choose(pressed: false));

        var single = Open(services, GlanceMenu.Single, cards);
        Assert.Equal("To work", single.Open);
        single.Turn(-1);
        Assert.Equal("Toggl", single.Open);

        var empty = Open(services, null);
        empty.Turn(1);
        Shot("glance-empty.png", empty);
        Shot("glance-many.png", Open(services, null, [.. Enumerable.Range(1, 9).Select(i => Card("countdown", name: $"Card {i}"))]));
    }

    [Fact]
    public async Task The_card_says_what_matters_for_each_departure()
    {
        using var services = Services(new FakeSource { All = Day() });
        var route = Home<DeparturesCardSettings>();
        route.Count = 3;
        await Answer(services.GetRequiredService<DepartureService>(), route);
        var card = ActivatorUtilities.CreateInstance<DeparturesCard>(services);
        card.Bind(Card("departures", route).Settings);
        var rows = card.Overview();
        Assert.Equal(3, rows.Count);
        Assert.Equal(("100", "07:49", "+3 min \u00B7 Riverside School", "9 min", "go in 7 min"), (rows[0].Badge, rows[0].Text, rows[0].Note, rows[0].Value, rows[0].ValueNote));
        Assert.StartsWith("timetable", rows[1].Note);
        Assert.Equal("cancelled", rows[2].Value);
        Assert.Contains("platform 2", card.Details()[1].Note);
        Assert.Equal("08:12 \u2013 08:26", card.Details()[1].Text);
        Assert.Equal("To Old Town. Transitous, 07:40", card.Footer);

        card.Bind(null);
        Assert.Contains("Pick your stops", card.Overview()[0].Text);
    }

    [Theory]
    [InlineData("2027-07-10", false, "131 days")]
    [InlineData("2027-03-02", false, "tomorrow")]
    [InlineData("2027-03-01", true, "today")]
    [InlineData("1990-02-28", true, "364 days")]
    [InlineData("2027-02-27", false, "2 days ago")]
    public void A_countdown_counts_days(string date, bool everyYear, string expected)
    {
        var card = new CountdownCard { Today = () => new DateOnly(2027, 3, 1) };
        card.Bind(JsonSerializer.SerializeToElement(new { date, everyYear }));
        Assert.Equal(expected, card.Overview()[0].Value);
    }

    [Fact]
    public void Every_profile_has_a_Glance_menu_and_it_keeps_its_cards()
    {
        var profile = ProfileJson.Parse("""{ "menus": { "Glance": { "show": "glance", "cards": [ { "show": "departures", "name": "To work", "settings": { "from": { "id": "a:1", "name": "Riverside Station" } } }, { "show": "pc", "hidden": true } ] } } }""");
        Assert.True(profile.IsReadyMade("Glance"));
        var cards = ProfileJson.Parse(JsonSerializer.Serialize(profile, ProfileJson.Options)).FindMenu("Glance")!.Cards!;
        Assert.Equal(("To work", true), (cards[0].Name, cards[1].Hidden));
        Assert.Equal("Riverside Station", cards[0].Settings!.Value.Deserialize<DeparturesCardSettings>(ProfileJson.Options)!.From!.Name);
        Assert.Equal(DeckMenu.GlanceSeconds, ProfileJson.Parse("{}").FindMenu("Glance")!.Seconds);
    }

    // ---- the key

    [Fact]
    public async Task The_key_shows_the_next_one_and_asks_you_to_go()
    {
        var states = LiveStateAttribute.Of(typeof(NextDepartureAction));
        byte[] Draw(NextDepartureAction action, out string? state, string preset = KeyStyle.Modern)
        {
            string? seen = null;
            var png = KeyRenderer.RenderPreviewPng(c => { action.Render(c); seen = c.State; }, style: new KeyStyle { Preset = preset, Live = new LiveKey(states, null) });
            state = seen;
            return png;
        }
        void Save(string name, byte[] png)
        {
            if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
                File.WriteAllBytes(Path.Combine(output, name), png);
        }
        async Task<NextDepartureAction> Key(params Departure[] all)
        {
            var service = new DepartureService([new FakeSource { All = [.. all] }], new Clock());
            var route = Home<NextDepartureSettings>();
            await Answer(service, route);
            var action = new NextDepartureAction(service);
            action.Setup(null, JsonSerializer.SerializeToElement(route, ProfileJson.Options));
            return action;
        }
        Save("departure-later.png", Draw(await Key([.. Day()]), out var state));
        Assert.Equal("later", state);
        Save("departure-go.png", Draw(await Key(Leaves("S1", 8)), out state));
        Assert.Equal("go", state); // 8 minutes, 6 of them on foot
        Save("departure-hours.png", Draw(await Key(Leaves("REX 47", 85)), out state, KeyStyle.Glass));
        Assert.Equal("later", state);
        Save("departure-none.png", Draw(await Key(Leaves("S1", 30, cancelled: true)), out state));
        Assert.Equal("none", state);
        Save("departure-cartoon.png", Draw(await Key(Leaves("S1", 25)), out _, KeyStyle.Cartoon));
    }

    // ---- the editor

    [Fact]
    public Task Cards_are_added_set_up_sorted_named_and_hidden_in_the_editor()
    {
        FormPanel.SearchDelay = TimeSpan.Zero;
        var session = Session("""{ "startPage": "main", "pages": { "main": { "keys": [ { "menu": "Glance" }, { "action": "info.departure" } ] } } }""",
            extra: s => s.AddSingleton<IDepartureSource>(new FakeSource { Name = "My own" }));
        return WithWindow(session, async d =>
        {
            IReadOnlyList<MenuCard> Cards() => session.MenuOf("Glance")!.Cards ?? GlanceMenu.Starters;
            session.EditMenu("Glance");
            await d.Settle();
            Assert.Null(session.MenuOf("Glance")!.Cards); // looking changes nothing

            await d.Click("Card_0");
            d.Find<TextBox>("CardName").Text = "To work";
            await d.Settle();
            Assert.Equal(["To work", null, null, null], Cards().Select(c => c.Name));

            // The source is a choice, and the search asks the one that is picked.
            var source = d.Find<ComboBox>("Field_source");
            Assert.Equal(["Transitous", "My own"], source.ItemsSource!.Cast<string>());
            source.SelectedItem = "My own";
            await d.Settle();
            d.Find<TextBox>("Search_from").Text = "riverside";
            await d.Settle();
            await d.Settle();
            var results = d.Find<StackPanel>("Results_from").Children.OfType<Button>().ToList();
            Assert.Equal(2, results.Count);
            d.Shot("glance-editor-search.png");
            results[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await d.Settle();
            var saved = Cards()[0].Settings!.Value.Deserialize<DeparturesCardSettings>(ProfileJson.Options)!;
            Assert.Equal(("My own", Station), (saved.Source, saved.From));
            Assert.Equal("Riverside Station", d.Find<TextBox>("Search_from").Text);
            d.Shot("glance-editor.png");
            d.Find<TextBox>("Search_from").Text = "";
            await d.Settle();
            Assert.Null(Cards()[0].Settings!.Value.Deserialize<DeparturesCardSettings>(ProfileJson.Options)!.From);

            var add = d.Find<ComboBox>("AddCard");
            add.SelectedIndex = add.ItemsSource!.Cast<string>().ToList().IndexOf("Countdown");
            await d.Settle();
            Assert.Equal(["departures", "weather", "toggl", "pc", "countdown"], Cards().Select(c => c.Show));
            Assert.NotNull(d.Try<TextBox>("Field_date")); // the new one is open
            await d.Click("HideCard_1");
            await d.Click("RemoveCard_2");
            Assert.Equal([("departures", false), ("weather", true), ("pc", false), ("countdown", false)], Cards().Select(c => (c.Show, c.Hidden)));
            Assert.NotNull(d.Try<TextBox>("Field_date"));
            d.Window.GetLogicalDescendants().OfType<Inspector>().First().MoveEntry(3, 0);
            await d.Settle();
            Assert.Equal(["countdown", "departures", "weather", "pc"], Cards().Select(c => c.Show));
            session.Undo();
            await d.Settle();
            Assert.Equal("departures", Cards()[0].Show);
        });
    }
}
