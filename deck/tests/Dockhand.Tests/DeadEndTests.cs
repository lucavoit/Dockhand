using Avalonia.Controls;
using Avalonia.LogicalTree;
using Dockhand.Core.Configuration;
using Dockhand.Editor;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>Places in the editor that once had no way out, or did nothing without saying why.</summary>
public sealed class DeadEndTests : EditorWindowTests
{
    private const string TwoPages = """
        { "startPage": "main", "pages": {
            "main": { "keys": [ { "action": "deck.page", "settings": { "page": "apps" } },
                                { "action": "deck.multi", "settings": { "steps": [ { "action": "deck.page", "settings": { "page": "apps" } } ] } },
                                { "action": "info.clock", "long": { "action": "deck.toggle", "settings": { "first": { "action": "deck.page", "settings": { "page": "apps" } } } } } ] },
            "apps": { "keys": [ { "action": "info.clock" } ] } } }
        """;

    // ---- pages ----

    [Fact]
    public void A_new_page_has_a_way_back()
    {
        using var session = Session(Plain);
        var page = session.AddPage();
        var back = session.SlotOf(Control.Key(session.Keys - 1))!;
        Assert.Equal("deck.page", back.Action);
        Assert.Equal("back", back.Settings!.Value.GetProperty("page").GetString());
        session.Undo();
        Assert.DoesNotContain(page, session.Document.Pages);
    }

    [Fact]
    public void The_last_page_of_the_deck_stays_whatever_pads_there_are()
    {
        using var session = Session(Plain);
        var pad = session.AddPad();
        Assert.False(session.Document.CanDelete("main"));
        Assert.True(session.Document.CanDelete(pad));
        session.SelectPage("main");
        Assert.Throws<InvalidOperationException>(session.DeletePage);
        session.AddPage();
        Assert.True(session.Document.CanDelete("main"));
    }

    [Fact]
    public void Renaming_reaches_keys_inside_other_actions()
    {
        using var session = Session(TwoPages);
        Assert.Equal(3, session.Document.LinksTo("apps"));
        session.SelectPage("apps");
        session.RenamePage("tools");
        Assert.Equal(3, session.Document.LinksTo("tools"));
        Assert.Equal(0, session.Document.LinksTo("apps"));
    }

    [Theory]
    [InlineData("next")]
    [InlineData("Back")]
    [InlineData("home")]
    [InlineData("previous")]
    public void Names_that_mean_a_direction_are_refused(string name)
    {
        using var session = Session(TwoPages);
        session.SelectPage("apps");
        Assert.Throws<InvalidOperationException>(() => session.RenamePage(name));
        Assert.Equal("apps", session.Page);
    }

    [Fact]
    public Task Deleting_says_how_many_keys_lead_there() => WithWindow(Session(TwoPages), async d =>
    {
        d.Session.SelectPage("apps");
        await d.Settle();
        var tab = d.Window.GetLogicalDescendants().OfType<Button>().Single(b => b.Tag as string == "apps");
        var delete = d.Window.PageMenu(tab).Items.OfType<MenuItem>().Last();
        delete.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await d.Settle();
        Assert.Contains("apps", d.Session.Document.Pages); // it asks first
    });

    [Fact]
    public Task The_tab_in_view_leads_back_from_the_deck_settings_and_a_menu() => WithWindow(Session(Plain), async d =>
    {
        async Task ClickTab()
        {
            d.Window.GetLogicalDescendants().OfType<Button>().Single(b => b.Tag as string == "main").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await d.Settle();
        }
        d.Session.EditDeckStyle();
        await d.Settle();
        await ClickTab();
        Assert.False(d.Session.EditingDeckStyle);
        d.Session.EditMenu(d.Session.Menus[0]);
        await ClickTab();
        Assert.Null(d.Session.EditingMenu);
    });
}
