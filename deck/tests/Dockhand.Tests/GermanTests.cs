using System.ComponentModel;
using System.Reflection;
using Dockhand.Actions.Glance;
using Dockhand.Core;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Editor;

namespace Dockhand.Tests;

/// <summary>Texts have one language for the whole process, so nothing else may run meanwhile.</summary>
[CollectionDefinition(nameof(GermanTests), DisableParallelization = true)]
public sealed class GermanCollection;

[Collection(nameof(GermanTests))]
public sealed class GermanTests : IDisposable
{
    public void Dispose() => Texts.Use(AppSettings.InEnglish);

    /// <summary>Texts of settings, actions, cards and menus. They are written down in English only, so a missing translation shows nowhere else.</summary>
    private static SortedSet<string> WrittenInEnglish()
    {
        var texts = new SortedSet<string>(StringComparer.Ordinal);
        void Add(params IEnumerable<string?> all) => texts.UnionWith(all.OfType<string>().Where(t => t.Any(char.IsLetter)));
        void AddFields(Type settings)
        {
            foreach (var f in SettingsSchema.ForSettings(settings))
            {
                Add(f.Label, f.Description, f.Missing, f.Unit, f.Example);
                Add(f.Names.Values);
                Add(f.Notes.Values);
                Add(f.Choices.Where(c => c.Length > 0 && !c.StartsWith('@')).Select(f.NameOf));
            }
        }
        Type[] marks = [typeof(DisplayNameAttribute), typeof(DescriptionAttribute), typeof(ChoicesAttribute), typeof(UnitAttribute), typeof(NeededAttribute), typeof(ExampleAttribute)];
        foreach (var type in new[] { typeof(Texts).Assembly, typeof(GlanceMenu).Assembly, typeof(MainWindow).Assembly }.SelectMany(a => a.GetTypes()))
        {
            if (type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false } && type.GetConstructor(Type.EmptyTypes) is not null
                && type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(p => marks.Any(m => p.IsDefined(m))))
                AddFields(type);
        }
        using var catalog = new ActionCatalogView();
        foreach (var action in catalog.Registry.All)
        {
            Add(action.Name, action.Group, action.Description);
            if (SettingsSchema.SettingsType(action.ActionType) is { } settings)
                AddFields(settings);
        }
        foreach (var kind in catalog.MenuKinds)
            Add([kind.Name, kind.Description, .. kind.Looks.Select(l => l.Name)]);
        foreach (var card in catalog.CardKinds)
        {
            Add(card.Name, card.Description);
            AddFields(card.SettingsType);
        }
        foreach (var integration in catalog.Registry.Integrations.BuiltIn)
            Add(integration.Name, integration.About);
        Add(GroupLayouts.All.Select(l => l.Label));
        Add(ThemeColors.Roles.Select(r => r.Name));
        Add(Themes.BuiltIn.Concat(Themes.Holidays).Select(t => t.Name).Append(Themes.Mine));
        return texts;
    }

    [Fact]
    public void Every_text_of_settings_and_actions_has_a_german_one()
    {
        Texts.Use(AppSettings.InEnglish);
        var texts = WrittenInEnglish();
        Assert.True(texts.Count > 300);
        Assert.Empty(texts.Except(GermanTexts.All.Keys));
        Assert.Empty(GermanTexts.All.Keys.Except(texts)); // left behind after a change
    }

    [Theory]
    [InlineData("Ctrl+Shift+M", "Strg+Umschalt+M")]
    [InlineData("Ctrl + Alt + Space", "Strg + Alt + Leertaste")]
    [InlineData("Alt+Backspace", "Alt+Rücktaste")]
    [InlineData("Ctrl+K S", "Strg+K S")]
    public void Shortcuts_have_the_names_on_the_keyboard(string english, string german)
    {
        Assert.Equal(english, Texts.Keys(english));
        Texts.Use(AppSettings.InGerman);
        Assert.Equal(german, Texts.Keys(english));
        Assert.Equal(english, Texts.FromKeys(german));
        Assert.Equal(english, Texts.FromKeys(english));
    }

    [Fact]
    public void The_language_comes_from_the_profile_or_the_system()
    {
        Assert.Equal(AppSettings.InGerman, ProfileJson.LanguageOf("""{ "app": { "language": "de" } }"""));
        Assert.Null(ProfileJson.LanguageOf("""{ "pages": {} }"""));
        try
        {
            Texts.UseForSystem(AppSettings.InGerman);
            Assert.True(Texts.German);
            Texts.Use(AppSettings.InEnglish);
            Assert.False(Texts.German);
        }
        finally
        {
            Texts.UseForSystem(AppSettings.InEnglish);
        }
    }

    [Fact]
    public void A_theme_someone_named_keeps_its_name()
    {
        Texts.Use(AppSettings.InGerman);
        Assert.Equal(("Weihnachten", "Tomorrow"), (Themes.Title("Christmas"), Themes.Title("Tomorrow")));
    }

    [Fact]
    public void The_phone_page_is_german_too()
    {
        var english = Dockhand.Core.Remote.RemotePage.Html;
        Texts.Use(AppSettings.InGerman);
        var german = Dockhand.Core.Remote.RemotePage.Html;
        foreach (var text in new[] { "connecting", ">Buttons<", ">Knobs<", "on-screen", "link incomplete", "This link" })
        {
            Assert.Contains(text, english);
            Assert.DoesNotContain(text, german);
        }
    }
}

internal static class TestLanguage
{
    /// <summary>The tests name texts in English, whatever the PC they run on speaks.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Set()
    {
        Texts.UseForSystem(AppSettings.InEnglish);
        HereOnly.Windows = true; // and they pick from everything Dockhand has
    }
}
