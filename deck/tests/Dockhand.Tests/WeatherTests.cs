using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Dockhand.Actions.Glance;
using Dockhand.Actions.Weather;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Core.Security;
using Dockhand.Editor;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Dockhand.Tests;

/// <summary>Forecasts, the "Weather" key and its card.</summary>
public sealed class WeatherTests : EditorWindowTests
{
    private static readonly DateTimeOffset Now = new(new DateTime(2027, 3, 1, 13, 20, 0, DateTimeKind.Local));
    private static readonly Place Town = new("Sampleville", 47, 15);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Time = Now;
        public override DateTimeOffset GetUtcNow() => Time.ToUniversalTime();
    }

    private sealed class FakeSource : IWeatherSource, ISettingAccount
    {
        public string Name { get; init; } = "meteoblue";
        public ISettingAccount? Account => NeedsKey ? this : null;
        public bool NeedsKey { get; init; }
        public IReadOnlyList<int> UpdatesAt => [6, 12, 18];
        public Forecast Answer { get; set; } = Some();
        public string? Problem { get; set; }
        public int Asked;

        public string TokenLabel => "Sample key";
        public string TokenHelp => "Ask the sample service.";
        public bool Connected { get; private set; }

        public Task ConnectAsync(string token, CancellationToken ct = default)
        {
            Connected = token == "right" ? true : throw new WeatherException("Wrong key");
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FoundPlace>> FindPlacesAsync(string text, CancellationToken ct) => Task.FromResult<IReadOnlyList<FoundPlace>>([new(Town, "Some region")]);

        public Task<Forecast> ForecastAsync(Place place, CancellationToken ct)
        {
            Interlocked.Increment(ref Asked);
            return Problem is null ? Task.FromResult(Answer) : throw new WeatherException(Problem);
        }
    }

    /// <summary>Three days by the hour; rain of 80 % starts so many hours after 13:00.</summary>
    private static Forecast Some(int rainIn = 3, double temperature = 7.4)
    {
        var start = new DateTimeOffset(Now.LocalDateTime.Date);
        return new Forecast(
            [.. Enumerable.Range(0, 72).Select(i => new HourWeather(start.AddHours(i), i >= 13 + rainIn ? Sky.Rain : Sky.PartlyCloudy, temperature, 4, i >= 13 + rainIn ? 80 : 10 + i, 0, 18, 64, 2.4, i % 24 is > 6 and < 18))],
            [.. new[] { Sky.LightRain, Sky.Clear, Sky.Snow }.Select((sky, i) => new DayWeather(DateOnly.FromDateTime(Now.LocalDateTime).AddDays(i), sky, 9 - i * 5, 2 - i * 5, i == 1 ? 5 : 75, 1))]);
    }

    private static async Task<WeatherBoard> Answer(WeatherService service, WeatherSettings settings)
    {
        service.Board(settings);
        await Wait.Until(() => service.Board(settings) is { At: not null } or { Error: not null });
        return service.Board(settings);
    }

    [Fact]
    public async Task One_forecast_serves_everything_until_the_next_update_even_after_a_restart()
    {
        var folder = Directory.CreateTempSubdirectory("weather").FullName;
        try
        {
            var (source, clock) = (new FakeSource(), new Clock());
            var service = new WeatherService([source], new DeckPaths(null, folder), clock);
            await Answer(service, new WeatherKeySettings { Place = Town });
            clock.Time = Now.AddHours(4);
            Assert.NotNull(service.Board(new WeatherCardSettings { Place = Town with { Name = "Home" }, Units = WeatherSettings.Fahrenheit }).Forecast);
            var again = new WeatherService([source], new DeckPaths(null, folder), clock).Board(new WeatherSettings { Place = Town });
            Assert.Equal((Now, 72), (again.At, again.Forecast!.Hours.Count));
            Assert.Equal(1, source.Asked);

            // The next one is due at 18:00. Offline, the last one stays.
            (source.Problem, clock.Time) = ("meteoblue can't be reached", Now.AddHours(5));
            service.Board(new WeatherSettings { Place = Town });
            await Wait.Until(() => service.Board(new WeatherSettings { Place = Town }).Error is not null);
            for (var i = 0; i < 20; i++)
                Assert.NotNull(service.Board(new WeatherSettings { Place = Town }).Forecast);
            Assert.Equal(2, source.Asked);
            Assert.False(WeatherText.IsOld(service.Board(new WeatherSettings { Place = Town }), clock.Time));
            Assert.True(WeatherText.IsOld(service.Board(new WeatherSettings { Place = Town }), Now.AddHours(25)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(5, 7, true)]
    [InlineData(6, 11, false)]
    [InlineData(-5, 5, false)] // 19:00 yesterday
    [InlineData(-7, 5, true)] // 17:00 yesterday
    public void A_new_forecast_is_due_at_fixed_hours(int last, int now, bool due)
    {
        var day = new DateTimeOffset(Now.LocalDateTime.Date);
        Assert.Equal(due, WeatherService.IsDue(day.AddHours(last), day.AddHours(now), [6, 12, 18]));
    }

    [Theory]
    [InlineData(-0.6, "celsius", "\u22121\u00B0")]
    [InlineData(-0.4, "celsius", "0\u00B0")]
    [InlineData(20, "fahrenheit", "68\u00B0")]
    public void Temperatures_are_shown_in_the_chosen_units(double celsius, string units, string expected) =>
        Assert.Equal(expected, new WeatherSettings { Units = units }.Degrees(celsius));

    [Fact]
    public void The_sun_is_worked_out_on_the_PC()
    {
        // Vienna, 21 June 2026: 4:54 and 20:58. 21 December: 7:42 and 16:03.
        void Near(string expected, DateTimeOffset actual) => Assert.InRange((actual - DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture)).TotalMinutes, -4, 4);
        var june = Sun.On(new DateOnly(2026, 6, 21), 48.21, 16.37)!.Value;
        Near("2026-06-21T04:54+02:00", june.Rise);
        Near("2026-06-21T20:58+02:00", june.Set);
        var december = Sun.On(new DateOnly(2026, 12, 21), 48.21, 16.37)!.Value;
        Near("2026-12-21T07:42+01:00", december.Rise);
        Near("2026-12-21T16:03+01:00", december.Set);
        Assert.Null(Sun.On(new DateOnly(2026, 6, 21), 78, 15));
    }

    // ---- meteoblue

    private sealed class FakeWeb(Func<Uri, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<Uri> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!);
            var (status, text) = answer(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task Meteoblue_gives_hours_and_days_in_one_request()
    {
        var web = new FakeWeb(_ => (HttpStatusCode.OK, """
            { "metadata": {}, "units": {},
              "data_1h": { "time": ["2027-03-01T13:00+01:00", "2027-03-01T14:00+01:00", "2027-03-01T15:00+01:00"], "temperature": [7.4, 6.9, null], "felttemperature": [4.1, 3, null], "pictocode": [8, 33, null],
                "precipitation_probability": [12, 70, null], "precipitation": [0, 0.4, null], "windspeed": [18.2, 20, null], "relativehumidity": [64, 70, null], "uvindex": [2, 1, null], "isdaylight": [1, 0, null] },
              "data_day": { "time": ["2027-03-01", "2027-03-02"], "temperature_max": [9.2, 4], "temperature_min": [2.1, -3], "pictocode": [16, 8], "precipitation_probability": [75, 5], "precipitation": [1.2, 0] } }
            """));
        var secrets = new MemorySecretStore();
        var source = new MeteoblueSource(new HttpClient(web), secrets);
        Assert.Equal("Add your meteoblue key", (await Assert.ThrowsAsync<WeatherException>(() => source.ForecastAsync(Town, default))).Message);
        Assert.Empty(web.Asked);

        secrets.Set(MeteoblueSource.SecretName, "k&y");
        var forecast = await source.ForecastAsync(Town with { Lat = 47.1234, TimeZone = "Europe/Vienna" }, default);
        Assert.Equal(2, forecast.Hours.Count);
        Assert.Equal((new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero), Sky.PartlyCloudy, 12, true), (forecast.Hours[0].Start, forecast.Hours[0].Sky, forecast.Hours[0].RainChance, forecast.Hours[0].Daylight));
        Assert.Equal((Sky.LightRain, false), (forecast.Hours[1].Sky, forecast.Hours[1].Daylight));
        Assert.Equal([Sky.LightRain, Sky.Storm], forecast.Days.Select(d => d.Sky)); // 8 is a storm for days, not for hours
        var asked = Assert.Single(web.Asked).AbsoluteUri;
        Assert.StartsWith("https://my.meteoblue.com/packages/basic-1h,basic-day?lat=47.1234&lon=15&timezone=Europe%2FVienna", asked.Replace("%2C", ",", StringComparison.Ordinal));
        Assert.Contains("windSpeedUnit=km%2Fh", asked);
        Assert.EndsWith("apikey=k%26y", asked);
    }

    [Fact]
    public async Task A_key_is_kept_only_if_meteoblue_accepts_it()
    {
        var web = new FakeWeb(uri => uri.Query.EndsWith("good", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{ "results": [ { "name": "Basel", "admin1": "Canton of Basel-Stadt", "country": "Switzerland", "lat": 47.5584, "lon": 7.57327, "timezone": "Europe/Zurich" } ] }""")
            : (HttpStatusCode.Unauthorized, "{}"));
        var secrets = new MemorySecretStore();
        var source = new MeteoblueSource(new HttpClient(web), secrets);
        Assert.Equal("meteoblue refused the key", (await Assert.ThrowsAsync<WeatherException>(() => source.ConnectAsync("bad"))).Message);
        Assert.False(source.Connected);
        await source.ConnectAsync(" good ");
        Assert.Equal("good", secrets.Get(MeteoblueSource.SecretName));
        var found = Assert.Single(await source.FindPlacesAsync("bas", default));
        Assert.Equal((new Place("Basel", 47.5584, 7.57327, "Europe/Zurich"), "Canton of Basel-Stadt, Switzerland"), (found.Place, found.Area));
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("""{ "error_message": "no" }""")]
    public async Task A_strange_answer_is_a_problem_to_show(string answer)
    {
        var secrets = new MemorySecretStore();
        secrets.Set(MeteoblueSource.SecretName, "secret-key");
        var source = new MeteoblueSource(new HttpClient(new FakeWeb(_ => (HttpStatusCode.OK, answer))), secrets);
        var problem = await Assert.ThrowsAsync<WeatherException>(() => source.ForecastAsync(Town, default));
        Assert.DoesNotContain("secret-key", problem.ToString());
    }

    // ---- the card and the key

    private static void Save(string name, byte[] png)
    {
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
            File.WriteAllBytes(Path.Combine(output, name), png);
    }

    [Fact]
    public async Task The_card_says_when_it_rains_and_what_the_days_are_like()
    {
        var service = new WeatherService([new FakeSource()], time: new Clock());
        var settings = new WeatherCardSettings { Place = Town, Days = 2 };
        await Answer(service, settings);
        var card = new WeatherCard(service);
        Assert.Contains("Pick a place", card.Overview()[0].Text);
        card.Bind(JsonSerializer.SerializeToElement(settings, ProfileJson.Options));
        var rows = card.Overview();
        Assert.Equal(card.OverviewRows, rows.Count);
        Assert.Equal(("7\u00B0", "partly cloudy", "9\u00B0 / 2\u00B0", "cloud-sun"), (rows[0].Text, rows[0].Note, rows[0].Value, rows[0].Icon));
        Assert.Equal(("Rain from 16:00", "80 %"), (rows[1].Text, rows[1].Value));
        Assert.Equal(("Tomorrow", "4\u00B0 / \u22123\u00B0"), (rows[2].Text, rows[2].Value));
        Assert.Equal(("Wednesday", "snow"), (rows[3].Text, rows[3].Note));
        Assert.Contains("wind 18 km/h", card.Details()[0].Note);
        Assert.StartsWith("Sampleville. meteoblue, ", card.Footer);

        settings.RainFrom = 90;
        card.Bind(JsonSerializer.SerializeToElement(settings, ProfileJson.Options));
        Assert.StartsWith("No rain", card.Overview()[1].Text);

        var services = new ServiceCollection().AddSingleton(service).BuildServiceProvider();
        var menu = new GlanceMenu(services, [new GlanceCardKind("weather", "Weather", "", "cloud-sun", WeatherAction.Blue, typeof(WeatherCard), typeof(WeatherCardSettings))]);
        MenuCard Card(string name) => new("weather") { Name = name, Settings = JsonSerializer.SerializeToElement(new WeatherCardSettings { Place = Town, Days = 3 }, ProfileJson.Options) };
        menu.Bind("Glance", new DeckMenu { Show = DeckMenu.Glance, Cards = [Card("Home"), Card("Work")] });
        foreach (var name in new[] { "weather-all.png", "weather-card.png" })
        {
            var picture = new PopupPicture(menu.Size, menu.Round, 1, 1, false, menu.Draw, null, WeatherAction.Blue);
            using var surface = SKSurface.Create(new SKImageInfo((int)picture.Size.Width * 2, (int)picture.Size.Height * 2));
            picture.Paint(surface.Canvas, 2);
            using var data = surface.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
            Save(name, data.ToArray());
            menu.Turn(1);
        }
    }

    [Theory]
    [InlineData("now", 3, "dry")]
    [InlineData("now", 1, "rain")] // from 14:00, in 40 minutes
    [InlineData("rain", 2, "dry")]
    [InlineData("rain", 0, "rain")]
    [InlineData("today", 0, "dry")]
    [InlineData("tomorrow", 0, "dry")]
    [InlineData("in 2 days", 0, "dry")]
    [InlineData("wind", 0, "dry")]
    [InlineData("uv", 0, "dry")]
    [InlineData("humidity", 0, "dry")]
    [InlineData("sun", 0, "dry")]
    public async Task The_key_shows_one_thing_and_asks_for_attention_before_rain(string show, int rainIn, string expected)
    {
        var service = new WeatherService([new FakeSource { Answer = Some(rainIn, rainIn == 1 ? -12.4 : 7.4) }], time: new Clock());
        var settings = new WeatherKeySettings { Place = Town, Show = show };
        await Answer(service, settings);
        var action = new WeatherAction(service);
        action.Setup(null, JsonSerializer.SerializeToElement(settings, ProfileJson.Options));
        foreach (var preset in new[] { KeyStyle.Modern, KeyStyle.Glass, KeyStyle.Cartoon })
        {
            string? state = null;
            Save($"weather-{show.Replace(" ", "", StringComparison.Ordinal)}-{rainIn}-{preset}.png", KeyRenderer.RenderPreviewPng(c => { action.Render(c); state = c.State; },
                style: new KeyStyle { Preset = preset, Live = new LiveKey(LiveStateAttribute.Of(typeof(WeatherAction)), null) }));
            Assert.Equal(expected, state);
        }
    }

    // ---- the editor

    [Fact]
    public Task The_editor_asks_for_the_key_and_then_finds_places()
    {
        FormPanel.SearchDelay = TimeSpan.Zero;
        var session = Session("""{ "startPage": "main", "pages": { "main": { "keys": [ { "action": "info.weather" } ] } } }""", extra: s =>
        {
            foreach (var old in s.Where(d => d.ServiceType == typeof(IWeatherSource)).ToList())
                s.Remove(old);
            s.AddSingleton<IWeatherSource>(new FakeSource { NeedsKey = true });
            s.AddSingleton<IWeatherSource>(new FakeSource { Name = "My own" });
        });
        return WithWindow(session, async d =>
        {
            session.EditMenu("Glance");
            await d.Settle();
            await d.Click("Card_1");
            Assert.False(d.Find<TextBox>("Search_place").IsEnabled);
            d.Shot("weather-editor-key.png");
            d.Find<TextBox>("Token").Text = "wrong";
            await d.Click("Connect");
            Assert.False(d.Find<TextBox>("Search_place").IsEnabled);
            d.Find<TextBox>("Token").Text = "right";
            await d.Click("Connect");
            Assert.True(d.Find<TextBox>("Search_place").IsEnabled);
            d.Find<TextBox>("Search_place").Text = "samp";
            await d.Settle();
            await d.Settle();
            d.Find<StackPanel>("Results_place").Children.OfType<Button>().Single().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await d.Settle();
            WeatherCardSettings Saved() => session.MenuOf("Glance")!.Cards![1].Settings!.Value.Deserialize<WeatherCardSettings>(ProfileJson.Options)!;
            Assert.Equal(Town, Saved().Place);
            d.Shot("weather-editor.png");
            Assert.Equal(["meteoblue", "My own"], d.Find<ComboBox>("Field_source").ItemsSource!.Cast<string>());
            d.Find<ComboBox>("Field_source").SelectedItem = "My own";
            await d.Settle();
            Assert.False(d.Find<ContentControl>("Account_place").IsVisible);
        });
    }
}
