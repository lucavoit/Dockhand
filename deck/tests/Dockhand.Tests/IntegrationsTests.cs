using Dockhand.Actions;
using Dockhand.Actions.Glance;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Core.Runtime;
using Dockhand.Core.Services;
using Dockhand.Device;
using Dockhand.Editor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Dockhand.Tests;

/// <summary>What turning an integration off does to a profile, and that the built-in ones name things that exist.</summary>
public class IntegrationsTests
{
    private static Integrations BuiltIn(params string[] off)
    {
        var services = new ServiceCollection().AddBuiltInActions().BuildServiceProvider();
        var integrations = new Integrations(services.GetServices<Integration>());
        integrations.Use(off);
        return integrations;
    }

    [Fact]
    public void Every_named_action_menu_card_and_service_exists()
    {
        var services = new ServiceCollection().AddBuiltInActions();
        T[] All<T>() => [.. services.Where(s => s.ServiceType == typeof(T)).Select(s => s.ImplementationInstance).OfType<T>()];
        foreach (var integration in All<Integration>())
        {
            Assert.All(integration.Actions, a => Assert.Contains(All<DeckActionRegistration>(), r => r.Id == a));
            Assert.All(integration.Menus, m => Assert.Contains(All<PopupMenuRegistration>(), r => r.Id == m));
            Assert.All(integration.Cards, c => Assert.Contains(All<GlanceCardKind>(), r => r.Id == c));
            Assert.All(integration.Services, s => Assert.Contains(All<DeckServiceRegistration>(), r => r.ServiceType == s));
            Assert.True(IconLibrary.Contains(integration.Icon), integration.Icon);
        }
        // A new action of these groups must not be forgotten.
        Assert.All(All<DeckActionRegistration>().Where(r => r.Id.StartsWith("toggl.") || r.Id.StartsWith("sharenot.") || r.Id.StartsWith("water.")),
            r => Assert.NotNull(BuiltIn().OfAction(r.Id)));
    }

    private const string Used = """
        { "pages": {
            "main": {
              "groups": [ { "column": 0, "row": 1, "columns": 2, "rows": 1, "show": "clock", "press": "each", "actions": [ null, { "action": "toggl.switch" } ] } ],
              "keys": [
                { "action": "toggl.timer", "style": { "background": "#112233" } },
                { "action": "system.url", "display": { "action": "toggl.timer" }, "long": { "action": "toggl.switch" } },
                { "action": "deck.carousel", "carousel": { "items": [ { "action": "toggl.timer" }, { "action": "info.clock" } ] } } ],
              "buttons": [ { "action": "system.url" }, { "menu": "My projects" } ],
              "knobs": [ { "action": "media.volume", "double": { "menu": "My projects" } } ] },
            "pad": { "pad": { "rows": 1, "columns": 2 }, "keys": [ { "action": "toggl.switch", "chord": "F13" } ] } },
          "menus": { "My projects": { "show": "toggl" } } }
        """;

    [Fact]
    public void Uses_are_found_on_every_kind_of_control()
    {
        var uses = BuiltIn().UsesOf("toggl", ProfileJson.Parse(Used));
        Assert.Equal([("main", Control.Key(0)), ("main", Control.Key(1)), ("main", Control.Key(2)), ("main", Control.Key(4)), ("main", Control.Button(1)), ("main", Control.Knob(0)), ("pad", Control.Key(0))], uses);
        Assert.Empty(BuiltIn().UsesOf("weather", ProfileJson.Parse(Used)));
    }

    [Fact]
    public void Removing_takes_only_the_integration_off_a_control()
    {
        var profile = ProfileJson.Parse(Used);
        var integrations = BuiltIn();
        integrations.RemoveFrom("toggl", profile);
        Assert.Empty(integrations.UsesOf("toggl", profile));
        var main = profile.Pages["main"];
        Assert.Null(main.Keys[0]);
        Assert.Equal(("system.url", null, null), (main.Keys[1]!.Action, main.Keys[1]!.Display, main.Keys[1]!.Long));
        Assert.Equal(["info.clock"], main.Keys[2]!.Carousel!.Items.Select(i => i!.Action));
        Assert.Null(main.Groups![0].Press);
        Assert.Equal("system.url", Assert.Single(main.Buttons)!.Action);
        Assert.Equal(("media.volume", null), (main.Knobs[0]!.Action, main.Knobs[0]!.Double));
        Assert.Equal(("", "F13"), (profile.Pages["pad"].Keys[0]!.Action, profile.Pages["pad"].Keys[0]!.Chord)); // the shortcut isn't Toggl's
        Assert.True(profile.Menus.ContainsKey("My projects")); // menus stay
    }

    [Fact]
    public void A_control_keeps_working_without_its_parts_that_are_off()
    {
        var profile = ProfileJson.Parse(Used);
        var keys = profile.Pages["main"].Keys;
        var integrations = BuiltIn("toggl");
        Assert.Same(keys[0], integrations.Trim(keys[0], profile)); // the press itself: it is shown dimmed
        var url = integrations.Trim(keys[1], profile)!;
        Assert.Equal(("system.url", null, null), (url.Action, url.Display, url.Long));
        Assert.Equal("info.clock", Assert.Single(integrations.Trim(keys[2], profile)!.Carousel!.Items)!.Action);
        Assert.NotNull(keys[1]!.Long); // the profile isn't touched
        Assert.Equal(2, keys[2]!.Carousel!.Items.Count);
        Assert.Same(keys[1], BuiltIn("weather").Trim(keys[1], profile));
    }

    [Fact]
    public void A_connected_app_is_an_integration_of_its_own()
    {
        var integrations = BuiltIn(Integrations.OfApp("demo"));
        Assert.True(integrations.IsActionOff(Dockhand.Core.Connect.ConnectCatalog.ActionId("demo", "hello")));
        Assert.False(integrations.IsActionOff(Dockhand.Core.Connect.ConnectCatalog.ActionId("other", "hello")));
        Assert.True(integrations.IsMenuOff(new DeckMenu { Show = "app", Source = "demo/projects" }));
        Assert.False(integrations.IsMenuOff(new DeckMenu { Show = "app", Source = "demo2/projects" }));
    }
}

/// <summary>The running deck while an integration is turned off and on.</summary>
public sealed class IntegrationsRuntimeTests : IAsyncDisposable
{
    private static readonly DeviceModel Model = DeviceModels.Find(0x0300, 0x3002)!;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "deck-off-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDeviceSource _device = new(Model);
    private IHost? _host;

    public sealed class Tracker : DeckService
    {
        public int Starts, Stops;
        protected override Task StartAsync(CancellationToken ct) { Interlocked.Increment(ref Starts); Ready(); return Task.CompletedTask; }
        protected override Task StopAsync() { Interlocked.Increment(ref Stops); return Task.CompletedTask; }
    }

    /// <summary>Uses the other one, but can do without.</summary>
    public sealed class Neighbor(Tracker? tracker = null) : DeckService
    {
        public Tracker? Tracker => tracker;
        protected override Task StartAsync(CancellationToken ct) { Ready(); return Task.CompletedTask; }
    }

    public sealed class Counted { public int Track, Other; }

    public sealed class TrackAction(Tracker tracker, Counted counted) : DeckAction
    {
        public Tracker Tracker => tracker;
        public override Task OnKeyDownAsync() { Interlocked.Increment(ref counted.Track); return Task.CompletedTask; }
        public override void RenderPlaceholder(KeyCanvas c) => c.Clear(SKColors.Red);
        public override void Render(KeyCanvas c) => c.Clear(SKColors.Red);
    }

    public sealed class OtherAction(Counted counted) : DeckAction
    {
        public override Task OnKeyDownAsync() { Interlocked.Increment(ref counted.Other); return Task.CompletedTask; }
        public override void RenderPlaceholder(KeyCanvas c) => c.Clear(SKColors.Blue);
    }

    private static string Json(string off) => $$"""
        { {{off}} "pages": { "main": { "keys": [ { "action": "test.track" }, { "action": "test.other" },
            { "action": "deck.multi", "settings": { "steps": [ { "action": "test.track" }, { "action": "test.other" } ] } } ] } } }
        """;

    private const string Off = "\"off\": [ \"tracker\" ],";

    private async Task<IHost> StartAsync(string off)
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "profile.json");
        File.WriteAllText(path, Json(off));
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddDeckRuntime(new DeckPaths(path, Path.Combine(_root, "data")), _device);
        builder.Services.AddSingleton<Counted>();
        builder.Services.AddDeckService<Tracker>();
        builder.Services.AddDeckService<Neighbor>();
        builder.Services.AddDeckAction<TrackAction>("test.track");
        builder.Services.AddDeckAction<OtherAction>("test.other");
        builder.Services.AddDeckAction<Dockhand.Actions.Deck.MultiAction>("deck.multi");
        builder.Services.AddIntegration("tracker", "Tracker", "", "clock", "#ff0000", ["test.track"], runs: typeof(Tracker));
        _host = builder.Build();
        await _host.StartAsync();
        return _host;
    }

    private void Write(string off) => File.WriteAllText(Path.Combine(_root, "profile.json"), Json(off));

    private bool Shows(int key, Func<SKColor, bool> what)
    {
        if (_device.Stream?.Frames(Model.PacketSize).LastOrDefault(f => f.Key == key).Jpeg is not { } jpeg)
            return false;
        using var bitmap = SKBitmap.Decode(jpeg);
        return what(bitmap.GetPixel(4, bitmap.Height / 2));
    }

    [Fact]
    public async Task Turning_it_off_dims_its_keys_and_stops_its_service_and_back_on_all_works_again()
    {
        var host = await StartAsync("");
        var (tracker, counted) = (host.Services.GetRequiredService<Tracker>(), host.Services.GetRequiredService<Counted>());
        await Wait.Until(() => tracker.IsReady && Shows(0, c => c.Red > 200 && c.Green < 60), because: "it is on");
        _device.Stream!.Press(0x01);
        await Wait.Until(() => counted.Track == 1);

        Write(Off);
        await Wait.Until(() => tracker is { State: ServiceState.Stopped, Stops: 1 }, because: "the service stops");
        await Wait.Until(() => Shows(0, c => c.Red < 120 && Math.Abs(c.Red - c.Green) < 12), because: "the key is grey");
        _device.Stream!.Press(0x01);
        _device.Stream!.Press(0x02);
        await Wait.Until(() => counted.Other == 1, because: "other keys still work");
        _device.Stream!.Press(0x03);
        await Wait.Until(() => counted.Other == 2, because: "a multi action leaves the step out");
        Assert.Equal(1, counted.Track);

        Write("");
        await Wait.Until(() => tracker is { IsReady: true, Starts: 2 }, because: "the service runs again");
        await Wait.Until(() => Shows(0, c => c.Red > 200 && c.Green < 60), because: "the key is back");
        _device.Stream!.Press(0x01);
        await Wait.Until(() => counted.Track == 2);
    }

    [Fact]
    public async Task What_is_off_from_the_start_never_runs_and_nobody_waits_for_it()
    {
        var host = await StartAsync(Off);
        await Wait.Until(() => host.Services.GetRequiredService<Neighbor>().IsReady, because: "its neighbor doesn't wait");
        await Wait.Until(() => Shows(1, c => c.Blue > 200));
        Assert.Equal(0, host.Services.GetRequiredService<Tracker>().Starts);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
