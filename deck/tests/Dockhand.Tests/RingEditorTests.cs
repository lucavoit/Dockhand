using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rings;
using Dockhand.Editor;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>Designing the ring at the mouse pointer in the editor.</summary>
public sealed class RingEditorTests : EditorWindowTests
{
    private static RingInput Input(string text) => RingInput.TryParse(text, out var input) ? input.Value : throw new FormatException(text);

    private static string[] Names(EditorSession session) => [.. session.RingItems.Select(s => s.Name ?? s.Action)];

    [Fact]
    public void Slices_are_added_sorted_hidden_and_removed_within_the_limits()
    {
        using var session = Session(Plain);
        session.SelectRing();
        Assert.Equal(AppRing.Everywhere, session.AppRing.Kind);
        Assert.Equal(8, session.RingItems.Count);
        Assert.Contains("full", session.AddToRing(new RingSlice { Action = "system.url" }));

        session.ChangeRingItems(l => l[1].Hidden = true); // makes room for one
        Assert.Null(session.AddToRing(new RingSlice { Action = "system.url" }, 0));
        Assert.Equal((0, "system.url"), (session.RingItem, session.RingItems[0].Action));
        Assert.Contains("key of its own", session.WhyNotAfterRoom());

        session.ChangeRingItems(l => (l[0], l[3]) = (l[3], l[0]));
        Assert.Equal(3, session.RingItem); // what is open stays open when it moves

        while (session.CanTakeRingItem(0))
            session.ChangeRingItems(l => l.RemoveAt(0));
        Assert.Equal(3, session.RingItems.Count(s => !s.Hidden));
    }

    [Fact]
    public void Fans_hold_up_to_six_and_undo_leads_back_to_the_ring()
    {
        using var session = Session(Plain);
        session.SelectRing(1);
        session.ChangeRingItems(l => l.RemoveRange(4, l.Count - 4));
        Assert.Null(session.AddRingFan());
        Assert.Equal(4, session.RingFan);
        for (var i = 0; i < RingSettings.MaxFan; i++)
            Assert.Null(session.AddToRing(new RingSlice { Action = "system.url", Name = "Site " + i }));
        Assert.Contains("full", session.AddToRing(new RingSlice { Action = "system.url" }));
        Assert.NotNull(session.AddRingFan()); // one level only

        session.SelectPage("main");
        Assert.False(session.OnRing);
        session.Undo();
        Assert.True(session.OnRing);
        Assert.Equal((1, 5), (session.RingIndex, session.AppRing.Slices[4].Fan!.Count));
        while (session.AppRing.Slices.Count > 4)
            session.Undo(); // the fan that is open goes away
        Assert.Equal(-1, session.RingFan);
    }

    [Fact]
    public void Rings_belong_to_programs_and_the_ready_made_ones_stay()
    {
        using var session = Session(Plain);
        session.SelectRing();
        var ready = session.Ring.Rings.Count;
        session.DeleteAppRing();
        Assert.Equal(ready, session.Ring.Rings.Count);

        session.AddAppRing();
        Assert.Equal(ready, session.RingIndex);
        session.SetRingApps(["CODE.exe", "Rider", "rider.exe"]);
        Assert.Equal(["CODE.exe", "Rider"], session.AppRing.Apps);
        Assert.Same(session.AppRing, session.Ring.For("Code"));
        Assert.DoesNotContain(session.Ring.Rings.First(r => r.Kind == AppRing.Code).Apps!, a => a.StartsWith("Code", StringComparison.OrdinalIgnoreCase));

        session.ChangeAppRing(r => r.Slices[0].Name = "Changed"); // a copy, not the same slices
        Assert.NotEqual("Changed", session.Ring.Rings[0].Slices[0].Name);
        session.DeleteAppRing();
        Assert.Equal(ready, session.Ring.Rings.Count);
        session.SaveIfDirty();
        Assert.Equal(ready, ProfileJson.Parse(File.ReadAllText(session.Paths.ProfilePath)).Ring!.Rings.Count);
    }

    [Fact]
    public void Pages_and_menus_on_the_ring_follow_a_rename_and_a_delete()
    {
        using var session = Session("""
            { "startPage": "main", "pages": { "main": {}, "other": { "keys": [ { "action": "system.url" } ] } },
              "menus": { "Links": { "show": "own", "entries": [ { "action": "system.url" } ] } } }
            """);
        session.SelectRing();
        session.ChangeRingItems(l =>
        {
            l.RemoveRange(4, 4);
            l.Add(new RingSlice { Menu = "Links" });
            l[0].Action = "deck.page";
            l[0].Settings = System.Text.Json.JsonSerializer.SerializeToElement(new { page = "other" });
        });
        session.Ring.Rings[1].Page = "other";
        session.Document.RenamePage("other", "tools");
        session.Document.RenameMenu("Links", "Sites");
        Assert.Equal("tools", session.Ring.Rings[1].Page);
        Assert.Equal("tools", session.RingItems[0].Settings!.Value.GetProperty("page").GetString());
        Assert.Equal("Sites", session.RingItems[4].Menu);
        session.Document.DeletePage("tools");
        session.Document.DeleteMenu("Sites");
        Assert.Null(session.Ring.Rings[1].Page);
        Assert.Equal(4, session.RingItems.Count);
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
        session.SelectRing();
        var no = session.SetOpener(-1, Input(input));
        if (why is null)
            Assert.Null(no);
        else
            Assert.Contains(why, no);
        Assert.Equal(why is null ? 3 : 2, session.Ring.Open!.Count);
    }

    [Fact]
    public Task The_window_shows_the_ring_and_takes_tiles_and_clicks() => WithWindow(Session(Plain), async d =>
    {
        await d.Click("RingTab");
        Assert.Equal(8, d.Find<StackPanel>("RingItems").Children.OfType<Grid>().Count());
        await d.Click("RingTab_1");
        Assert.Equal(AppRing.Code, d.Session.AppRing.Kind);
        d.Shot("ring-editor.png");

        // A click on the picture opens the slice there; to the right is the third of eight.
        var picture = d.Find<Image>("RingPicture");
        Point On(float x, float y) => d.At(picture, 0.5 + x / 400, 0.5 + y / 400);
        async Task ClickAt(Point at)
        {
            d.Window.MouseMove(at);
            d.Window.MouseDown(at, MouseButton.Left);
            d.Window.MouseUp(at, MouseButton.Left);
            await d.Settle();
        }
        await ClickAt(On(87, 0));
        Assert.Equal(2, d.Session.RingItem);
        Assert.NotNull(d.Try<StackPanel>("SliceForm"));
        d.Shot("ring-editor-slice.png");

        // Git is at the bottom, with a fan outside it.
        await ClickAt(On(0, 87));
        Assert.Equal(4, d.Session.RingFan);
        Assert.Equal(4, d.Session.RingItems.Count);
        d.Shot("ring-editor-fan.png");
        await d.Click("Tile_Action_system.url");
        Assert.Equal((5, 4), (d.Session.RingItems.Count, d.Session.RingItem));
        await d.Click("RingBack");
        Assert.Equal(-1, d.Session.RingFan);

        // Dragged in at the top, after making room.
        await d.Click("Remove_0");
        await d.Drag("Tile_Action_system.url", d.At(d.Find<Button>("RingItem_0"), 0.5, 0.1));
        Assert.Equal((8, "system.url"), (d.Session.RingItems.Count, d.Session.RingItems[0].Action));

        d.Find<TextBox>("SliceName").Text = "Board";
        await d.Settle();
        Assert.Equal("Board", d.Session.RingItems[0].Name);

        await d.Click("RingTab_0");
        d.Session.SelectPage("main");
        await d.Settle();
        Assert.True(d.Window.FrameOf(Control.Key(0)).Bounds.Width > 0); // the deck is back
    });

    [Fact]
    public Task Shortcuts_and_mouse_buttons_are_recorded() => WithWindow(Session(Plain), async d =>
    {
        await d.Click("RingTab");
        await d.Click("RingChangeOpening");
        await d.Click("AddOpener");
        d.Shot("ring-opening.png");
        var box = d.At(d.Find<Border>("OpenerRecorder"));
        d.Window.MouseDown(box, MouseButton.Left); // refused, and it goes on waiting
        d.Window.MouseUp(box, MouseButton.Left);
        await d.Settle();
        Assert.Contains("needed for clicking", d.Find<TextBlock>("OpenerText").Text);
        d.Window.MouseDown(box, MouseButton.Right, RawInputModifiers.Control);
        d.Window.MouseUp(box, MouseButton.Right, RawInputModifiers.Control);
        await d.Settle();
        Assert.Equal(("Ctrl+RightClick", RingTrigger.Hold), (d.Session.Ring.Open![2].Input, d.Session.Ring.Open[2].How));

        d.Find<ComboBox>("OpenerHow_2").SelectedIndex = 2;
        await d.Settle();
        Assert.Equal(RingTrigger.Double, d.Session.Ring.Open[2].How);

        await d.Click("ChangeOpener_2");
        d.Window.KeyPress(Key.Z, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Z, "Z");
        await d.Settle();
        Assert.Equal("Ctrl+Shift+Z", d.Session.Ring.Open![2].Input);
        await d.Click("RemoveOpener_2");
        Assert.Equal(2, d.Session.Ring.Open!.Count);
    });
}

internal static class RingEditorTestExtensions
{
    /// <summary>Tries an action that keeps its state on a key, on a ring with room.</summary>
    public static string? WhyNotAfterRoom(this EditorSession session)
    {
        session.ChangeRingItems(l => l[5].Hidden = true);
        return session.AddToRing(new RingSlice { Action = "deck.toggle" });
    }
}
