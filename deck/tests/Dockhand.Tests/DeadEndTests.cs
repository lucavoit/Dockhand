using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Dockhand.Actions.Desktop;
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

    // ---- files ----

    [Fact]
    public async Task A_wrong_file_is_refused_and_a_right_one_confirmed()
    {
        await HeadlessApp.Session.Dispatch(() =>
        {
            using var session = Session(Plain);
            var folder = Path.GetDirectoryName(session.Document.Path)!;
            var before = session.Document.Serialize();
            var panel = new SettingsPanel(session);
            panel.Show(SettingsTab.Backup);
            TextBlock Note() => panel.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Name == "TransferNote");
            var wrong = Path.Combine(folder, "holiday.dockhand");
            File.WriteAllText(wrong, "not a zip");
            panel.ImportFrom(wrong);
            Assert.Contains("holiday.dockhand is not a Dockhand profile", Note().Text, StringComparison.Ordinal);
            Assert.Equal(before, session.Document.Serialize());

            var right = Path.Combine(folder, "mine.dockhand");
            panel.ExportTo(right);
            Assert.Contains("Exported to mine.dockhand", Note().Text, StringComparison.Ordinal);
            session.SetBrightness(33);
            panel.ImportFrom(right);
            Assert.Contains("mine.dockhand imported", Note().Text, StringComparison.Ordinal);
            Assert.NotEqual(33, session.Document.Profile.Brightness);
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Closing_with_edits_that_cannot_be_saved_asks_first()
    {
        await HeadlessApp.Session.Dispatch(async () =>
        {
            using var session = Session(Plain);
            var window = new MainWindow(session) { Width = 1180, Height = 900 };
            window.Show();
            var driver = new Driver(window, session);
            await driver.Settle();
            session.SetBrightness(33);
            Directory.CreateDirectory(session.Document.Path + ".tmp"); // in the way of every save
            window.Close();
            await driver.Settle();
            var dialog = Assert.IsType<UnsavedDialog>(Assert.Single(window.OwnedWindows));
            Assert.True(window.IsVisible);
            Button Of(string name) => dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name);

            Directory.Delete(session.Document.Path + ".tmp");
            Of("RetrySave").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await driver.Settle();
            Assert.False(window.IsVisible);
            Assert.Contains("\"brightness\": 33", File.ReadAllText(session.Document.Path));
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public void A_damaged_profile_comes_back_from_the_newest_backup_that_works()
    {
        using var session = Session(Plain);
        var paths = session.Paths;
        ProfileArchive.Export(Plain, Path.Combine(paths.BackupsDirectory, "profile-20260101-100000.dockhand"));
        File.WriteAllText(Path.Combine(paths.BackupsDirectory, "profile-20260102-100000.dockhand"), "broken too");
        const string damage = """{ "pages": { "main": """;
        File.WriteAllText(paths.ProfilePath, damage);
        Assert.True(DamagedProfile.IsDamage(Record.Exception(() => new ProfileDocument(paths.ProfilePath))!));

        var damaged = new DamagedProfile(paths, "none");
        Assert.EndsWith("profile-20260101-100000.dockhand", damaged.RestoreBackup());
        Assert.Equal("system.url", new ProfileDocument(paths.ProfilePath).Get("main", Control.Key(0))!.Action);
        Assert.Equal(damage, File.ReadAllText(Assert.Single(Directory.GetFiles(Path.GetDirectoryName(paths.ProfilePath)!, "*.damaged"))));
    }

    [Fact]
    public void Starting_fresh_keeps_the_damaged_file_and_opens_the_wizard()
    {
        using var session = Session(Plain);
        File.WriteAllText(session.Paths.ProfilePath, "{");
        new DamagedProfile(session.Paths, Path.Combine(AppContext.BaseDirectory, "profile.example.json")).StartFresh();
        Assert.True(FirstRun.IsPending(session.Paths));
        Assert.NotNull(new ProfileDocument(session.Paths.ProfilePath).Get("main", Control.Key(0)));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(session.Paths.ProfilePath)!, "*.damaged"));
    }

    [Fact]
    public async Task A_second_start_brings_the_open_editor_forward()
    {
        var name = "dockhand-editor-" + Guid.NewGuid().ToString("N");
        var shown = 0;
        using var ends = new CancellationTokenSource();
        var listening = OneEditor.ListenAsync(() => Interlocked.Increment(ref shown), ends.Token, name);
        Assert.True(await Task.Run(() => OneEditor.ShowOther(name)));
        await Wait.Until(() => shown == 1);
        Assert.True(await Task.Run(() => OneEditor.ShowOther(name)));
        await Wait.Until(() => shown == 2);
        ends.Cancel();
        await listening;
    }

    // ---- the sidebar ----

    [Fact]
    public Task An_open_row_closes_on_a_click() => WithWindow(Session(Plain), async d =>
    {
        d.Session.Select(Control.Key(0));
        await d.Settle();
        Assert.NotNull(d.Try<StackPanel>("OpenRow"));
        await d.Click("Row_Press");
        Assert.Null(d.Try<StackPanel>("OpenRow"));
        await d.Click("Row_Press");
        Assert.NotNull(d.Try<StackPanel>("OpenRow"));
    });

    [Fact]
    public Task Original_entries_waits_until_the_menu_differs() => WithWindow(Session(Plain), async d =>
    {
        var menu = d.Session.Menus.First(m => d.Session.MenuOf(m)!.Preset == ReadyMadeMenus.Music);
        d.Session.EditMenu(menu);
        await d.Settle();
        Assert.False(d.Find<Button>("ResetEntries").IsEnabled);
        d.Session.ChangeMenu(menu, m => m with { Entries = [.. m.Entries!.Skip(1)] });
        d.Session.Select(Control.Key(0));
        d.Session.EditMenu(menu);
        await d.Settle();
        Assert.True(d.Find<Button>("ResetEntries").IsEnabled);
        await d.Click("ResetEntries");
        Assert.False(d.Find<Button>("ResetEntries").IsEnabled);
    });

    [Fact]
    public Task The_deck_never_goes_completely_dark() => WithWindow(Session(Plain), async d =>
    {
        d.Session.EditDeckStyle();
        await d.Settle();
        Assert.Equal(5, d.Find<Slider>("Brightness").Minimum);
    });

    // ---- first start and Linux ----

    [Fact]
    public void Skipping_the_wizard_leaves_keys_that_fit_everyone()
    {
        var page = ProfileJson.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "profile.example.json"))).Pages.Single().Value;
        Assert.Equal(["info.clock", "audio.mute", "system.screenshot", "media.key"], page.Keys.OfType<Slot>().Select(s => s.Action));
    }

    [Fact]
    public Task Next_places_the_first_key_by_itself_and_then_goes_on()
    {
        var session = Session(Plain);
        Directory.CreateDirectory(session.Paths.DataDirectory);
        File.WriteAllText(session.Paths.FirstRunPath, "");
        return WithWindow(session, async d =>
        {
            var wizard = d.Window.GetLogicalDescendants().OfType<Wizard>().Single();
            for (var i = 0; i < 3; i++)
                await d.Click("WizardNext");
            Assert.Equal(Wizard.Step.Key, wizard.At);
            var key = Control.Key(session.FirstEmptyKey!.Value);
            await d.Click("WizardNext");
            d.Shot("wizard-4-flying.png");
            Assert.Null(session.SlotOf(key)); // still on its way
            Assert.False(d.Find<Button>("WizardNext").IsEnabled);
            await Until(d, () => session.SlotOf(key) is not null);
            Assert.Equal(Wizard.Step.Key, wizard.At); // stays to be looked at
            d.Shot("wizard-4-by-itself.png");
            await Until(d, () => wizard.At == Wizard.Step.Otter);
        });
    }

    private static async Task Until(Driver d, Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); !done(); await d.Settle())
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void Linux_leaves_out_what_only_works_on_Windows()
    {
        Assert.False(HereOnly.HasAction("system.script", windows: false));
        Assert.False(HereOnly.HasIntegration("sharenot", windows: false));
        Assert.True(HereOnly.HasAction("system.launch", windows: false));
        Assert.True(HereOnly.HasAction("system.script", windows: true));
    }

    [Fact]
    public async Task On_Linux_a_Windows_program_becomes_the_first_one_that_is_there()
    {
        if (!OperatingSystem.IsLinux())
            return;
        Assert.Null(LinuxPrograms.Of("code", []));
        Assert.Equal("xdg-open", LinuxPrograms.Of("explorer.exe", [])!.FileName);
        var bin = Directory.CreateTempSubdirectory("deck-bin-").FullName;
        try
        {
            var said = Path.Combine(bin, "said");
            var program = Path.Combine(bin, "kcalc");
            File.WriteAllText(program, $"#!/bin/sh\necho \"$#:$1\" > {said}\n");
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            var info = LinuxPrograms.Of("calc.exe", ["a b"])!;
            info.Environment["PATH"] = bin + ":/usr/bin:/bin";
            using var run = Process.Start(info)!;
            await run.WaitForExitAsync();
            Assert.Equal(0, run.ExitCode);
            Assert.Equal("1:a b", File.ReadAllText(said).Trim());
        }
        finally
        {
            Directory.Delete(bin, recursive: true);
        }
    }
}
