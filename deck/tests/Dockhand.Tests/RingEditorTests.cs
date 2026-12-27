using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rings;
using Dockhand.Editor;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>Editing menus as rings, their fans, and what opens them.</summary>
public sealed class RingEditorTests : EditorWindowTests
{
    private static RingInput Input(string text) => RingInput.TryParse(text, out var input) ? input.Value : throw new FormatException(text);

    /// <summary>Entries by name, with those of a fan in brackets.</summary>
    private static string Entries(EditorSession session, string menu) => string.Join(' ', (session.MenuOf(menu)!.Entries ?? [])
        .Select(e => (e.Title ?? e.Menu ?? e.Action) + (e.Fan is { } fan ? $"({string.Join(' ', fan.Select(f => f.Title ?? f.Action))})" : "")));

    private const string Tools = """
        { "startPage": "main", "pages": { "main": {}, "other": { "keys": [ { "action": "system.url" } ] } },
          "menus": { "Links": { "entries": [ { "action": "system.url", "title": "L" } ] },
                     "Tools": { "look": "ring", "entries": [ { "action": "system.url", "title": "A" }, { "title": "F", "fan": [ { "action": "system.url", "title": "x" }, { "action": "system.url", "title": "y" } ] }, { "action": "system.url", "title": "B" }, { "title": "G", "fan": [] } ] } } }
        """;

    [Fact]
    public void Entries_move_into_fans_and_out_of_them()
    {
        using var session = Session(Tools);
        session.EditMenu("Tools");
        void Move(EntryPlace from, EntryPlace before, string result)
        {
            session.MoveEntry("Tools", from, before);
            Assert.Equal(result, Entries(session, "Tools"));
        }
        Assert.Equal("A F(x y) B G()", Entries(session, "Tools"));
        Move(new(0), new(1, 1), "F(x A y) B G()");
        Move(new(0, 0), new(int.MaxValue), "F(A y) B G() x");
        Move(new(1), new(0, 2), "F(A y) G(B) x");
        Move(new(1), new(0, 1), "F(A y) G(B) x"); // nor into itself
        Move(new(0), new(0, 1), "G(B) F(A y) x"); // a fan goes beside another one, not into it
        Move(new(1), new(0), "F(A y) G(B) x");
        Assert.Equal(new EntryPlace(1, 1), session.MoveEntry("Tools", new(2), new(0), follow: new(1, 0))); // what is open stays open
        session.Undo();
        Assert.Equal("F(A y) G(B) x", Entries(session, "Tools"));

        Assert.Equal(new EntryPlace(1, 1), session.AddEntry("Tools", new(9, 1), new Slot { Action = "system.text" }));
        Assert.Equal(new EntryPlace(2), session.AddEntry("Tools", new(0, 1), new Slot { Title = "H", Fan = [] }));
        Assert.Equal("F(A y) G(B system.text) H() x", Entries(session, "Tools"));

        session.FillFan(1);
        Assert.Equal(1, session.FillingFan);
        session.ChangeEntries("Tools", l => l.RemoveAt(1));
        Assert.Equal(-1, session.FillingFan);
    }

    [Fact]
    public void A_program_has_one_menu_and_the_ready_made_ones_stay()
    {
        using var session = Session(Tools);
        session.SetMenuApps("Tools", ["CODE.exe", "Rider", "rider.exe"]);
        Assert.Equal(["CODE.exe", "Rider"], session.MenuOf("Tools")!.Apps);
        Assert.Equal(["Cursor"], session.MenuOf("Code")!.Apps);
        Assert.Equal("Tools", session.Document.Profile.InPlaceOf("Everywhere", "code"));
        Assert.Throws<InvalidOperationException>(() => session.DeleteMenu("Everywhere"));
        session.Undo();
        Assert.Equal(["Code", "Cursor"], session.MenuOf("Code")!.Apps);
    }

    [Fact]
    public void Entries_follow_a_rename_and_a_delete()
    {
        using var session = Session(Tools);
        session.ChangeEntries("Tools", l =>
        {
            l.Add(new Slot { Menu = "Links" });
            l[1].Fan!.Add(new Slot { Menu = "Links" });
            l[1].Fan![0] = new Slot { Action = "deck.page", Title = "x", Settings = System.Text.Json.JsonSerializer.SerializeToElement(new { page = "other" }) };
        });
        session.ChangeMenu("Music", m => m with { Show = DeckMenu.Keys, Source = "other" });
        session.Document.RenamePage("other", "tools");
        session.Document.RenameMenu("Links", "Sites");
        Assert.Equal("tools", session.MenuOf("Music")!.Source);
        Assert.Equal("tools", session.EntryAt("Tools", new(0, 1))!.Settings!.Value.GetProperty("page").GetString());
        Assert.Equal(("Sites", "Sites"), (session.EntryAt("Tools", new(4))!.Menu, session.EntryAt("Tools", new(2, 1))!.Menu));
        session.Document.DeletePage("tools");
        session.Document.DeleteMenu("Sites");
        Assert.Null(session.MenuOf("Music")!.Source);
        Assert.Equal("A F(x y) B G()", Entries(session, "Tools"));
    }

    [Theory]
    [InlineData("LeftClick", "needed for clicking")]
    [InlineData("Shift+A", "for typing")]
    [InlineData("Space", "for typing")]
    [InlineData("Ctrl+Alt+Space", "already")]
    [InlineData("MiddleClick", "already")]
    [InlineData("Ctrl+Alt+D", "on-screen deck")]
    [InlineData("Ctrl+LeftClick", null)]
    [InlineData("BackClick", null)]
    [InlineData("F13", null)]
    [InlineData("Win+Alt+R", null)]
    public void Only_what_is_free_can_open_it(string input, string? why)
    {
        using var session = Session(Plain);
        var no = session.SetOpener("Songs", -1, Input(input));
        if (why is null)
            Assert.Null(no);
        else
            Assert.Contains(why, no);
        Assert.Equal(why is null ? 1 : 0, session.MenuOf("Songs")!.OpenWith?.Count ?? 0);
    }

    [Fact]
    public Task Fans_are_filled_and_sorted_in_the_same_list() => WithWindow(Session(Plain), async d =>
    {
        await d.Click("ShelfMenus");
        await d.Click("Tile_Menu_Code");
        Assert.Equal("Code", d.Session.EditingMenu);
        Assert.False(d.Session.Document.Dirty);
        d.Shot("ring-editor.png");
        string Now() => Entries(d.Session, "Code");
        Assert.Contains("Git(Commit Push Pull Stash)", Now());

        // The picture leads to an entry: to the right is the third of eight, Git is at the bottom.
        var picture = d.Find<Image>("MenuPreview");
        async Task ClickOn(float x, float y)
        {
            d.Find<Image>("MenuPreview").BringIntoView();
            await d.Settle();
            var at = d.At(picture, 0.5 + x / 400, 0.5 + y / 400);
            d.Window.MouseDown(at, MouseButton.Left);
            d.Window.MouseUp(at, MouseButton.Left);
            await d.Settle();
        }
        await ClickOn(87, 0);
        Assert.Equal("Find", d.Find<TextBox>("Field_label").Text);
        await ClickOn(0, 87);
        Assert.Equal("Git", d.Find<TextBox>("Field_label").Text);
        await ClickOn(-22, 153);
        Assert.Equal("Push", d.Find<TextBox>("Field_label").Text);
        d.Shot("ring-editor-readme.png");
        d.Find<TextBox>("Field_label").Text = "Send";
        await d.Settle();
        Assert.Contains("Git(Commit Send Pull Stash)", Now());
        d.Shot("ring-editor-fan.png");

        // The fan takes the tiles that are clicked, until it is told not to.
        d.Find<Button>("FillFan_4").BringIntoView();
        await d.Settle();
        await d.Click("FillFan_4");
        await d.Click("Tile_Action_system.url");
        Assert.Contains("Stash system.url)", Now());
        d.Shot("ring-editor-filling.png");
        d.Find<Button>("FillFan_4").BringIntoView();
        await d.Settle();
        await d.Click("FillFan_4");
        await d.Click("Tile_Action_system.text");
        Assert.EndsWith("Debug system.text", Now());
        Assert.True(d.Find<TextBlock>("MenuOverflow").IsVisible); // nine

        // Dragged into the fan, and out of it with its grip.
        d.Find<Button>("Grip_5").BringIntoView();
        await d.Settle();
        await d.Drag("Tile_Action_system.hotkey", d.At(d.Find<Button>("Grip_5"), 0.5, 0.1));
        Assert.Contains("Git(system.hotkey Commit", Now());
        d.Find<Button>("Entry_4").BringIntoView();
        await d.Settle();
        var (grip, to) = (d.At(d.Find<Button>("Grip_5")), d.At(d.Find<Button>("Grip_4"), 0.5, 0.1));
        d.Window.MouseDown(grip, MouseButton.Left);
        d.Window.MouseMove(grip - new Vector(0, 12));
        d.Window.MouseMove(to);
        d.Window.MouseUp(to, MouseButton.Left);
        await d.Settle();
        Assert.Contains("Terminal system.hotkey Git(Commit", Now());

        // The arrow keys stay within the fan.
        d.Find<Button>("Grip_6").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up });
        await d.Settle();
        Assert.Contains("Git(Commit Send", Now());
        d.Find<Button>("Grip_6").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down });
        await d.Settle();
        Assert.Contains("Git(Send Commit", Now());

        d.Find<Button>("ResetEntries").BringIntoView();
        await d.Settle();
        await d.Click("ResetEntries");
        Assert.Equal(DeckMenu.KeyOf(ReadyMadeMenus.Get("code")), DeckMenu.KeyOf(d.Session.MenuOf("Code")));

        // The same menu in the other looks.
        d.Find<Button>("MenuLook_list").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await d.Settle();
        Assert.Equal("list", d.Session.MenuOf("Code")!.Look);
        d.Shot("ring-editor-as-list.png");
    });

    [Fact]
    public Task Shortcuts_and_mouse_buttons_are_recorded() => WithWindow(Session(Plain), async d =>
    {
        MenuTrigger[] Now() => [.. d.Session.MenuOf("Everywhere")!.OpenWith ?? []];
        async Task Show(string name)
        {
            d.Window.GetVisual<Avalonia.Controls.Control>(name).BringIntoView();
            await d.Settle();
        }
        d.Session.EditMenu("Everywhere");
        await d.Settle();
        await Show("AddOpener");
        d.Shot("ring-opening.png");
        await d.Click("AddOpener");
        await Show("OpenerRecorder");
        var box = d.At(d.Find<Border>("OpenerRecorder"));
        d.Window.MouseDown(box, MouseButton.Left); // refused, and it goes on waiting
        d.Window.MouseUp(box, MouseButton.Left);
        await d.Settle();
        Assert.Contains("needed for clicking", d.Find<TextBlock>("OpenerText").Text);
        d.Window.MouseDown(box, MouseButton.Right, RawInputModifiers.Control);
        d.Window.MouseUp(box, MouseButton.Right, RawInputModifiers.Control);
        await d.Settle();
        Assert.Equal(("Ctrl+RightClick", MenuTrigger.Hold), (Now()[2].Input, Now()[2].How));

        d.Find<ComboBox>("OpenerHow_2").SelectedIndex = 2;
        await d.Settle();
        Assert.Equal(MenuTrigger.Double, Now()[2].How);
        d.Find<CheckBox>("OpenerFull_2").IsChecked = true;
        await d.Settle();
        Assert.True(Now()[2].InFullScreen);

        await Show("ChangeOpener_2");
        await d.Click("ChangeOpener_2");
        d.Window.KeyPress(Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        await d.Settle();
        Assert.Equal("Ctrl+Shift+Z", Now()[2].Input);
        await Show("RemoveOpener_2");
        await d.Click("RemoveOpener_2");
        Assert.Equal(2, Now().Length);

        // A menu for certain programs says how it opens there.
        d.Session.EditMenu("Songs");
        await d.Settle();
        await Show("AddMenuApps");
        await d.Click("AddMenuApps");
        await Show("MenuAppName");
        d.Find<TextBox>("MenuAppName").Text = "vlc";
        d.Find<TextBox>("MenuAppName").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await d.Settle();
        Assert.Equal(["vlc"], d.Session.MenuOf("Songs")!.Apps);
        await Show("EditEverywhere");
        d.Shot("ring-opening-apps.png");
        await d.Click("EditEverywhere");
        Assert.Equal("Everywhere", d.Session.EditingMenu);
    });
}

internal static class RingEditorTestExtensions
{
    public static T GetVisual<T>(this Window window, string name) where T : Avalonia.Controls.Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window).OfType<T>().First(c => c.Name == name);
}
