using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Dockhand.Core.Configuration;
using Dockhand.Editor;

namespace Dockhand.Tests;

public sealed class LightModeTests : EditorWindowTests
{
    private const string Profile = """{ "app": { "mode": "dark" }, "startPage": "main", "pages": { "main": { "keys": [ { "action": "info.clock" } ] } } }""";

    private static Color Of(IBrush? brush) => ((ISolidColorBrush)brush!).Color;

    private static double Contrast(IBrush text, IBrush on)
    {
        var (a, b) = (Ui.Luminance(Of(text)), Ui.Luminance(Of(on)));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    [Fact]
    public Task An_open_window_changes_with_the_setting_and_the_deck_stays_dark() => WithWindow(Session(Profile), async d =>
    {
        var bar = d.Find<Border>("TitleBar");
        var logo = (Image)d.Window.GetLogicalDescendants().OfType<Image>().First(i => i.Name == "Logo");
        var (before, name, deck) = (Of(bar.Background), logo.Source, Of(Ui.Bezel));
        Assert.True(Ui.Luminance(before) < 0.05);

        d.Session.SetSection<AppSettings>(EditorSession.SectionValues(new AppSettings { Mode = AppSettings.Light }), (p, v) => p.App = v, v => v.IsDefault);
        await d.Settle();
        Assert.True(Ui.Light);
        Assert.True(Ui.Luminance(Of(bar.Background)) > 0.8);
        Assert.NotSame(name, logo.Source);
        Assert.Equal(deck, Of(Ui.Bezel));
        Assert.Equal(AppSettings.Light, d.Session.Document.Profile.App?.Mode);

        d.Session.Undo();
        await d.Settle();
        Assert.Equal(before, Of(bar.Background));
    });

    [Fact]
    public Task Like_the_system_is_not_written_down() => WithWindow(Session(Profile), async d =>
    {
        d.Session.SetSection<AppSettings>(EditorSession.SectionValues(new AppSettings()), (p, v) => p.App = v, v => v.IsDefault);
        await d.Settle();
        Assert.Null(d.Session.Document.Profile.App);
    });

    [Fact]
    public Task Examples_in_empty_fields_can_be_read() => WithWindow(Session(Profile), d =>
    {
        var example = d.Find<TextBox>("ShelfSearch").GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Search actions");
        Assert.Equal((1, Of(Ui.Placeholder)), (example.Opacity, Of(example.Foreground)));
        return Task.CompletedTask;
    });

    /// <summary>4.5:1 is what small text needs (WCAG AA).</summary>
    [Fact]
    public Task Text_can_be_read_in_both_modes() => HeadlessApp.Session.Dispatch(() =>
    {
        foreach (var mode in new[] { AppSettings.Light, AppSettings.Dark })
        {
            Ui.Use(mode);
            Assert.Equal(mode == AppSettings.Light, Ui.Light);
            foreach (var on in new[] { Ui.Bg, Ui.Surface, Ui.Card, Ui.Raised, Ui.Field })
                foreach (var (name, text) in new[] { ("Text", Ui.Text), ("Dim", Ui.Dim), ("Faint", Ui.Faint), ("AmberInk", Ui.AmberInk), ("Ok", Ui.Ok), ("Error", Ui.Error) })
                    Assert.True(Contrast(text, on) >= 4.5, $"{mode}: {name} on {Of(on)} has only {Contrast(text, on):0.0}");
            Assert.True(Contrast(Ui.Placeholder, Ui.Field) >= 4.5);
            foreach (var brand in new[] { Colors.White, Color.Parse("#A3E635"), Color.Parse("#38BDF8") })
                Assert.True(Contrast(Ui.Tint(brand), Ui.Card) >= 3);
        }
        Ui.Use(null);
    }, CancellationToken.None);
}
