using Dockhand.Actions.AiUsage;
using Dockhand.Actions.Deck;
using Dockhand.Actions.Departures;
using Dockhand.Actions.Glance;
using Dockhand.Actions.Info;
using Dockhand.Actions.Desktop;
using Dockhand.Actions.Media;
using Dockhand.Actions.Now;
using Dockhand.Actions.Popups;
using Dockhand.Actions.ShareNot;
using Dockhand.Actions.Toggl;
using Dockhand.Actions.Water;
using Dockhand.Actions.Weather;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Microsoft.Extensions.DependencyInjection;

namespace Dockhand.Actions;

/// <summary>
/// Every action id usable in profile.json. Adding your own action = write the class, add one
/// line here. Integrations bring their service and an allowlisted HttpClient.
/// </summary>
public static class DeckActionsRegistration
{
    public static IServiceCollection AddBuiltInActions(this IServiceCollection services)
    {
        // System
        services.AddDeckAction<HotkeyAction>("system.hotkey", "Keyboard shortcut", "System", "Presses a shortcut in the window in front.");
        services.AddDeckAction<TypeTextAction>("system.text", "Type text", "System", "Types a text for you.");
        services.AddDeckAction<LaunchAction>("system.launch", "Open app or file", "System", "Opens a program, document or folder.");
        services.AddDeckAction<WebsiteAction>("system.url", "Open website", "System", "Opens a page in your browser.");
        services.AddDeckAction<CloseAction>("system.close", "Close app", "System", "Closes the front window, or a program by name.");
        services.AddDeckAction<ScreenshotAction>("system.screenshot", "Screenshot", "System", "A screenshot of an area, window or screen, or a GIF or MP4 recording. Works with Windows or ShareNot.");
        services.AddDeckAction<PasswordAction>("system.password", "Password", "System", "Types a password that Windows keeps safe.");
        services.AddDeckAction<ScriptAction>("system.script", "PowerShell script", "System", "Runs a script and shows whether it worked.");
        services.AddDeckAction<MouseAction>("mouse.event", "Mouse", "System", "Clicks, scrolls or moves the pointer.");
        services.AddDeckAction<MediaKeyAction>("media.key", "Media key", "Media", "Play/pause, next, previous, mute, volume.");
        services.AddDeckAction<AudioMuteAction>("audio.mute", "Mute", "Media", "Mutes speakers or microphone and shows whether they are muted.");
        services.AddDeckService<NowPlayingService>();
        services.AddSingleton<Dockhand.Core.Configuration.IGroupData, GroupData>();
        services.AddDeckAction<NowPlayingAction>("media.nowPlaying", "Now playing", "Media", "Cover and title of the current song, the app's logo when nothing plays. Press opens the app.", ActionPlacement.Screen);
        services.AddDeckAction<VolumeKnobAction>("media.volume", "Volume", "Media", "Turn for volume, press to mute.", ActionPlacement.Knob);
        services.AddDeckAction<KnobKeysAction>("knob.keys", "Knob shortcuts", "System", "A shortcut for each direction, and one for a press.", ActionPlacement.Knob);

        // ShareNot
        services.AddSingleton<ShareNotClient>();
        services.AddDeckAction<LatestCaptureAction>("sharenot.latest", "Latest capture", "ShareNot", "Your newest ShareNot capture. Press to edit, copy or pin it.", ActionPlacement.Screen, menu: "latestCapture");
        services.AddDeckAction<UseCaptureAction>("sharenot.use", "Use latest capture", "ShareNot", "Edits, copies or pins the newest capture, reads its text or shows its folder.");
        services.AddDeckAction<ReadTextAction>("sharenot.text", "Read text", "ShareNot", "Drag over anything on the screen to get its text.");
        services.AddDeckAction<WorkflowAction>("sharenot.workflow", "ShareNot workflow", "ShareNot", "Runs a workflow you made in ShareNot.");

        // Deck
        services.AddDeckAction<PageAction>("deck.page", "Go to page", "Deck", "Switch page, or go back from a folder.");
        services.AddDeckAction<OnScreenDeckAction>("deck.screen", "On-screen deck", "Deck", "Shows or hides the deck on your screen.");
        services.AddDeckAction<BrightnessKnobAction>("deck.brightness", "Brightness", "Deck", "Turn to change brightness, press to turn the screen off.", ActionPlacement.Knob);
        services.AddDeckAction<MultiAction>("deck.multi", "Multi action", "Deck", "Runs several actions in order.");
        services.AddDeckAction<ToggleAction>("deck.toggle", "Toggle", "Deck", "Alternates between two actions.");
        services.AddDeckAction<CarouselAction>(KeyCarousel.ActionId, "Carousel", "Deck", "Several actions take turns on one key. A press runs the one you see.", ActionPlacement.Screen);

        // What needs you right now. Another reason = one class, one line here and its name in NowSettings.Order.
        services.AddSingleton<FinishedTimers>();
        services.AddSingleton<RainReason>();
        services.AddSingleton<INowReason, RideReason>();
        services.AddSingleton<INowReason, TimerReason>();
        services.AddSingleton<INowReason, ClockInReason>();
        services.AddSingleton<INowReason, BreakReason>();
        services.AddSingleton<INowReason>(sp => sp.GetRequiredService<RainReason>());
        services.AddSingleton<INowReason, WaterReason>();
        services.AddSingleton<NowBoard>();
        services.AddDeckAction<NowAction>(NowAction.Id, "Right now", "Deck", "Shows whatever needs you, such as your ride home or a timer that ended. A press deals with it. Dockmar the otter works there meanwhile.");

        // Info
        services.AddDeckAction<ClockAction>("info.clock", "Clock", "Info", "Time and date.", ActionPlacement.Screen);
        services.AddDeckAction<StatsAction>("info.stats", "PC stats", "Info", "CPU, RAM, GPU, temperature, disk or network, as a gauge or a graph. Press opens Task Manager.", ActionPlacement.Screen);
        services.AddDeckAction<TimerAction>("info.timer", "Timer", "Info", "Stopwatch or countdown. Press to start or pause, press twice or hold to reset.");

        // Trains and buses. Another source of departures = one class and one AddDepartureSource line.
        services.AddDepartureSource<TransitousSource>(TransitousSource.Host);
        services.AddDeckService<DepartureService>();
        services.AddSingleton<StopSearch>();
        services.AddDeckService<WayHome>();
        services.AddDeckAction<WayHomeAction>(WayHomeAction.Id, "Way home", "Info", "Your ride home after work, and when to leave for it. With Feierabend it fits the end of your day. Press opens Glance.", ActionPlacement.Screen, menu: DeckMenu.Glance);
        services.AddDeckAction<NextDepartureAction>("info.departure", "Next departure", "Info", "Your next train or bus, and when to leave for it. Press opens Glance.", ActionPlacement.Screen, menu: DeckMenu.Glance);

        // Weather. Another source of forecasts = one class and one AddWeatherSource line.
        services.AddWeatherSource<MeteoblueSource>(MeteoblueSource.Hosts);
        services.AddDeckService<WeatherService>();
        services.AddSingleton<PlaceSearch>();
        services.AddDeckAction<WeatherAction>("info.weather", "Weather", "Info", "The weather now, rain in the next hours, a day, wind, UV, humidity or sunset. Press opens Glance.", ActionPlacement.Screen, menu: DeckMenu.Glance);

        // Water
        services.AddDeckService<WaterService>();
        services.AddDeckAction<WaterAction>("water.drink", "Drink water", "Info", "A press adds a glass. Shows today's amount, the next drink, the day, the week or your streak.");
        services.AddDeckAction<WaterRemindersAction>("water.reminders", "Water reminders", "Info", "Turns the amber \"Drink\" frame on or off.");

        // AI usage (replaces the old Stream Dock plugin and its Node helper)
        services.AddSingleton(_ => new ClaudeUsageReader());
        services.AddDeckHttpClient<CopilotQuotaClient>(CopilotQuotaClient.Hosts);
        services.AddDeckService<AiUsageService>();
        services.AddDeckAction<AiUsageAction>("ai.usage", "AI usage", "Info", "Copilot requests or Claude Code tokens as a gauge.", ActionPlacement.Screen);

        // Toggl (replaces the old Stream Dock plugin)
        services.AddDeckHttpClient<TogglApi>(TogglApi.Host);
        services.AddDeckService<TogglService>();
        services.AddSingleton<TogglProjectOptions>();
        services.AddDeckAction<TogglSwitchAction>("toggl.switch", "Toggl project", "Toggl", "Stop the running entry and start this project.");
        services.AddDeckAction<TogglTimerAction>("toggl.timer", "Toggl timer", "Toggl", "The running timer, live. Press stops it or resumes the last one.");
        services.AddDeckAction<TogglKnobAction>("toggl.knob", "Toggl project picker", "Toggl", "Turn or press to open your projects on the screen, turn to pick one, press to start it.", ActionPlacement.Knob, menu: "toggl");

        // Menus: what a key, button or knob can open on the screen
        PopupMenuLook[] looks = [new(ChoiceMenu.List, "List"), new(ChoiceMenu.Dial, "Dial"), new(ChoiceMenu.Ring, "Ring")];
        services.AddPopupMenu<OwnMenu>(DeckMenu.Own, "Your own entries", "Anything a key can do: apps, websites, scripts, shortcuts, text, pages.", looks: looks);
        services.AddPopupMenu<PageKeysMenu>(DeckMenu.Keys, "The keys of a page", "What the page's keys do when pressed. It follows the page.", "layout-grid", looks: looks);
        services.AddPopupMenu<TogglMenu>("toggl", "Toggl projects", "Starts the project you choose.",
            "clock", "#e57cd8", typeof(TogglProjectOptions), looks: looks);
        services.AddPopupMenu<AppListMenu>("app", "App list", "A list that a connected app serves, e.g. its projects. What you pick is sent to the app.",
            "layers", "#38bdf8", null, looks: looks);
        services.AddPopupMenu<SongMenu>("media", "Songs", "Shows what is playing. Turn right for the next song, left for the previous one.", "music", "#4ade80");
        services.AddPopupMenu<CaptureMenu>("capture", "Capture", "Screenshot, GIF, MP4, read text and your ShareNot workflows.", "crop", "#a3e635", keyState: typeof(RecordingKeyState), entries: typeof(CaptureEntries), looks: looks);
        services.AddPopupMenu<LatestCaptureMenu>("latestCapture", "Latest capture", "Edit, copy or pin your newest ShareNot capture.", "image", "#a3e635", entries: typeof(LatestCaptureEntries), looks: looks);
        services.AddPopupMenu<PagesMenu>("pages", "Pages", "All pages of the deck. Goes to the one you choose.", "panels-top-left", PageEntries.Violet, entries: typeof(PageEntries), looks: looks);
        services.AddPopupMenu<GlanceMenu>(DeckMenu.Glance, "Glance", "Only shows things: your next train, the weather, the PC, Toggl and more. You choose the cards.", "glasses", "#38bdf8",
            looks: [new(GlanceMenu.All, "All cards, then one by one"), new(GlanceMenu.Single, "One card at a time")]);

        // Cards for Glance
        services.AddGlanceCard<DeparturesCard, DeparturesCardSettings>("departures", "Train and bus", "The next departures of one route.", "train-front", "#38bdf8");
        services.AddGlanceCard<WeatherCard, WeatherCardSettings>("weather", "Weather", "Now, the next rain and the next days.", "cloud-sun", "#38bdf8");
        services.AddGlanceCard<WaterCard, WaterCardSettings>("water", "Water", "What you drank today and when the next glass is due.", "glass-water", "#22b8cf");
        services.AddGlanceCard<TogglCard, TogglCardSettings>("toggl", "Toggl", "The running timer and today's hours.", "clock", "#e57cd8");
        services.AddGlanceCard<PcCard, PcCardSettings>("pc", "PC", "Processor, memory, graphics and temperature.", "cpu", "#34d399");
        services.AddGlanceCard<AiUsageCard, AiUsageCardSettings>("ai", "AI usage", "What is left of Claude Code or Copilot.", "sparkles", "#a78bfa");
        services.AddGlanceCard<CountdownCard, CountdownCardSettings>("countdown", "Countdown", "Days until a date.", "calendar-days", "#f59e0b");

        // What can be turned off as a whole. Something new that belongs to one of these needs to be named here too.
        services.AddIntegration("toggl", "Toggl", "Timer, projects and today's hours.", "clock", "#e57cd8",
            ["toggl.timer", "toggl.switch", "toggl.knob"], ["toggl"], ["toggl"], typeof(TogglService));
        services.AddIntegration("sharenot", "ShareNot", "Captures, recordings, reading text and workflows.", "crop", "#a3e635",
            ["sharenot.latest", "sharenot.use", "sharenot.text", "sharenot.workflow"], ["capture", "latestCapture"]);
        // Its service isn't named: volume keys and key groups can use it too, and it only starts when something does.
        services.AddIntegration("songs", "Songs", "The song that plays and the Songs menu.", "music", "#4ade80", ["media.nowPlaying"], ["media"]);
        services.AddIntegration("weather", "Weather", "The weather now and the next days.", "cloud-sun", "#38bdf8", ["info.weather"], cards: ["weather"], runs: typeof(WeatherService));
        services.AddIntegration("departures", "Trains and buses", "Your next departures.", "train-front", "#38bdf8", ["info.departure", WayHomeAction.Id], cards: ["departures"], runs: [typeof(DepartureService), typeof(WayHome)]);
        services.AddIntegration("water", "Water", "What you drink, and reminders.", "glass-water", "#22b8cf", ["water.drink", "water.reminders"], cards: ["water"], runs: typeof(WaterService));
        services.AddIntegration("ai", "AI usage", "What is left of Claude Code or Copilot.", "sparkles", "#a78bfa", ["ai.usage"], cards: ["ai"], runs: typeof(AiUsageService));

        return services;
    }

    /// <summary>Adds a place to get departures from. It shows up under "Data source" by its name; the first one is the default.</summary>
    public static IServiceCollection AddDepartureSource<TSource>(this IServiceCollection services, params string[] hosts) where TSource : class, IDepartureSource
    {
        services.AddDeckHttpClient<TSource>(hosts)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All });
        return services.AddSingleton<IDepartureSource>(sp => sp.GetRequiredService<TSource>());
    }

    /// <summary>Adds a place to get forecasts from. It shows up under "Data source" by its name; the first one is the default.</summary>
    public static IServiceCollection AddWeatherSource<TSource>(this IServiceCollection services, params string[] hosts) where TSource : class, IWeatherSource
    {
        services.AddDeckHttpClient<TSource>(hosts)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, AutomaticDecompression = System.Net.DecompressionMethods.All });
        return services.AddSingleton<IWeatherSource>(sp => sp.GetRequiredService<TSource>());
    }

    /// <summary>Adds a kind of card to the Glance menu. The editor makes its form from <typeparamref name="TSettings"/>.</summary>
    public static IServiceCollection AddGlanceCard<TCard, TSettings>(this IServiceCollection services, string id, string name, string description, string icon, string color)
        where TCard : GlanceCard<TSettings> where TSettings : class, new() =>
        services.AddSingleton(new GlanceCardKind(id, name, description, icon, Dockhand.Core.Rendering.KeyCanvas.Color(color), typeof(TCard), typeof(TSettings)));
}
