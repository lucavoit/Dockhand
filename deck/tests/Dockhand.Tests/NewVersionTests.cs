#pragma warning disable CS0618 // Bitmap.Save(string): the simple overload is enough for test screenshots
using System.Net;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dockhand.Editor;
using OtterKit.Ui;

namespace Dockhand.Tests;

/// <summary>That new versions find their places in the editor. How they work is tested in otter-kit.</summary>
public sealed class NewVersionTests : EditorWindowTests
{
    private static readonly byte[] Installer = new byte[70 << 20];

    private sealed class GitHub : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = request.RequestUri!.Segments[^1] switch
            {
                "latest" => new StringContent("""{"tag_name":"v1.1.0","body":"<!-- news [{\"en\":\"The right now key shows what needs you.\",\"de\":\"Die Taste „Gerade jetzt“ zeigt, was dich braucht.\"},{\"en\":\"Heli comes to visit your deck.\",\"de\":\"Heli besucht dein Deck.\"},{\"en\":\"New versions come to you.\",\"de\":\"Neue Versionen kommen zu dir.\"}] -->","assets":[{"name":"Dockhand-1.1.0-x64.msi","size":73400320}]}"""),
                "SHA256SUMS.txt" => new StringContent($"{Convert.ToHexString(SHA256.HashData(Installer))}  Dockhand-1.1.0-x64.msi\n"),
                _ => new ByteArrayContent(Installer),
            },
        });
    }

    private readonly string _folder = Directory.CreateTempSubdirectory("dockhand-updates-").FullName;

    private Updates At(string version) => new("a/b", new(version), _folder, new HttpClient(new GitHub()), package: PackageKind.Msi);

    private static string Words(Visual root) => string.Join(" | ", root.GetVisualDescendants().OfType<TextBlock>().Where(l => l.IsEffectivelyVisible).Select(l => l.Text));
    private static T Find<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Assert.True(done());
    }

    private static void Click(Visual root, string name)
    {
        Find<Button>(root, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("DOCKHAND_SCREENSHOTS") is not { Length: > 0 } folder)
            return;
        await Task.Delay(1300); // his eyes are open then
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.CaptureRenderedFrame()!.Save(Path.Combine(folder, name + ".png"));
    }

    private Task With(Updates updates, Func<MainWindow, EditorSession, Task> test) => HeadlessApp.Session.Dispatch(async () =>
    {
        using var session = Session(Plain);
        var window = new MainWindow(session, updates) { Width = 1180, Height = 860 };
        window.Show();
        await test(window, session);
        window.Close();
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task The_line_sits_in_the_top_bar_and_opens_the_panel()
    {
        var updates = At("1.0.0");
        return With(updates, async (w, _) =>
        {
            var line = w.GetVisualDescendants().OfType<UpdateLine>().Single();
            Assert.False(line.IsVisible);
            await Shot(w, "update-none");
            await updates.LookAsync();
            await Until(() => line.IsVisible);
            await Shot(w, "update-line");
            line.OpenPanel();
            await Until(() => Words(w).Contains("Get it, 70 MB"));
            Assert.Contains("Version 1.1.0 is here | You have 1.0.0", Words(w));
            await Shot(w, "update-panel");
            Click(w, "Get");
            await Until(() => Words(w).Contains("Your keys and pages stay as they are."));
            await Shot(w, "update-ready");
        });
    }

    [Fact]
    public async Task Shows_what_is_new_once_and_waits_for_the_wizard()
    {
        await At("1.0.0").LookAsync(cancel: TestContext.Current.CancellationToken);
        await With(At("1.1.0"), async (w, _) =>
        {
            await Until(() => Words(w).Contains("Welcome to 1.1.0"));
            await Shot(w, "update-whats-new");
            w.ShowWizard();
            Assert.False(w.GetVisualDescendants().OfType<WhatsNewView>().Single().IsVisible);
        });
        await With(At("1.1.0"), async (w, _) =>
        {
            await Until(() => Words(w).Contains("Welcome to 1.1.0"));
            Click(w, "Nice");
            Assert.DoesNotContain("Welcome to 1.1.0", Words(w));
        });
        Assert.Null(At("1.1.0").WhatsNew);
    }

    [Fact]
    public Task The_settings_can_switch_it_off() => HeadlessApp.Session.Dispatch(async () =>
    {
        using var session = Session(Plain);
        var updates = At("1.0.0");
        var w = new SettingsWindow(session, updates);
        w.Show();
        await Until(() => Words(w).Contains("Dockhand 1.0.0"));
        Assert.Contains("An Otterwerk app.", Words(w));
        Find<Button>(w, "MadeByOtters").BringIntoView();
        await Shot(w, "update-settings");
        Find<CheckBox>(w, "LookForVersions").IsChecked = false;
        Assert.False(updates.On);
        Click(w, "LookNow");
        await Until(() => Words(w).Contains("Dockhand 1.0.0, 1.1.0 is here"));
        w.Close();
        return true;
    }, CancellationToken.None);
}
