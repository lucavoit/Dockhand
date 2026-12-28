using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Channels;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Desktop;

/// <summary>
/// One thing a keyboard or mouse does. A key is named by its place (<see cref="Key"/>, the kernel's number) or by what
/// it writes in the user's layout (<see cref="Symbol"/>, an X11 keysym).
/// </summary>
internal readonly record struct InputStep(StepKind Kind, int A, int B = 0, bool Down = false);

internal enum StepKind
{
    Key,
    Symbol,
    Button,
    /// <summary>A is the notches down, B those to the right.</summary>
    Wheel,
    MoveBy,
    MoveTo,
}

/// <summary>Where the steps go. Opening may ask the user first.</summary>
internal interface ILinuxInputTarget : IDisposable
{
    Task SendAsync(IReadOnlyList<InputStep> steps);

    /// <summary>The desktop took the permission back; the next press asks again.</summary>
    bool Closed { get; }

    /// <summary>After this long without a press it is closed, and opened again for the next. Null keeps it open.</summary>
    TimeSpan? Rest { get; }
}

/// <summary>
/// Key presses and mouse events on Linux. On Wayland the desktop's portal passes them on, after asking the user once;
/// on X11 any program may send them.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxInput(Func<Task<ILinuxInputTarget>> open)
{
    private const int OpenMs = 1500;

    public static readonly LinuxInput Shared = new(OpenAsync);

    private readonly object _gate = new();
    private readonly Channel<(ILinuxInputTarget Target, IReadOnlyList<InputStep> Steps)> _queue = Channel.CreateUnbounded<(ILinuxInputTarget, IReadOnlyList<InputStep>)>();
    private Task<ILinuxInputTarget>? _target;
    private Task? _sending;

    private static async Task<ILinuxInputTarget> OpenAsync() =>
        Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is null or "" && Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 } display
            ? new X11Input(display)
            : await PortalInput.OpenAsync(await LinuxBus.ConnectAsync(), PortalInput.TokenFile,
                IsDesktop("KDE"), IsDesktop("GNOME") ? TimeSpan.FromSeconds(10) : null);

    private static bool IsDesktop(string name) => (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Contains(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sends the steps in order. While the desktop still asks the user, they are dropped and the key shows an error:
    /// typed later, they could end up in another window.
    /// </summary>
    public void Send(IReadOnlyList<InputStep> steps)
    {
        while (!TrySend(steps))
        {
        }
    }

    /// <summary>False when the target went to rest just now.</summary>
    private bool TrySend(IReadOnlyList<InputStep> steps)
    {
        Task<ILinuxInputTarget> opening;
        lock (_gate)
        {
            if (_target is null || _target.IsFaulted || _target is { IsCompletedSuccessfully: true, Result.Closed: true })
            {
                if (_target is { IsCompletedSuccessfully: true })
                    _target.Result.Dispose();
                _target = Task.Run(open);
            }
            opening = _target;
            _sending ??= Task.Run(WorkAsync);
        }
        try
        {
            if (!opening.Wait(OpenMs))
                throw new InvalidOperationException(T("The desktop asks whether Dockhand may control the keyboard and mouse. Allow it (on GNOME: turn on Allow Remote Interaction, then Share), then press again.", "Der Desktop fragt, ob Dockhand Tastatur und Maus steuern darf. Erlaub es (in GNOME: Interaktion aus der Ferne einschalten, dann Teilen) und drück dann noch einmal."));
        }
        catch (AggregateException ex)
        {
            throw new InvalidOperationException(ex.InnerException!.Message, ex.InnerException);
        }
        lock (_gate)
            return ReferenceEquals(_target, opening) && _queue.Writer.TryWrite((opening.Result, steps));
    }

    private async Task WorkAsync()
    {
        TimeSpan? rest = null;
        var held = new HashSet<(StepKind, int)>();
        while (true)
        {
            // A key that is still down keeps it open: closing would let it go.
            var more = _queue.Reader.WaitToReadAsync().AsTask();
            if (rest is { } time && held.Count == 0 && await Task.WhenAny(more, Task.Delay(time)) != more)
            {
                rest = null;
                Rest();
            }
            await more;
            if (!_queue.Reader.TryRead(out var next))
                continue;
            var (target, steps) = next;
            rest = target.Rest;
            foreach (var step in steps.Where(s => s.Kind is StepKind.Key or StepKind.Symbol or StepKind.Button))
                _ = step.Down ? held.Add((step.Kind, step.A)) : held.Remove((step.Kind, step.A));
            try
            {
                await target.SendAsync(steps).WaitAsync(TimeSpan.FromSeconds(10));
            }
            catch (Exception)
            {
                // Whatever it was, later presses must still get through. The target says that it is closed, and the next press opens a new one.
            }
        }
    }

    private void Rest()
    {
        lock (_gate)
        {
            if (_target is not { IsCompletedSuccessfully: true } || _queue.Reader.TryPeek(out _))
                return;
            _target.Result.Dispose();
            _target = null;
        }
    }

    // ---- which key ----

    // By place on a US keyboard, in the kernel's order.
    private static readonly Dictionary<int, int> Places = new()
    {
        [0x1B] = 1, [0xBD] = 12, [0xBB] = 13, [0x08] = 14, [0x09] = 15, [0xDB] = 26, [0xDD] = 27, [0x0D] = 28, [0x11] = 29,
        [0xBA] = 39, [0xDE] = 40, [0xC0] = 41, [0x10] = 42, [0xDC] = 43, [0xBC] = 51, [0xBE] = 52, [0xBF] = 53, [0x12] = 56, [0x20] = 57, [0x14] = 58,
        [0x2C] = 99, [0x24] = 102, [0x26] = 103, [0x21] = 104, [0x25] = 105, [0x27] = 106, [0x23] = 107, [0x28] = 108, [0x22] = 109, [0x2D] = 110, [0x2E] = 111,
        [0xAD] = 113, [0xAE] = 114, [0xAF] = 115, [0x5B] = 125, [0xB0] = 163, [0xB3] = 164, [0xB1] = 165, [0xB2] = 166,
    };

    /// <summary>The kernel's number for the key that shortcuts name by its Windows code, or null.</summary>
    public static int? Place(int key) => key switch
    {
        >= 'A' and <= 'Z' when "QWERTYUIOP".IndexOf((char)key) is >= 0 and var i => 16 + i,
        >= 'A' and <= 'Z' when "ASDFGHJKL".IndexOf((char)key) is >= 0 and var i => 30 + i,
        >= 'A' and <= 'Z' => 44 + "ZXCVBNM".IndexOf((char)key),
        '0' => 11,
        >= '1' and <= '9' => key - '1' + 2,
        >= 0x70 and <= 0x79 => 59 + key - 0x70,
        0x7A or 0x7B => 87 + key - 0x7A,
        >= 0x7C and <= 0x87 => 183 + key - 0x7C,
        _ => Places.TryGetValue(key, out var place) ? place : null,
    };

    /// <summary>Letters go by what they write, so Ctrl+Z is right on a German keyboard too; games want the place.</summary>
    public static InputStep Press(int key, bool down, bool byPlace) =>
        !byPlace && key is >= 'A' and <= 'Z' ? new(StepKind.Symbol, key + 32, Down: down)
        : Place(key) is { } place ? new(StepKind.Key, place, Down: down)
        : throw new InvalidOperationException(T("Linux has no such key.", "Linux hat keine solche Taste."));

    public static IEnumerable<InputStep> Write(string text)
    {
        foreach (var rune in text.ReplaceLineEndings("\n").EnumerateRunes())
        {
            var symbol = Symbol(rune);
            yield return new(StepKind.Symbol, symbol, Down: true);
            yield return new(StepKind.Symbol, symbol);
        }
    }

    /// <summary>The keysym that writes a character. Old ones have numbers of their own, which xkbcommon knows.</summary>
    internal static int Symbol(Rune rune)
    {
        switch (rune.Value)
        {
            case '\n': return 0xff0d;
            case '\t': return 0xff09;
            case (>= 0x20 and <= 0x7e) or (>= 0xa0 and <= 0xff): return rune.Value;
            case 0x20ac: return 0x20ac;
        }
        try
        {
            if (xkb_utf32_to_keysym((uint)rune.Value) is > 0 and var known)
                return (int)known;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }
        return 0x01000000 | rune.Value;
    }

    [DllImport("libxkbcommon.so.0")]
    private static extern uint xkb_utf32_to_keysym(uint character);
}

/// <summary>
/// The desktop's own way to let a program press keys (the RemoteDesktop portal). It works from inside a Flatpak and
/// without root. The user allows it once; the token in <see cref="TokenFile"/> spares the question after a restart.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class PortalInput : ILinuxInputTarget
{
    private const string Desktop = LinuxPortal.Name, Root = LinuxPortal.Root, Remote = "org.freedesktop.portal.RemoteDesktop";
    private const uint Keyboard = 1, Pointer = 2, UntilRevoked = 2;
    private const int NotchPixels = 15, FromCorner = 200;

    private readonly DBusConnection _bus;
    private readonly List<IDisposable> _watches = [];
    private readonly bool _isKde;
    private string _session = "";

    private PortalInput(DBusConnection bus, bool isKde, TimeSpan? rest) => (_bus, _isKde, Rest) = (bus, isKde, rest);

    public static string TokenFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Dockhand", "input-permission");

    public bool Closed { get; private set; }

    /// <summary>GNOME shows an orange sign in the panel for as long as a program may press keys.</summary>
    public TimeSpan? Rest { get; }

    public static async Task<ILinuxInputTarget> OpenAsync(DBusConnection? bus, string tokenFile, bool isKde, TimeSpan? rest = null)
    {
        if (bus is null)
            throw new InvalidOperationException(T("No desktop session to press keys in.", "Es gibt keine Desktop-Sitzung, in der Tasten gedrückt werden können."));
        var input = new PortalInput(bus, isKde, rest);
        try
        {
            await input.StartAsync(tokenFile);
            return input;
        }
        catch (Exception ex)
        {
            input.Dispose();
            throw ex is DBusErrorReplyException ? new InvalidOperationException(T($"This desktop doesn't let programs press keys ({ex.Message}).", $"Dieser Desktop lässt Programme keine Tasten drücken ({ex.Message})."), ex) : ex;
        }
    }

    private async Task StartAsync(string tokenFile)
    {
        var created = await AskAsync("CreateSession", "a{sv}", (ref MessageWriter _) => { }, new() { ["session_handle_token"] = "dockhand" + Guid.NewGuid().ToString("N") });
        _session = created["session_handle"].GetString();
        _watches.Add(await _bus.OnAsync(Desktop, _session, "org.freedesktop.portal.Session", "Closed", static (_, _) => true, _ => Closed = true));
        _watches.Add(await _bus.WatchServiceAsync(Desktop, there => Closed |= !there));

        var devices = new Dictionary<string, VariantValue> { ["types"] = Keyboard | Pointer, ["persist_mode"] = UntilRevoked };
        if (File.Exists(tokenFile) && (await File.ReadAllTextAsync(tokenFile)).Trim() is { Length: > 0 } token)
            devices["restore_token"] = token;
        await AskAsync("SelectDevices", "oa{sv}", (ref MessageWriter w) => w.WriteObjectPath(_session), devices);
        var started = await AskAsync("Start", "osa{sv}", (ref MessageWriter w) =>
        {
            w.WriteObjectPath(_session);
            w.WriteString("");
        }, []);
        if (!started.TryGetValue("devices", out var allowed) || (allowed.GetUInt32() & Keyboard) == 0)
            throw new InvalidOperationException(T("The desktop didn't let Dockhand use the keyboard.", "Der Desktop hat Dockhand die Tastatur nicht erlaubt."));
        // Each token works once and comes with the next one.
        if (started.TryGetValue("restore_token", out var next))
            Save(tokenFile, next.GetString());
    }

    private static void Save(string file, string token)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.Delete(file);
            using var stream = new FileStream(file, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite });
            stream.Write(Encoding.UTF8.GetBytes(token));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The desktop asks again after a restart.
        }
    }

    private async Task<Dictionary<string, VariantValue>> AskAsync(string method, string signature, LinuxBus.WriteBody arguments, Dictionary<string, VariantValue> options) =>
        await _bus.AskAsync(Remote, method, signature, arguments, options)
            ?? throw new InvalidOperationException(T("The desktop didn't let Dockhand press keys. Press again to be asked again.", "Der Desktop hat Dockhand keine Tasten drücken lassen. Drück noch einmal, dann fragt er wieder."));

    public async Task SendAsync(IReadOnlyList<InputStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case StepKind.Key:
                    await NotifyAsync("NotifyKeyboardKeycode", "iu", (ref MessageWriter w) => { w.WriteInt32(step.A); w.WriteUInt32(step.Down ? 1u : 0); });
                    break;
                case StepKind.Symbol:
                    await NotifyAsync("NotifyKeyboardKeysym", "iu", (ref MessageWriter w) => { w.WriteInt32(step.A); w.WriteUInt32(step.Down ? 1u : 0); });
                    break;
                case StepKind.Button:
                    await NotifyAsync("NotifyPointerButton", "iu", (ref MessageWriter w) => { w.WriteInt32(step.A); w.WriteUInt32(step.Down ? 1u : 0); });
                    break;
                case StepKind.Wheel:
                    await ScrollAsync(step.A, step.B);
                    break;
                case StepKind.MoveTo:
                    // There is only "by" without recording the screen, so start from the edges, where the pointer stops.
                    // Not from the top left corner: resting there opens the overview, and GNOME then holds the pointer to it.
                    await MoveAsync(-100_000, 0);
                    await MoveAsync(FromCorner, 0);
                    await MoveAsync(0, -100_000);
                    await JumpAsync(step.A - FromCorner, step.B);
                    break;
                case StepKind.MoveBy:
                    await JumpAsync(step.A, step.B);
                    break;
            }
        }
    }

    private async Task ScrollAsync(int down, int right)
    {
        foreach (var (axis, notches) in new[] { (0u, down), (1u, right) })
        {
            // KDE (its source, 5.27 to 6.5) takes the notches for pixels.
            var one = Math.Sign(notches) * (_isKde ? NotchPixels : 1);
            for (var i = 0; i < Math.Abs(notches); i++)
                await NotifyAsync("NotifyPointerAxisDiscrete", "ui", (ref MessageWriter w) => { w.WriteUInt32(axis); w.WriteInt32(one); });
        }
    }

    /// <summary>
    /// KDE (seen in KWin 5.27) tells X11 programs about each move twice until the next one, so a click right after a
    /// long one went astray. With a last step of one pixel the error is that pixel.
    /// </summary>
    private async Task JumpAsync(int x, int y)
    {
        var last = (X: Math.Sign(x), Y: Math.Sign(y));
        if (x != last.X || y != last.Y)
            await MoveAsync(x - last.X, y - last.Y);
        await MoveAsync(last.X, last.Y);
    }

    private Task MoveAsync(double x, double y) => NotifyAsync("NotifyPointerMotion", "dd", (ref MessageWriter w) => { w.WriteDouble(x); w.WriteDouble(y); });

    private Task NotifyAsync(string method, string signature, LinuxBus.WriteBody arguments) =>
        _bus.CallAsync(Desktop, Root, Remote, method, "oa{sv}" + signature, (ref MessageWriter w) =>
        {
            w.WriteObjectPath(_session);
            w.WriteDictionary(new Dictionary<string, VariantValue>());
            arguments(ref w);
        });

    public void Dispose()
    {
        Closed = true;
        foreach (var watch in _watches)
            watch.Dispose();
        _bus.Dispose(); // ends the session
    }
}

/// <summary>The XTEST extension of X11.</summary>
[SupportedOSPlatform("linux")]
internal sealed class X11Input : ILinuxInputTarget
{
    private const int ShiftKey = 42, AltGr = 100, FirstKey = 8; // X11 counts the kernel's keys from 8

    private readonly nint _display;
    private readonly byte _lastKey;

    public X11Input(string display)
    {
        _display = XOpenDisplay(display);
        if (_display == 0)
            throw new InvalidOperationException(T("No screen to press keys on.", "Kein Bildschirm, auf dem Tasten gedrückt werden können."));
        _ = XDisplayKeycodes(_display, out _, out var last);
        _lastKey = (byte)last;
    }

    public bool Closed => false;

    public TimeSpan? Rest => null;

    public Task SendAsync(IReadOnlyList<InputStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step.Kind)
            {
                case StepKind.Key:
                    _ = XTestFakeKeyEvent(_display, (uint)(step.A + FirstKey), step.Down, 0);
                    break;
                case StepKind.Symbol:
                    Press(step.A, step.Down);
                    break;
                case StepKind.Button:
                    _ = XTestFakeButtonEvent(_display, step.A switch { 0x111 => 3, 0x112 => 2, 0x113 => 8, 0x114 => 9, _ => 1 }, step.Down, 0);
                    break;
                case StepKind.Wheel:
                    Turn(step.A > 0 ? 5u : 4u, Math.Abs(step.A));
                    Turn(step.B > 0 ? 7u : 6u, Math.Abs(step.B));
                    break;
                case StepKind.MoveTo:
                    _ = XTestFakeMotionEvent(_display, -1, step.A, step.B, 0);
                    break;
                case StepKind.MoveBy:
                    _ = XTestFakeRelativeMotionEvent(_display, step.A, step.B, 0);
                    break;
            }
        }
        _ = XSync(_display, false);
        return Task.CompletedTask;
    }

    private void Turn(uint button, int notches)
    {
        for (var i = 0; i < notches; i++)
        {
            _ = XTestFakeButtonEvent(_display, button, true, 0);
            _ = XTestFakeButtonEvent(_display, button, false, 0);
        }
    }

    /// <summary>Presses the key that writes the symbol, with Shift or AltGr where the layout needs them.</summary>
    private void Press(int symbol, bool down)
    {
        for (var level = 0; level < 4; level++)
        {
            for (int key = FirstKey; key <= _lastKey; key++)
            {
                if (XkbKeycodeToKeysym(_display, (byte)key, 0, level) != (nuint)symbol)
                    continue;
                if (down)
                    Hold(level, true);
                _ = XTestFakeKeyEvent(_display, (uint)key, down, 0);
                if (!down)
                    Hold(level, false);
                return;
            }
        }
    }

    private void Hold(int level, bool down)
    {
        if ((level & 1) != 0)
            _ = XTestFakeKeyEvent(_display, ShiftKey + FirstKey, down, 0);
        if ((level & 2) != 0)
            _ = XTestFakeKeyEvent(_display, AltGr + FirstKey, down, 0);
    }

    public void Dispose() => _ = XCloseDisplay(_display);

    [DllImport("libX11.so.6")] private static extern nint XOpenDisplay([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(nint display);
    [DllImport("libX11.so.6")] private static extern int XSync(nint display, bool discard);
    [DllImport("libX11.so.6")] private static extern int XDisplayKeycodes(nint display, out int first, out int last);
    [DllImport("libX11.so.6")] private static extern nuint XkbKeycodeToKeysym(nint display, byte key, int group, int level);
    [DllImport("libXtst.so.6")] private static extern int XTestFakeKeyEvent(nint display, uint key, bool down, nuint delay);
    [DllImport("libXtst.so.6")] private static extern int XTestFakeButtonEvent(nint display, uint button, bool down, nuint delay);
    [DllImport("libXtst.so.6")] private static extern int XTestFakeMotionEvent(nint display, int screen, int x, int y, nuint delay);
    [DllImport("libXtst.so.6")] private static extern int XTestFakeRelativeMotionEvent(nint display, int x, int y, nuint delay);
}
