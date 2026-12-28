#pragma warning disable CA1416 // skipped elsewhere; the analyzer can't see that
using Dockhand.Core.Configuration;
using Dockhand.Host;
using Dockhand.Host.Linux;
using Microsoft.Extensions.Logging.Abstractions;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

public sealed class PortalShortcutsTests : IDisposable
{
    private const string Root = "/org/freedesktop/portal/desktop", Shortcuts = "org.freedesktop.portal.GlobalShortcuts";
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-shortcuts-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    /// <summary>A desktop that notes each set it is asked for.</summary>
    private sealed class FakePortal
    {
        public readonly List<string> Asked = [];
        public string? Refuse;
        public string Session = "";
        private DBusConnection? _bus;

        public async Task StartAsync(TestBus bus) => _bus = await bus.ServeAsync("org.freedesktop.portal.Desktop", Root, c =>
        {
            var reader = c.Request.GetBodyReader();
            switch (c.Request.MemberAsString)
            {
                case "Get":
                    TestBus.Reply(c, "v", (ref MessageWriter w) => w.WriteVariant(1u));
                    return;
                case "Register":
                    TestBus.Reply(c);
                    return;
            }
            var results = new Dictionary<string, VariantValue>();
            var code = 0u;
            var set = new List<string>();
            var binds = c.Request.MemberAsString == "BindShortcuts";
            if (binds)
            {
                Assert.Equal(Session, reader.ReadObjectPathAsString());
                var end = reader.ReadArrayStart(DBusType.Struct);
                while (reader.HasNext(end))
                {
                    reader.AlignStruct();
                    var id = reader.ReadString();
                    var details = reader.ReadDictionaryOfStringToVariantValue();
                    Assert.Equal(id, details["preferred_trigger"].GetString());
                    set.Add($"{id} {details["description"].GetString()}");
                }
                reader.ReadString();
            }
            var options = reader.ReadDictionaryOfStringToVariantValue();
            var sender = c.Request.SenderAsString![1..].Replace('.', '_');
            var request = $"{Root}/request/{sender}/{options["handle_token"].GetString()}";
            if (binds)
            {
                code = Refuse is { } no && set.Any(s => s.StartsWith(no, StringComparison.Ordinal)) ? 1u : 0;
                lock (Asked)
                    Asked.Add(string.Join(", ", set.Order()));
            }
            else
                results["session_handle"] = Session = $"{Root}/session/{sender}/{options["session_handle_token"].GetString()}";
            TestBus.Reply(c, "o", (ref MessageWriter w) => w.WriteObjectPath(request));
            TestBus.Signal(_bus!, request, "org.freedesktop.portal.Request", "Response", "ua{sv}", (ref MessageWriter w) =>
            {
                w.WriteUInt32(code);
                w.WriteDictionary(results);
            });
        });

        public void Tell(string signal, string id, string? session = null) => TestBus.Signal(_bus!, Root, Shortcuts, signal, "osta{sv}", (ref MessageWriter w) =>
        {
            w.WriteObjectPath(session ?? Session);
            w.WriteString(id);
            w.WriteUInt64(1);
            w.WriteDictionary(new Dictionary<string, VariantValue>());
        });
    }

    private LinuxShortcuts Start(TestBus bus) => new(new X11Screen(NullLogger<X11Screen>.Instance), new DeckPaths(Path.Combine(_dir, "profile.json"), _dir), NullLogger<LinuxShortcuts>.Instance)
    {
        Connect = async () => await bus.ConnectAsync(),
        Settle = TimeSpan.FromMilliseconds(100),
    };

    private static LinuxShortcuts.Shortcut Make(string id, string keys, Action down, Action? up = null, bool brief = false) => new(id, id, Hotkey.Parse(keys)!.Value, down, up, Brief: brief);

    [Fact]
    public async Task All_shortcuts_go_into_one_question_and_presses_arrive()
    {
        using var bus = TestBus.Start();
        var portal = new FakePortal();
        await portal.StartAsync(bus);
        var shortcuts = Start(bus);
        await shortcuts.StartAsync(default);
        var heard = new List<string>();
        void Hear(string what)
        {
            lock (heard)
                heard.Add(what);
        }
        shortcuts.Add(Make("deck", "Ctrl+Alt+D", () => Hear("deck")));
        shortcuts.Add(Make("menu", "Win+PageUp", () => Hear("down"), () => Hear("up")));
        await Wait.Until(() => portal.Asked.Count == 1);
        Assert.Equal("CTRL+ALT+d deck, LOGO+Prior menu", portal.Asked[0]);

        // Held down, GNOME says so again and again; and another program's session is not ours.
        portal.Tell("Activated", "CTRL+ALT+d", Root + "/session/other/one");
        portal.Tell("Activated", "LOGO+Prior");
        portal.Tell("Activated", "LOGO+Prior");
        portal.Tell("Deactivated", "LOGO+Prior");
        await Wait.Until(() => heard.Contains("up"));
        Assert.Equal(["down", "up"], heard);

        // The keys of an open menu would be a question each time it opens.
        shortcuts.Add(Make("open-close", "Ctrl+Esc", () => { }, brief: true));
        await Task.Delay(400);
        Assert.Single(portal.Asked);
        await shortcuts.StopAsync(default);
    }

    [Fact]
    public async Task After_a_no_the_allowed_ones_stay_and_it_is_not_asked_again()
    {
        using var bus = TestBus.Start();
        var portal = new FakePortal { Refuse = "CTRL+ALT+k" };
        await portal.StartAsync(bus);
        var shortcuts = Start(bus);
        await shortcuts.StartAsync(default);
        shortcuts.Add(Make("deck", "Ctrl+Alt+D", () => { }));
        await Wait.Until(() => portal.Asked.Count == 1);
        shortcuts.Add(Make("menu", "Ctrl+Alt+K", () => { }));
        await Wait.Until(() => portal.Asked.Count == 3);
        Assert.Equal(["CTRL+ALT+d deck", "CTRL+ALT+d deck, CTRL+ALT+k menu", "CTRL+ALT+d deck"], portal.Asked);
        await Wait.Until(() => File.ReadAllText(Path.Combine(_dir, "shortcuts-allowed.json")).Contains("ALT\\u002Bk"));
        await shortcuts.StopAsync(default);

        // The next start doesn't ask for it, until it is set again.
        portal.Refuse = null;
        shortcuts = Start(bus);
        await shortcuts.StartAsync(default);
        shortcuts.Add(Make("deck", "Ctrl+Alt+D", () => { }), Make("menu", "Ctrl+Alt+K", () => { }));
        await Wait.Until(() => portal.Asked.Count == 4);
        Assert.Equal("CTRL+ALT+d deck", portal.Asked[3]);
        shortcuts.Remove("menu");
        await Wait.Until(() => portal.Asked.Count == 5);
        shortcuts.Add(Make("menu", "Ctrl+Alt+K", () => { }));
        await Wait.Until(() => portal.Asked.Count == 6);
        Assert.Equal("CTRL+ALT+d deck, CTRL+ALT+k menu", portal.Asked[5]);
        await shortcuts.StopAsync(default);
    }
}
