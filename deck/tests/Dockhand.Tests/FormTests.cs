using System.Text.Json;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Security;
using Dockhand.Editor;
using Microsoft.Extensions.DependencyInjection;
using Control = Dockhand.Device.Control;

namespace Dockhand.Tests;

/// <summary>The forms of the editor: plain words, only what matters, and a hint for what is missing.</summary>
public sealed class FormTests : EditorWindowTests
{
    private static string Key(string action, string settings = "{}") =>
        $$"""{ "startPage": "main", "pages": { "main": { "keys": [ { "action": "{{action}}", "settings": {{settings}} } ] } } }""";

    private static JsonElement? Settings(Driver d) => d.Session.SlotOf(Control.Key(0))!.Settings;

    private static string[] Actions(Driver d, string key) =>
        Settings(d) is { } s && s.TryGetProperty(key, out var steps) ? [.. steps.EnumerateArray().Select(x => x.GetProperty("action").GetString()!)] : [];

    private static bool Says(Driver d, string text) => d.Window.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.StartsWith(text, StringComparison.Ordinal) == true);

    /// <summary>A setting that depends on another one must name one that exists, or it would never show.</summary>
    [Fact]
    public void Conditions_and_names_fit_the_settings_they_are_on()
    {
        using var session = Session(Key("info.clock"));
        foreach (var action in session.Catalog.Registry.All)
        {
            var fields = session.Catalog.Fields(action.Id);
            Assert.All(fields.Where(f => f.When is not null), f => Assert.Contains(fields, o => o.Key == f.When!.Value.Key));
            Assert.All(fields.Where(f => f.Kind == SettingKind.Choice), f => Assert.All(f.Choices, c => Assert.False(string.IsNullOrWhiteSpace(f.NameOf(c)))));
        }
    }

    [Fact]
    public Task An_address_says_what_is_missing_until_it_is_there() => WithWindow(Session(Key("system.url")), async d =>
    {
        Assert.True(Says(d, "Add an address."));
        d.Find<TextBox>("Field_path").Text = "github.com";
        await d.Settle();
        Assert.False(Says(d, "Add an address."));
    });

    [Fact]
    public Task Several_actions_are_a_list_to_sort_and_not_code() => WithWindow(Session(Key("deck.multi",
        """{ "steps": [ { "action": "system.url", "settings": { "path": "a.com" }, "delayMs": 700 }, { "action": "media.key" } ] }""")), async d =>
    {
        await d.Click("StepDown_0");
        Assert.Equal(["media.key", "system.url"], Actions(d, "steps"));
        var moved = Settings(d)!.Value.GetProperty("steps")[1];
        Assert.Equal(("a.com", 700), (moved.GetProperty("settings").GetProperty("path").GetString(), moved.GetProperty("delayMs").GetInt32()));

        await d.Click("Step_steps_0"); // its own form
        d.Find<ComboBox>("StepWait").SelectedIndex = 3;
        await d.Settle();
        Assert.Equal(500, Settings(d)!.Value.GetProperty("steps")[0].GetProperty("delayMs").GetInt32());

        var add = d.Find<ComboBox>("AddStep_steps");
        add.SelectedItem = "Mute";
        await d.Settle();
        Assert.Equal(["media.key", "system.url", "audio.mute"], Actions(d, "steps"));

        await d.Click("StepRemove_steps_0");
        Assert.Equal(["system.url", "audio.mute"], Actions(d, "steps"));
    });

    [Fact]
    public Task A_password_is_saved_from_the_form_and_stays_out_of_the_profile()
    {
        var secrets = new MemorySecretStore();
        return WithWindow(Session(Key("system.password"), extra: s => s.AddSingleton<ISecretStore>(secrets)), async d =>
        {
            var name = d.Session.Catalog.Fields("system.password").Single(f => f.Format == SettingFormat.Secret).Key;
            d.Find<TextBox>("Field_" + name).Text = "bank";
            d.Find<TextBox>("Password_" + name).Text = "s3cret";
            await d.Click("SavePassword");
            Assert.Equal("s3cret", secrets.Get("bank"));
            Assert.StartsWith("\u2713", d.Find<TextBlock>("PasswordStatus").Text);
            Assert.Equal("", d.Find<TextBox>("Password_" + name).Text);
            Assert.Equal("bank", Settings(d)!.Value.GetProperty(name).GetString());
            Assert.DoesNotContain("s3cret", Settings(d)!.Value.GetRawText());

            // The names Dockhand needs for itself can't be read or replaced from here.
            var own = ActionCatalogView.OwnSecrets[0];
            secrets.Set(own, "token");
            d.Find<TextBox>("Field_" + name).Text = own;
            d.Find<TextBox>("Password_" + name).Text = "other";
            await d.Click("SavePassword");
            Assert.Equal("token", secrets.Get(own));
            Assert.NotEqual(own, Settings(d) is { } s && s.TryGetProperty(name, out var n) ? n.GetString() : null);
        });
    }

    [Fact]
    public Task A_color_is_a_click_and_a_click_takes_it_back() => WithWindow(Session(Key("system.url", """{ "path": "a.com" }""")), async d =>
    {
        await d.Click("Color_color_Green");
        Assert.Equal("#34d399", Settings(d)!.Value.GetProperty("color").GetString());
        await d.Click("ClearColor_color");
        Assert.False(Settings(d)!.Value.TryGetProperty("color", out var color) && color.GetString() is { Length: > 0 });
    });

    [Fact]
    public Task Only_sizes_that_fit_are_offered() => WithWindow(Session(Key("info.clock")), async d =>
    {
        int Sizes() => d.Window.GetLogicalDescendants().OfType<Button>().Count(b => b.Name is { } n && System.Text.RegularExpressions.Regex.IsMatch(n, "^Group_[0-9]x[0-9]$"));
        var all = Sizes();
        Assert.True(all > 1);
        d.Session.Select(Control.Key(5)); // the last key has nothing to its right or below
        await d.Settle();
        Assert.Equal(0, Sizes());
    });
}
