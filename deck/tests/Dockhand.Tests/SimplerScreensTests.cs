using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rendering;
using Dockhand.Core.Rings;
using Dockhand.Device;
using Dockhand.Editor;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>The screens that ask less at once: a menu's page, the menus for a double press, groups, icons and pads.</summary>
public sealed class SimplerScreensTests : EditorWindowTests
{
    private const string Own = """{ "startPage": "main", "pages": { "main": { "keys": [ { "action": "system.url", "settings": { "icon": "rocket" } }, { "action": "info.clock" }, { "action": "deck.multi" } ] }, "work": {} } }""";

    private static async Task Press(Driver d, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        d.Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        await d.Settle();
    }

    [Fact]
    public Task A_fan_shows_its_entries_when_it_is_opened() => WithWindow(Session(Own), async d =>
    {
        d.Session.EditMenu("Code");
        await d.Settle();
        int Rows() => d.Find<StackPanel>("MenuEntries").Children.OfType<Grid>().Count();
        Assert.Equal(8, Rows());
        await d.Click("Fan_4"); // Git, with four entries and the row to add one
        Assert.Equal(13, Rows());
        Assert.False(d.Session.Document.Dirty);

        // It stays open when it moves.
        await d.Click("Entry_4");
        d.Find<Button>("Grip_4").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up });
        await d.Settle();
        Assert.Equal(3, d.Session.OpenFan);
        Assert.Equal(13, Rows());
        await d.Click("Fan_3");
        Assert.Equal(8, Rows());

        // A new fan is open and takes the tiles that are clicked; closing it ends that.
        await d.Click("AddEntry");
        Assert.True(d.Find<Button>("AddFan").IsEffectivelyVisible);
        await d.Click("AddFan");
        Assert.Equal((8, 8), (d.Session.FillingFan, d.Session.OpenFan));
        await d.Click("Tile_Action_system.url");
        Assert.Equal(["system.url"], d.Session.EntriesOf("Code")[8].Fan!.Select(e => e.Action));
        await d.Click("Fan_8");
        Assert.Equal(-1, d.Session.FillingFan);
        await d.Click("Tile_Action_system.url");
        Assert.Equal("system.url", d.Session.EntriesOf("Code")[9].Action);
    });

    [Fact]
    public Task Every_way_to_open_a_menu_can_be_removed_from_its_list() => WithWindow(Session(Own), async d =>
    {
        var s = d.Session;
        s.SetExtraMenu(Control.Key(0), ControlRow.Double, "Songs");
        s.SetMenu(Control.Key(3), "Songs");
        s.Select(Control.Key(1));
        s.EditMenu("Songs");
        await d.Settle();
        Assert.Contains("double press", (string)d.Find<Button>("OpenedBy_0").Content!);
        await d.Click("AddOpening");
        await d.Click("OpenWithSelected");
        Assert.Equal(3, s.Document.OpenersOf("Songs").Count);
        await d.Click("RemoveOpenedBy_0");
        Assert.Equal(("system.url", null), (s.SlotOf(Control.Key(0))!.Action, s.SlotOf(Control.Key(0))!.Double));
        await d.Click("RemoveOpenedBy_1");
        Assert.Null(s.SlotOf(Control.Key(3))); // it did nothing else
        await d.Click("RemoveOpenedBy_0");
        Assert.Equal("info.clock", s.SlotOf(Control.Key(1))!.Action);
        Assert.Empty(s.Document.OpenersOf("Songs"));

        // What a new shortcut costs is shown right away, and hidden by a click.
        await d.Click("AddOpener");
        await Press(d, Key.F13);
        Assert.Equal("F13", s.MenuOf("Songs")!.OpenWith!.Single().Input);
        Assert.NotNull(d.Try<Button>("ChangeOpener_0"));
        await d.Click("Opener_0");
        Assert.Null(d.Try<Button>("ChangeOpener_0"));

        await d.Click("AddMenuApps");
        d.Find<TextBox>("MenuAppName").Text = "vlc";
        d.Find<TextBox>("MenuAppName").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await d.Settle();
        Assert.Equal(["vlc"], s.MenuOf("Songs")!.Apps!);
        await d.Click("RemoveMenuApps");
        Assert.Null(s.MenuOf("Songs")!.Apps);
        Assert.Null(d.Try<Button>("RemoveMenuApps"));
    });

    [Fact]
    public Task The_look_of_a_menu_says_what_is_set() => WithWindow(Session(Own), async d =>
    {
        d.Session.EditMenu("Code");
        await d.Settle();
        string Says() => d.Find<TextBlock>("Summary_menu-look").Text!;
        Assert.Equal("Ring, at the mouse pointer", Says());
        await d.Click("MenuAt_" + DeckMenu.AtCenter);
        Assert.Equal("Ring, in the middle of the screen", Says());
        await d.Click("MenuLook_dial");
        Assert.StartsWith("Dial, turned with the big knob", Says());
        await d.Click("MenuFace"); // the icon beside the name leads there
        Assert.True(d.Find<StackPanel>("MenuFaceFields").IsEffectivelyVisible);
        await d.Click("Fold_menu-look");
    });

    [Fact]
    public Task Menus_for_a_double_press_are_behind_one_tile() => WithWindow(Session(Own), async d =>
    {
        d.Session.OpenRow(ControlRow.Double);
        await d.Settle();
        Assert.False(d.Find<Button>("Pick_menu_Songs").IsEffectivelyVisible);
        await d.Click("Pick_menu");
        Assert.True(d.Find<Button>("Pick_menu_Songs").IsEffectivelyVisible);
        Assert.False(d.Find<Button>("Pick_system.url").IsEffectivelyVisible);
        await d.Click("BackToActions");
        Assert.True(d.Find<Button>("Pick_system.url").IsEffectivelyVisible);
        await d.Click("Pick_menu_Songs");
        Assert.Equal("Songs", d.Session.SlotOf(Control.Key(0))!.Double!.Menu);
    });

    [Fact]
    public Task Rare_settings_of_an_action_in_a_list_are_folded() => WithWindow(Session(Own), async d =>
    {
        var s = d.Session;
        s.SetSettings(Control.Key(2), JsonDocument.Parse("""{ "steps": [ { "action": "system.launch", "settings": { "path": "code" } } ] }""").RootElement.Clone());
        s.Select(Control.Key(2));
        await d.Settle();
        await d.Click("Step_steps_0");
        Assert.True(d.Find<TextBox>("Field_path").IsEffectivelyVisible);
        Assert.False(d.Find<TextBox>("Field_arguments").IsEffectivelyVisible);
        Assert.Contains("Arguments", d.Find<TextBlock>("Summary_step-more").Text);
        await d.Click("Fold_step-more");
        d.Find<TextBox>("Field_arguments").Text = "-n";
        await d.Settle();
        Assert.Contains("-n", s.SlotOf(Control.Key(2))!.Settings!.Value.GetRawText());
        await d.Click("Fold_step-more");
        Assert.Equal("As usual", d.Find<TextBlock>("Summary_multi-look").Text);
    });

    [Fact]
    public Task A_group_asks_once_what_its_keys_show() => WithWindow(Session(Own), async d =>
    {
        d.Session.CreateGroup(0, 3, 1);
        await d.Settle();
        await d.Click("Signs_both");
        Assert.Equal(GroupLayouts.Both, d.Session.GroupOf(0)!.Indicator);
        var own = d.Find<ComboBox>("KeySign");
        Assert.False(own.IsEffectivelyVisible);
        own.SelectedIndex = 1;
        await d.Settle();
        Assert.Equal(GroupLayouts.Off, d.Session.SlotOf(Control.Key(0))!.Indicator);
        Assert.Equal(GroupLayouts.Both, d.Session.GroupOf(0)!.Indicator);
    });

    [Fact]
    public void Suggested_icons_exist()
    {
        Assert.Equal(IconSuggestions.CommonNames, IconSuggestions.Common.Select(e => e.Name));
        Assert.Equal(IconSuggestions.BrandNames.Select(n => IconLibrary.BrandPrefix + n), IconSuggestions.Brands.Select(e => e.Name));
        var profile = ProfileJson.Parse("""{ "pages": { "main": { "keys": [ { "action": "system.url", "settings": { "icon": "rocket" } }, { "action": "system.url", "settings": { "icon": "brand:spotify" }, "double": { "action": "system.url", "icon": "rocket" } }, { "action": "system.url", "settings": { "icon": "C:\\mine.png" } } ] } } }""");
        Assert.Equal(["rocket", "brand:spotify"], IconSuggestions.OnDeck(profile).Select(e => e.Name));
    }

    [Fact]
    public Task The_icon_picker_starts_with_likely_icons_and_searches_all() => WithWindow(Session(Own), async d =>
    {
        await d.Settle();
        var choose = d.Find<Button>("ChooseIcon");
        choose.BringIntoView();
        await d.Settle();
        var flyout = (Flyout)choose.Flyout!;
        flyout.ShowAt(choose);
        await d.Settle();
        var body = (StackPanel)flyout.Content!;
        List<string> Icons() => [.. body.GetLogicalDescendants().OfType<Button>().Select(b => b.Name).OfType<string>().Where(n => n.StartsWith("Icon_"))];
        Assert.Equal("Icon_rocket", Icons()[0]);
        Assert.Contains("Icon_mic", Icons());
        Assert.Contains("Icon_brand:spotify", Icons());
        var search = body.Children.OfType<TextBox>().Single();
        search.Text = "github";
        await d.Settle();
        Assert.Contains("Icon_brand:github", Icons()); // brands need no tab of their own
        search.Text = "qqqq";
        await d.Settle();
        Assert.Empty(Icons());
        search.Text = "music";
        await d.Settle();
        body.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "Icon_music").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await d.Settle();
        Assert.Equal("music", d.Session.SlotOf(Control.Key(0))!.Settings!.Value.GetProperty("icon").GetString());
    });

    [Fact]
    public Task A_pad_is_recorded_in_one_go() => WithWindow(Session(Own), async d =>
    {
        var s = d.Session;
        string?[] Chords() => [.. s.PadInputs.Select(i => s.ChordOf(i.Control, i.Kind))];
        string Label(int key) => ((TextBlock)d.Find<Border>("PadKey" + key).Child!).Text!;
        s.AddPad();
        await d.Settle();
        Assert.Contains("No shortcut", Label(0));
        await d.Click("PadSize_other");
        s.SetPadShape(1, 3, 1);
        await d.Settle();

        await d.Click("RecordPad");
        Assert.Equal("Press key 1 on your pad", d.Find<TextBlock>("RecordWhat").Text);
        Assert.Equal("Press it", Label(0));
        await Press(d, Key.LeftCtrl, RawInputModifiers.Control); // waits for the key itself
        await Press(d, Key.A); // the keyboard needs it
        Assert.Contains("your keyboard needs too", d.Find<TextBlock>("RecordProblem").Text);
        Assert.Equal(0, s.Recording);
        await Press(d, Key.F13);
        await Press(d, Key.F13); // held, so it repeats
        Assert.Equal((1, Control.Key(1)), (s.Recording, s.Selected));
        Assert.False(d.Find<TextBlock>("RecordProblem").IsVisible);
        await Press(d, Key.Z, RawInputModifiers.Control | RawInputModifiers.Alt);
        Assert.Contains("already belongs to key 1", s.Record("F13"));
        await d.Click("RecordSkip");
        Assert.Equal("Turn knob 1 to the left", d.Find<TextBlock>("RecordWhat").Text);
        await Press(d, Key.F14);
        await d.Click("RecordStop");
        Assert.Equal(["F13", "Ctrl+Alt+Z", null, "F14", null, null], Chords());
        Assert.Equal("Record the rest", d.Find<Button>("RecordPad").Content);
        d.Shot("pad-recording.png");

        // It goes on where something is missing, and ends by itself.
        await d.Click("RecordPad");
        Assert.Equal(Control.Key(2), s.Selected);
        foreach (var key in new[] { Key.F15, Key.F16, Key.F17 })
            await Press(d, key);
        Assert.Equal(["F13", "Ctrl+Alt+Z", "F15", "F14", "F16", "F17"], Chords());
        Assert.Equal(-1, s.Recording);
        Assert.Contains("all shortcuts are known", d.Find<TextBlock>("Summary_pad").Text);

        // Again: what the keys do stays, and Undo brings the shortcuts back.
        s.SetAction(Control.Key(0), "system.url");
        await d.Settle();
        await d.Click("RecordPad");
        Assert.All(Chords(), Assert.Null);
        Assert.Equal("system.url", s.SlotOf(Control.Key(0))!.Action);
        await Press(d, Key.Escape);
        Assert.Equal(-1, s.Recording);
        s.Undo();
        Assert.Equal("F13", Chords()[0]);

        // Selecting another key ends it.
        s.SetChord(Control.Key(0), InputBinding.Press, null);
        await d.Click("RecordPad");
        s.Select(Control.Key(1));
        Assert.Equal(-1, s.Recording);
        await d.Click("PadSize_3x3");
        Assert.Equal((3, 3, 0), (s.PadShape!.Rows, s.PadShape.Columns, s.PadShape.Knobs));
    });
}
