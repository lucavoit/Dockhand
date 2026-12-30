using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Dockhand.Core;
using Dockhand.Core.Configuration;
using Dockhand.Editor;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>Goes through the editor in both languages. A text that comes out the same was forgotten.</summary>
[Collection(nameof(GermanTests))]
public sealed class GermanScreensTests : EditorWindowTests
{
    /// <summary>Words that are the same in both languages, and names.</summary>
    private static readonly HashSet<string> Same = new(StringComparer.Ordinal)
    {
        "+ Pad", "Helpmut", "Dockmar", "Details", "Desktop", "Name", "Optional", "START", "Alt",
        "GIF", "MP4", "Git", "Debug", "Format", "Terminal", "Play",
        "Solarized", "Monokai", "Ocean", "Eighties", "Mocha", "Tomorrow", "Winamp Skin Museum",
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "Code", "code", "Cursor", "Spotify", "Spotifast",
        "main", "work", "pad2", "Board", // from the profile below
    };

    private static bool IsText(string text) =>
        !text.StartsWith("https://", StringComparison.Ordinal) && !text.StartsWith("Dockhand ", StringComparison.Ordinal) && !text.Contains("base00", StringComparison.Ordinal)
        && !text.Split([" ", "\u2715", "\u2328", ","], StringSplitOptions.RemoveEmptyEntries).All(Same.Contains);

    private const string Profile = """
        { "app": { "language": "LANGUAGE" }, "startPage": "main", "pages": {
            "main": { "keys": [ { "action": "system.url", "settings": { "url": "https://example.com", "label": "Board" } }, { "action": "info.clock" } ], "knobs": [ { "action": "media.volume" } ] },
            "work": { "keys": [] } } }
        """;

    [Fact]
    public Task Actions_menus_and_the_deck() => Compare(async (d, look) =>
    {
        var s = d.Session;
        foreach (var action in s.Catalog.Registry.All.ToList())
        {
            var control = s.WhyNot(action.Id, Control.Key(2)) is null ? Control.Key(2) : Control.Knob(1);
            s.Select(control);
            s.SetAction(control, action.Id);
            await look(null);
        }
        foreach (var menu in s.Menus.ToList())
        {
            s.EditMenu(menu);
            await look(null);
        }
        s.CloseMenu();
        foreach (var screen in Enum.GetValues<DeckScreen>())
        {
            s.EditDeckStyle(screen);
            await look(null);
        }
        s.CloseDeckStyle();
        s.SelectSaver();
        await look(null);
    });

    [Fact]
    public Task Controls_groups_and_pads() => Compare(async (d, look) =>
    {
        var s = d.Session;
        foreach (var control in new[] { Control.Key(0), Control.Key(4), Control.Knob(0), Control.Knob(1), Control.Button(0) })
        {
            s.Select(control);
            await look(null);
        }
        s.Select(Control.Key(0));
        foreach (var row in Enum.GetValues<ControlRow>())
        {
            s.OpenRow(row);
            await look(null);
        }
        s.Select(Control.Key(2));
        s.SetAction(Control.Key(2), "deck.multi");
        s.SetSettings(Control.Key(2), JsonDocument.Parse("""{ "steps": [ { "action": "system.launch", "settings": { "path": "code" }, "delayMs": 1000 }, { "action": "media.key", "settings": { "key": "next" } } ] }""").RootElement.Clone());
        s.Select(Control.Key(0));
        s.Select(Control.Key(2));
        await look(null);
        s.CreateGroup(0, 3, 1);
        await look(null);
        await d.Click("AddPad");
        await look(null);
        s.SetPadShape(4, 4, 2);
        s.Select(Control.Key(5));
        await look(null);
    });

    [Fact]
    public Task Settings() => Compare(async (d, look) =>
    {
        foreach (var tab in Enum.GetValues<SettingsTab>())
        {
            var window = new SettingsWindow(d.Session);
            window.Show();
            window.Show(tab);
            await look(window);
            window.Close();
        }
    });

    [Fact]
    public Task Getting_started() => Compare(async (d, look) =>
    {
        while (d.Try<Button>("WizardNext") is not null)
        {
            await look(null);
            await d.Click("WizardNext");
        }
    }, firstRun: true);

    private async Task Compare(Func<Driver, Func<Window?, Task>, Task> walk, bool firstRun = false)
    {
        try
        {
            var english = await Walk(AppSettings.InEnglish);
            var german = await Walk(AppSettings.InGerman);
            Assert.True(german.Count > 20);
            var left = english.Intersect(german).Where(t => !Same.Contains(t) && IsText(t)).Except(GermanTexts.All.Where(t => t.Key == t.Value).Select(t => t.Key)).Order().ToList();
            Assert.True(left.Count == 0, "Not translated: " + string.Join(" | ", left));
        }
        finally
        {
            Texts.Use(AppSettings.InEnglish);
        }

        async Task<HashSet<string>> Walk(string language)
        {
            var texts = new HashSet<string>(StringComparer.Ordinal);
            var session = Session(Profile.Replace("LANGUAGE", language, StringComparison.Ordinal));
            Directory.CreateDirectory(session.Paths.DataDirectory);
            if (firstRun)
                File.WriteAllText(session.Paths.FirstRunPath, "");
            else
                File.Delete(session.Paths.FirstRunPath);
            await WithWindow(session, d => walk(d, async window =>
            {
                await d.Settle();
                Read(window ?? d.Window, texts);
            }));
            return texts;
        }
    }

    private static void Read(ILogical top, HashSet<string> texts)
    {
        foreach (var c in top.GetLogicalDescendants().OfType<Avalonia.Controls.Control>())
        {
            Add((c as TextBlock)?.Text, (c as ContentControl)?.Content, (c as HeaderedContentControl)?.Header, (c as TextBox)?.PlaceholderText,
                (c as ComboBox)?.PlaceholderText, ToolTip.GetTip(c), AutomationProperties.GetName(c));
            if (c is Button { Flyout: Flyout { Content: ILogical inside } })
                Read(inside, texts);
            if (c is Button { Flyout: MenuFlyout menu })
                Add([.. menu.Items.OfType<MenuItem>().Select(i => i.Header)]);
        }

        void Add(params object?[] all) => texts.UnionWith(all.OfType<string>().Where(t => t.Count(char.IsLetter) > 1));
    }
}
