using Dockhand.Core.Connect;
using Dockhand.Host.Linux;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

public sealed class LinuxConnectPromptTests : IDisposable
{
    private const string Service = "org.freedesktop.Notifications", Root = "/org/freedesktop/Notifications";
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-ask-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    private static readonly ConnectApprovalRequest Request = new("feierabend", "Feier<b>abend</b> & co", "/usr/bin/feierabend --deck", "http://127.0.0.1:9000/press", false);

    private static void Answer(DBusConnection desktop, uint id, string? key) => TestBus.Signal(desktop, Root, Service, key is null ? "NotificationClosed" : "ActionInvoked", key is null ? "uu" : "us", (ref MessageWriter w) =>
    {
        w.WriteUInt32(id);
        if (key is null)
            w.WriteUInt32(2);
        else
            w.WriteString(key);
    });

    [Theory]
    [InlineData("dockhand-allow", true)]
    [InlineData("dockhand-deny", false)]
    [InlineData("default", false)] // a click on the text
    [InlineData(null, false)] // closed
    public async Task Only_the_allow_button_is_a_yes(string? press, bool allowed)
    {
        using var bus = TestBus.Start();
        var shown = new TaskCompletionSource<string>();
        var closed = 0;
        using var desktop = await bus.ServeAsync(Service, Root, c =>
        {
            var reader = c.Request.GetBodyReader();
            switch (c.Request.MemberAsString)
            {
                case "GetCapabilities":
                    TestBus.Reply(c, "as", (ref MessageWriter w) => w.WriteArray(new[] { "body", "body-markup", "actions" }));
                    break;
                case "Notify":
                    reader.ReadString();
                    reader.ReadUInt32();
                    reader.ReadString();
                    reader.ReadString();
                    shown.SetResult(reader.ReadString());
                    TestBus.Reply(c, "u", (ref MessageWriter w) => w.WriteUInt32(7));
                    break;
                default:
                    closed++;
                    TestBus.Reply(c);
                    break;
            }
        });
        var answer = LinuxConnectPrompt.AskAsync(await bus.ConnectAsFlatpakAsync(_dir, LinuxTrayTests.FlatpakPermissions()) ?? await bus.ConnectAsync(), Request, TestContext.Current.CancellationToken);
        var text = await shown.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Contains("Feier&lt;b&gt;abend&lt;/b&gt; &amp; co", text);
        Assert.Contains("/usr/bin/feierabend --deck", text);
        Assert.Contains("http://127.0.0.1:9000/press", text);

        // Another notification's button, and another program that pretends to be the desktop.
        Answer(desktop, 6, "dockhand-allow");
        using var other = await bus.ConnectAsync();
        Answer(other, 7, "dockhand-allow");
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.False(answer.IsCompleted);

        Answer(desktop, 7, press);
        Assert.Equal(allowed, await answer.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task Without_an_answer_the_question_goes_away()
    {
        using var bus = TestBus.Start();
        var closed = new TaskCompletionSource();
        using var stop = new CancellationTokenSource();
        using var desktop = await bus.ServeAsync(Service, Root, c =>
        {
            if (c.Request.MemberAsString == "GetCapabilities")
            {
                TestBus.Reply(c, "as", (ref MessageWriter w) => w.WriteArray(new[] { "actions" }));
            }
            else if (c.Request.MemberAsString == "Notify")
            {
                TestBus.Reply(c, "u", (ref MessageWriter w) => w.WriteUInt32(7));
                stop.CancelAfter(300);
            }
            else
            {
                closed.TrySetResult();
                TestBus.Reply(c);
            }
        });
        var bare = await bus.ConnectAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => LinuxConnectPrompt.AskAsync(bare, Request, stop.Token));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }
}
