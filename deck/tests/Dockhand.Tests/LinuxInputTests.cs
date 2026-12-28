#pragma warning disable CA1416 // skipped elsewhere; the analyzer can't see that
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Dockhand.Actions.Desktop;
using Dockhand.Core.Linux;
using Dockhand.Host.Linux;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

public sealed class LinuxInputTests : IDisposable
{
    private const string Root = "/org/freedesktop/portal/desktop";
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-input-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    /// <summary>A desktop's portal that notes what it is told to press.</summary>
    private sealed class FakePortal
    {
        public readonly List<string> Told = [];
        public readonly TaskCompletionSource Answer = new();
        public uint Code;
        public string? Token;
        public int Starts;
        private DBusConnection? _bus;
        private string _session = "";

        public async Task StartAsync(TestBus bus) => _bus = await bus.ServeAsync("org.freedesktop.portal.Desktop", Root, c =>
        {
            var reader = c.Request.GetBodyReader();
            var method = c.Request.MemberAsString!;
            if (method.StartsWith("Notify", StringComparison.Ordinal))
            {
                Assert.Equal(_session, reader.ReadObjectPathAsString());
                reader.ReadDictionaryOfStringToVariantValue();
                var text = c.Request.SignatureAsString![6..] switch
                {
                    "iu" => $"{reader.ReadInt32():x} {reader.ReadUInt32()}",
                    "ui" => $"{reader.ReadUInt32()} {reader.ReadInt32()}",
                    _ => FormattableString.Invariant($"{reader.ReadDouble()} {reader.ReadDouble()}"),
                };
                lock (Told)
                    Told.Add($"{method[6..]} {text}");
                TestBus.Reply(c);
                return;
            }
            if (method != "CreateSession")
                Assert.Equal(_session, reader.ReadObjectPathAsString());
            if (method == "Start")
                reader.ReadString();
            var options = reader.ReadDictionaryOfStringToVariantValue();
            var sender = c.Request.SenderAsString![1..].Replace('.', '_');
            var request = $"{Root}/request/{sender}/{options["handle_token"].GetString()}";
            var results = new Dictionary<string, VariantValue>();
            if (method == "CreateSession")
                results["session_handle"] = _session = $"{Root}/session/{sender}/{options["session_handle_token"].GetString()}";
            else if (method == "SelectDevices")
                Token = options.TryGetValue("restore_token", out var token) ? token.GetString() : null;
            else
                (results["devices"], results["restore_token"]) = (3u, $"token {++Starts}");
            TestBus.Reply(c, "o", (ref MessageWriter w) => w.WriteObjectPath(request));
            _ = (method == "Start" && Token is null ? Answer.Task : Task.CompletedTask).ContinueWith(_ => TestBus.Signal(_bus!, request, "org.freedesktop.portal.Request", "Response", "ua{sv}", (ref MessageWriter w) =>
            {
                w.WriteUInt32(Code);
                w.WriteDictionary(results);
            }), TaskScheduler.Default);
        });

        public void Close() => TestBus.Signal(_bus!, _session, "org.freedesktop.portal.Session", "Closed");
    }

    /// <summary>On a thread of its own, since the stand-in answers on the test's.</summary>
    private static Task<InvalidOperationException> SendFails(LinuxInput input, InputStep[] steps) =>
        Task.Run(() => Assert.Throws<InvalidOperationException>(() => input.Send(steps)));

    [Theory]
    [InlineData(false, "PointerAxisDiscrete 0 1", "PointerAxisDiscrete 0 1")]
    [InlineData(true, "PointerAxisDiscrete 0 15", "PointerAxisDiscrete 0 15")]
    public async Task The_desktop_is_asked_once_and_then_presses_the_keys(bool isKde, params string[] wheel)
    {
        using var bus = TestBus.Start();
        var portal = new FakePortal();
        await portal.StartAsync(bus);
        var token = Path.Combine(_dir, "data", "permission");
        var input = new LinuxInput(async () => await PortalInput.OpenAsync(await bus.ConnectAsync(), token, isKde));

        // The question is on the screen: nothing may be typed later, when another window is in front.
        var waits = await SendFails(input, [.. LinuxInput.Write("secret")]);
        Assert.Contains("Allow it", waits.Message);
        portal.Answer.SetResult();
        await Wait.Until(() => File.Exists(token));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(token));

        input.Send([LinuxInput.Press(0x11, true, false), LinuxInput.Press('Z', true, false), LinuxInput.Press('Z', false, false), LinuxInput.Press(0x11, false, false)]);
        input.Send([LinuxInput.Press('Z', true, byPlace: true), new(StepKind.Button, 0x110, Down: true), new(StepKind.Wheel, 2), new(StepKind.MoveTo, 70, 50)]);
        await Wait.Until(() => portal.Told.Count == 11 + wheel.Length);
        Assert.Equal(["KeyboardKeycode 1d 1", "KeyboardKeysym 7a 1", "KeyboardKeysym 7a 0", "KeyboardKeycode 1d 0", "KeyboardKeycode 2c 1",
            "PointerButton 110 1", .. wheel, "PointerMotion -100000 0", "PointerMotion 200 0", "PointerMotion 0 -100000", "PointerMotion -129 49", "PointerMotion -1 1"], portal.Told);

        // The user ends it in the panel; the next press opens it again with the token.
        portal.Close();
        await Task.Run(() => Wait.Until(() =>
        {
            input.Send([]);
            return portal.Starts == 2;
        }));
        Assert.Equal("token 1", portal.Token);
        await Wait.Until(() => File.ReadAllText(token) == "token 2");
    }

    [Fact]
    public async Task On_gnome_it_ends_when_idle_but_not_while_a_key_is_down()
    {
        using var bus = TestBus.Start();
        var portal = new FakePortal();
        portal.Answer.SetResult();
        await portal.StartAsync(bus);
        var closed = 0;
        var input = new LinuxInput(async () => new Counted(await PortalInput.OpenAsync(await bus.ConnectAsync(), Path.Combine(_dir, "permission"), false, TimeSpan.FromMilliseconds(100)), () => closed++));
        await Task.Run(() => input.Send([LinuxInput.Press('A', true, false)]));
        await Task.Delay(400);
        Assert.Equal(0, closed);
        await Task.Run(() => input.Send([LinuxInput.Press('A', false, false)]));
        await Wait.Until(() => closed == 1);

        await Task.Run(() => input.Send([LinuxInput.Press('B', true, false), LinuxInput.Press('B', false, false)]));
        await Wait.Until(() => portal.Told.Count == 4);
        Assert.Equal((2, "token 1"), (portal.Starts, portal.Token));
    }

    private sealed class Counted(ILinuxInputTarget target, Action closed) : ILinuxInputTarget
    {
        public bool Closed => target.Closed;
        public TimeSpan? Rest => target.Rest;
        public Task SendAsync(IReadOnlyList<InputStep> steps) => target.SendAsync(steps);

        public void Dispose()
        {
            target.Dispose();
            closed();
        }
    }

    [Fact]
    public async Task A_no_is_an_error_and_the_next_press_asks_again()
    {
        using var bus = TestBus.Start();
        var portal = new FakePortal { Code = 1 };
        portal.Answer.SetResult();
        await portal.StartAsync(bus);
        var opened = 0;
        var input = new LinuxInput(async () =>
        {
            opened++;
            return await PortalInput.OpenAsync(await bus.ConnectAsync(), Path.Combine(_dir, "permission"), isKde: true);
        });
        Assert.Contains("didn't let", (await SendFails(input, [])).Message);
        await SendFails(input, []);
        Assert.Equal(2, opened);
        Assert.Empty(portal.Told);
    }

    [Fact]
    public void Every_key_a_shortcut_can_have_exists_on_linux()
    {
        string[] keys = ["A", "Q", "Z", "M", "0", "1", "9", "F1", "F10", "F11", "F12", "F13", "F24", "Ctrl", "Shift", "Alt", "Win", "Enter", "Tab", "Esc", "Space", "Backspace", "Delete",
            "Insert", "Home", "End", "PageUp", "PageDown", "Left", "Up", "Right", "Down", "PrintScreen", "CapsLock", "`", "/", ";", "=", ",", "-", ".", "[", "\\", "]", "'",
            "VolumeMute", "VolumeDown", "VolumeUp", "MediaNext", "MediaPrevious", "MediaStop", "MediaPlayPause"];
        var places = keys.Select(k => LinuxInput.Place(WindowsInput.ParseChord(k)[0])).ToList();
        Assert.DoesNotContain(null, places);
        Assert.Equal(places.Count, places.Distinct().Count());
        Assert.Equal([30, 16, 44, 50, 11, 2, 10, 59, 68, 87, 88, 183, 194], places.Take(13).Select(p => p!.Value));
    }

    [Theory]
    [InlineData("a", 0x61)]
    [InlineData("ß", 0xdf)]
    [InlineData("€", 0x20ac)]
    [InlineData("\n", 0xff0d)]
    [InlineData("😀", 0x0101f600)]
    public void Characters_have_the_number_x11_gave_them(string text, int symbol) =>
        Assert.Equal(symbol, LinuxInput.Symbol(text.EnumerateRunes().First()));

    [Fact]
    public async Task X11_types_in_the_users_layout()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/usr/bin/Xvfb") && File.Exists("/usr/bin/setxkbmap") && NativeLibrary.TryLoad("libXtst.so.6", out _), "needs Xvfb, setxkbmap and libXtst");
        using var server = Process.Start(new ProcessStartInfo("/usr/bin/Xvfb", ["-displayfd", "1", "-screen", "0", "800x600x24", "-nolisten", "tcp"]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        try
        {
            server.BeginErrorReadLine();
            var name = ":" + server.StandardOutput.ReadLine();
            // Keep one connection open: without any, the server resets and forgets the layout.
            var display = X11.XOpenDisplay(name);
            await Process.Start("/usr/bin/setxkbmap", ["-display", name, "de"]).WaitForExitAsync(TestContext.Current.CancellationToken);
            using var input = new X11Input(name);
            var window = XCreateSimpleWindow(display, X11.XDefaultRootWindow(display), 0, 0, 800, 600, 0, 0, 0);
            X11.XSelectInput(display, window, 1 | X11.ButtonPressMask); // key presses
            X11.XMapRaised(display, window);
            X11.XSync(display, 0);
            await input.SendAsync([new(StepKind.MoveTo, 70, 50), .. LinuxInput.Write("Zy{@ß/"), new(StepKind.Button, 0x111, Down: true), new(StepKind.Button, 0x111), new(StepKind.Wheel, 2)]);
            X11.XQueryPointer(display, X11.XDefaultRootWindow(display), out _, out _, out var x, out var y, out _, out _, out _);
            Assert.Equal((70, 50), (x, y));

            var typed = new StringBuilder();
            var buttons = new List<uint>();
            X11.XSync(display, 0);
            while (X11.XPending(display) > 0)
            {
                X11.XNextEvent(display, out var e);
                if (e.Type == X11.ButtonPress)
                    buttons.Add(e.Detail);
                else if (e.Type == 2 && Level(e.State) is var level && XkbKeycodeToKeysym(display, (byte)e.Detail, 0, level) is < 0x100 and var symbol)
                    typed.Append((char)symbol);
            }
            Assert.Equal("Zy{@ß/", typed.ToString());
            Assert.Equal([3u, 5u, 5u], buttons);
            _ = X11.XCloseDisplay(display);
        }
        finally
        {
            server.Kill();
        }
    }

    private static int Level(uint state) => ((state & 1) != 0 ? 1 : 0) + ((state & 0x80) != 0 ? 2 : 0);

    [DllImport("libX11.so.6")]
    private static extern nuint XkbKeycodeToKeysym(nint display, byte key, int group, int level);

    [DllImport("libX11.so.6")]
    private static extern nint XCreateSimpleWindow(nint display, nint parent, int x, int y, uint width, uint height, uint border, nuint borderColor, nuint color);
}
