#pragma warning disable CA1416 // skipped elsewhere; the analyzer can't see that
using System.Text;
using Dockhand.Actions.Desktop;
using Dockhand.Actions.ShareNot;
using Dockhand.Core.Security;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

/// <summary>Load, passwords and screenshots on Linux.</summary>
public sealed class LinuxSystemTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-system-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    private void Put(string path, string text)
    {
        var file = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text + "\n");
    }

    [Fact]
    public void Load_and_temperature_come_from_the_kernel()
    {
        var stats = new LinuxStats(_dir);
        Assert.Equal((null, null, null), (stats.Cpu(), stats.Gpu(), stats.Temperature()));

        Put("proc/stat", "cpu  100 0 100 700 100 0 0 0 0 0\ncpu0 1 2 3 4 5 6 7 8 9 10");
        Assert.Null(stats.Cpu()); // needs two readings
        Put("proc/stat", "cpu  130 0 120 740 110 0 0 0 50 0"); // 50 busy, 50 idle; guests are part of user
        Assert.Equal(50, stats.Cpu());

        Put("sys/class/drm/card0/name", "no load here");
        Put("sys/class/drm/card1/device/gpu_busy_percent", "37");
        Assert.Equal(37, stats.Gpu());

        Put("sys/class/thermal/thermal_zone0/temp", "41000");
        Assert.Equal(41, stats.Temperature());
        Put("sys/class/hwmon/hwmon0/name", "nvme");
        Put("sys/class/hwmon/hwmon0/temp1_input", "71000");
        Put("sys/class/hwmon/hwmon3/name", "k10temp");
        Put("sys/class/hwmon/hwmon3/temp1_input", "56250");
        Assert.Equal(56.25, stats.Temperature());
    }

    [Fact]
    public void A_drive_letter_means_the_users_disk()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only");
        Assert.InRange(SystemStats.DiskUsed("C:") ?? -1, 0, 100);
        Assert.Equal("/", SystemStats.Drive("/"));
    }

    /// <summary>A password store that is locked until the user answers.</summary>
    private sealed class FakeStore
    {
        private const string Root = "/org/freedesktop/secrets", Items = Root + "/collection/main", Prompt = Root + "/prompt/1";
        public readonly Dictionary<string, (string Name, string Value)> Kept = [];
        public bool Locked = true, UserSaysNo;
        public int Questions;
        private DBusConnection? _bus;

        public async Task StartAsync(TestBus bus) => _bus = await bus.ServeAsync("org.freedesktop.secrets", Root, c =>
        {
            var reader = c.Request.GetBodyReader();
            var path = c.Request.PathAsString!;
            switch (c.Request.MemberAsString)
            {
                case "OpenSession":
                    Assert.Equal("plain", reader.ReadString());
                    TestBus.Reply(c, "vo", (ref MessageWriter w) => { w.WriteVariant(""); w.WriteObjectPath(Root + "/session/1"); });
                    break;
                case "ReadAlias":
                    TestBus.Reply(c, "o", (ref MessageWriter w) => w.WriteObjectPath(Items));
                    break;
                case "SearchItems":
                    var wanted = new Dictionary<string, string>();
                    for (var end = reader.ReadDictionaryStart(); reader.HasNext(end);)
                    {
                        reader.AlignStruct();
                        wanted[reader.ReadString()] = reader.ReadString();
                    }
                    Assert.Equal("Dockhand", wanted["application"]);
                    var found = Kept.Where(k => k.Value.Name == wanted["name"]).Select(k => new ObjectPath(k.Key)).ToArray();
                    TestBus.Reply(c, "aoao", (ref MessageWriter w) => { w.WriteArray(Locked ? [] : found); w.WriteArray(Locked ? found : []); });
                    break;
                case "Unlock":
                    TestBus.Reply(c, "aoo", (ref MessageWriter w) => { w.WriteArray(Array.Empty<ObjectPath>()); w.WriteObjectPath(Locked ? Prompt : "/"); });
                    break;
                case "Prompt":
                    Questions++;
                    Locked = UserSaysNo;
                    TestBus.Reply(c);
                    TestBus.Signal(_bus!, Prompt, "org.freedesktop.Secret.Prompt", "Completed", "bv", (ref MessageWriter w) => { w.WriteBool(UserSaysNo); w.WriteVariant(""); });
                    break;
                case "CreateItem":
                    var name = reader.ReadDictionaryOfStringToVariantValue()["org.freedesktop.Secret.Item.Attributes"].GetDictionary<string, string>()["name"];
                    reader.AlignStruct();
                    reader.ReadObjectPathAsString();
                    reader.ReadArrayOfByte();
                    Kept[$"{Items}/{name}"] = (name, Encoding.UTF8.GetString(reader.ReadArrayOfByte()));
                    TestBus.Reply(c, "oo", (ref MessageWriter w) => { w.WriteObjectPath($"{Items}/{name}"); w.WriteObjectPath("/"); });
                    break;
                case "GetSecret":
                    TestBus.Reply(c, "(oayays)", (ref MessageWriter w) =>
                    {
                        w.WriteStructureStart();
                        w.WriteObjectPath(Root + "/session/1");
                        w.WriteArray(Array.Empty<byte>());
                        w.WriteArray(Encoding.UTF8.GetBytes(Kept[path].Value));
                        w.WriteString("text/plain");
                    });
                    break;
                case "Delete":
                    Kept.Remove(path);
                    TestBus.Reply(c, "o", (ref MessageWriter w) => w.WriteObjectPath("/"));
                    break;
            }
        }, children: true);
    }

    [Fact]
    public async Task Secrets_live_in_the_desktops_password_store()
    {
        using var bus = TestBus.Start();
        var desktop = new FakeStore();
        await desktop.StartAsync(bus);
        var sandboxed = await bus.ConnectAsFlatpakAsync(_dir, LinuxTrayTests.FlatpakPermissions());
        await Task.Run(() => // the stand-in answers on the test's thread
        {
            var store = new LinuxSecretStore(async () => sandboxed ?? await bus.ConnectAsync());
            Assert.Null(store.Get("toggl"));
            store.Set("Toggl", "pässword €");
            Assert.Equal(1, desktop.Questions);
            Assert.Equal("pässword €", store.Get("toggl"));
            store.Set("toggl", "new");
            Assert.Equal("new", store.Get("toggl"));

            // Locked, and the user says no: keys that ask again don't ask the user again.
            (desktop.Locked, desktop.UserSaysNo) = (true, true);
            Assert.Null(store.Get("toggl"));
            Assert.Null(store.Get("toggl"));
            Assert.Equal(2, desktop.Questions);
            // But saving one does.
            Assert.Throws<InvalidOperationException>(() => store.Set("toggl", "x"));
            Assert.Equal(3, desktop.Questions);

            desktop.UserSaysNo = false;
            store.Delete("toggl");
            Assert.Empty(desktop.Kept);
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Without_a_password_store_reading_finds_nothing_and_saving_says_why()
    {
        using var bus = TestBus.Start();
        var store = new LinuxSecretStore(async () => await bus.ConnectAsync());
        Assert.Null(store.Get("toggl"));
        Assert.Contains("password store", Assert.Throws<InvalidOperationException>(() => store.Set("toggl", "x")).Message);
    }

    [Theory]
    [InlineData("snip", "RectangularRegion i")]
    [InlineData("screen", "CurrentScreen i")]
    [InlineData("clipboard", "FullScreen i")]
    [InlineData("window", "ActiveWindow iii", "ActiveWindow ii")]
    public async Task Spectacle_takes_the_screenshot_on_kde(string mode, params string[] calls)
    {
        using var bus = TestBus.Start();
        var asked = new List<string>();
        using var spectacle = await bus.ServeAsync("org.kde.Spectacle", "/", c =>
        {
            asked.Add($"{c.Request.MemberAsString} {c.Request.SignatureAsString}");
            if (c.Request.SignatureAsString == "iii") // as before 2024
                c.ReplyError("org.freedesktop.DBus.Error.UnknownMethod", "No such method");
            else
                TestBus.Reply(c);
        });
        await LinuxScreenshot.TakeAsync(mode, await bus.ConnectAsFlatpakAsync(_dir, LinuxTrayTests.FlatpakPermissions()) ?? await bus.ConnectAsync());
        Assert.Equal(calls, asked);
    }

    [Fact]
    public async Task Other_desktops_take_it_through_the_portal()
    {
        using var bus = TestBus.Start();
        var asked = new TaskCompletionSource<bool>();
        using var portal = await bus.ServeAsync("org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", c =>
        {
            var reader = c.Request.GetBodyReader();
            reader.ReadString();
            asked.TrySetResult(reader.ReadDictionaryOfStringToVariantValue()["interactive"].GetBool());
            TestBus.Reply(c, "o", (ref MessageWriter w) => w.WriteObjectPath("/request"));
        });
        await LinuxScreenshot.TakeAsync("snip", await bus.ConnectAsync());
        Assert.True(await asked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }
}
