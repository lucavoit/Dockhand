#pragma warning disable CS0618 // Bitmap.Save(string): the simple overload is enough for test screenshots
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Dockhand.Core.Configuration;
using Dockhand.Editor;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>The Integrations page of the settings, and the editor while something is off.</summary>
public sealed class IntegrationsEditorTests : EditorWindowTests
{
    private const string Profile = """
        { "pages": { "main": { "keys": [ { "action": "toggl.timer" }, { "action": "info.clock" } ], "knobs": [ { "action": "toggl.knob" } ] },
            "Work": { "keys": [ { "action": "toggl.switch" } ] } },
          "menus": { "Mine": { "show": "own", "entries": [ { "action": "toggl.switch", "title": "Project" }, { "action": "system.url", "title": "Site" } ] } } }
        """;

    private static async Task<(SettingsWindow Settings, Func<string, Task> Flip)> Open(Driver d)
    {
        var settings = new SettingsWindow(d.Session);
        settings.Show(d.Window);
        settings.Show(SettingsTab.Apps);
        await d.Settle();
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is { Length: > 0 } output)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            settings.CaptureRenderedFrame()!.Save(Path.Combine(output, "settings-integrations.png"));
        }
        return (settings, async id =>
        {
            var toggle = settings.GetLogicalDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "Switch_" + id);
            toggle.IsChecked = toggle.IsChecked != true;
            await d.Settle();
        });
    }

    private static TurnOffDialog? Popup(Window settings) => settings.OwnedWindows.OfType<TurnOffDialog>().SingleOrDefault();

    private static async Task Choose(Driver d, Window settings, string button)
    {
        Popup(settings)!.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await d.Settle();
    }

    private static List<string?> Texts(ILogical root) => [.. root.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text)];

    [Fact]
    public Task The_popup_names_the_places_and_can_keep_them_dimmed() => WithWindow(Session(Profile), async d =>
    {
        var (settings, flip) = await Open(d);
        await flip("toggl");
        var texts = Texts(Popup(settings)!);
        Assert.Contains("It is used in 3 places:", texts);
        Assert.Contains("Key 1, Left knob", texts);
        Assert.Contains("Work", texts);
        Assert.Null(d.Session.Document.Profile.Off); // nothing happens before the answer

        var before = d.Session.KeyImage(0);
        await Choose(d, settings, "KeepDimmed");
        Assert.Null(Popup(settings));
        Assert.Equal(["toggl"], d.Session.Document.Profile.Off!);
        Assert.Equal("toggl.timer", d.Session.SlotOf(Control.Key(0))!.Action);
        Assert.NotEqual(before, d.Session.KeyImage(0));

        await flip("toggl"); // on again, without a question
        Assert.Null(Popup(settings));
        Assert.Null(d.Session.Document.Profile.Off);
        Assert.Equal(before, d.Session.KeyImage(0));
        settings.Close();
    });

    [Fact]
    public Task The_popup_can_remove_them_and_one_undo_brings_all_back() => WithWindow(Session(Profile), async d =>
    {
        var (settings, flip) = await Open(d);
        await flip("toggl");
        await Choose(d, settings, "RemoveUses");
        settings.Close();
        Assert.Null(d.Session.SlotOf(Control.Key(0)));
        Assert.Null(d.Session.SlotOf(Control.Knob(0)));
        Assert.Empty(d.Session.Document.Profile.Pages["Work"].Keys);
        Assert.Equal("info.clock", d.Session.SlotOf(Control.Key(1))!.Action);
        Assert.Equal(2, d.Session.MenuOf("Mine")!.Entries!.Count);

        d.Session.Undo();
        Assert.Null(d.Session.Document.Profile.Off);
        Assert.Equal("toggl.timer", d.Session.SlotOf(Control.Key(0))!.Action);
        Assert.Equal("toggl.switch", d.Session.Document.Profile.Pages["Work"].Keys[0]!.Action);
    });

    [Fact]
    public Task Cancel_leaves_it_on_and_what_isnt_used_goes_off_without_a_question() => WithWindow(Session(Profile), async d =>
    {
        var (settings, flip) = await Open(d);
        await flip("toggl");
        await Choose(d, settings, "CancelOff");
        Assert.Null(d.Session.Document.Profile.Off);
        Assert.True(settings.GetLogicalDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "Switch_toggl").IsChecked);

        await flip("water");
        Assert.Null(Popup(settings));
        Assert.Equal(["water"], d.Session.Document.Profile.Off!);
        settings.Close();
    });

    [Fact]
    public Task A_connected_app_has_a_switch_too_even_while_Dockhand_isnt_running() =>
        WithWindow(Session("""{ "pages": { "main": { "keys": [ { "action": "app.desk.scene" } ] } } }""", app: true), async d =>
        {
            Assert.Contains(d.Session.Catalog.Registry.Offered, r => r.AppId == "desk");
            var scene = d.Session.Catalog.Registry.All.First(r => r.AppId == "desk").Id;
            var (settings, flip) = await Open(d);
            for (var i = 0; i < 100 && !settings.GetLogicalDescendants().OfType<ToggleSwitch>().Any(t => t.Name == "Switch_app:desk"); i++)
                await d.Settle();
            await flip("app:desk");
            if (Popup(settings) is not null)
                await Choose(d, settings, "KeepDimmed");
            settings.Close();
            Assert.Equal(["app:desk"], d.Session.Document.Profile.Off!);
            Assert.True(d.Session.Integrations.IsActionOff(scene));
            Assert.DoesNotContain(d.Session.Catalog.Registry.Offered, r => r.AppId == "desk");
            Assert.Empty(d.Session.UnusedAppLists);
        });

    [Fact]
    public Task Closing_the_editor_while_it_asks_for_the_apps_is_fine() => HeadlessApp.Session.Dispatch(async () =>
    {
        var session = Session(Profile, app: true);
        var settings = new SettingsWindow(session);
        settings.Show(SettingsTab.Apps); // asks the deck, which isn't there
        session.Dispose();
        for (var i = 0; i < 60; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(25);
        }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task The_editor_hides_what_is_off_and_offers_to_turn_it_on() => WithWindow(Session(Profile.Replace("{ \"pages\"", "{ \"off\": [ \"toggl\" ], \"pages\"")), async d =>
    {
        Assert.DoesNotContain(d.Tiles, t => t.Name!.Contains("toggl."));
        d.Session.Select(Control.Key(0));
        await d.Settle();
        Assert.NotNull(d.Try<Border>("OffNote"));

        d.Session.EditMenu("Mine");
        await d.Settle();
        Assert.Contains("Left out, Toggl is off", Texts(d.Window));
        Assert.DoesNotContain("Toggl project", d.Session.Catalog.ForMenus.Select(a => a.DisplayName));
        d.Session.CloseMenu();
        d.Session.Select(Control.Key(1));
        await d.Click("ShelfActions");
        d.Find<TextBox>("ShelfSearch").Text = "toggl";
        await d.Settle();
        await d.Click("ShelfTurnOn_toggl");
        Assert.Null(d.Session.Document.Profile.Off);
        Assert.Contains(d.Tiles, t => t.Name!.Contains("toggl."));
    });
}
