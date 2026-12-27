using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Channels;
using Dockhand.Actions.Desktop;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Dockhand.Host.Tray;

/// <summary>
/// Opens menus from the mouse and keyboard, and follows both while one is open. Mouse buttons need a hook that
/// Windows calls for every mouse event of the PC, so it only exists while a mouse button is set or a menu is
/// open, has a thread of its own that never draws or waits, and hands all work to another one.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class MenuWatcher(SteeredMenu menu, ProfileStore profiles, Integrations integrations, ILogger<MenuWatcher> log) : IHostedService
{
    private readonly Channel<Action> _work = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });
    private readonly ManualResetEventSlim _ready = new();
    private Thread? _thread;

    /// <summary>What one input does.</summary>
    private sealed record MenuOpener(RingInput Input, string Menu, string How, bool InFullScreen);
    private uint _threadId;
    private Task? _worker;

    // Only used on the watcher's thread.
    private readonly RingPresses _presses = new();
    private readonly Dictionary<RingInput, MenuOpener> _buttons = [];
    private readonly Dictionary<int, (int Key, MenuOpener Opener)> _shortcuts = [];
    private readonly HashSet<RingButton> _swallowed = [];
    private readonly HashSet<uint> _swallowedKeys = [];
    private HookProc? _mouseProc, _keyboardProc; // kept alive for the native callbacks
    private IntPtr _mouseHook, _keyboardHook;
    private string _set = "";
    private string _opens = "";
    private int _heldKey;
    private IntPtr _timer;
    private long _hookedAt;

    // Written on the watcher's thread, read by the worker: moves come faster than anything needs them.
    private long _at;
    private int _moveQueued;

    /// <summary>For tests.</summary>
    internal bool WatchesMouse => _mouseHook != IntPtr.Zero;
    internal bool WatchesKeyboard => _keyboardHook != IntPtr.Zero;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _worker = Task.Run(WorkAsync, CancellationToken.None);
        _thread = new Thread(Loop) { IsBackground = true, Name = "Menu input", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
        _ready.Wait(TimeSpan.FromSeconds(5), cancellationToken);
        menu.OpenChanged += OnOpenChanged;
        profiles.Changed += OnProfileChanged;
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        menu.OpenChanged -= OnOpenChanged;
        profiles.Changed -= OnProfileChanged;
        PostThreadMessageW(_threadId, WmQuit, 0, 0);
        _thread?.Join(TimeSpan.FromSeconds(2));
        _work.Writer.TryComplete();
        if (_worker is not null)
            await _worker.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private void OnProfileChanged(Profile _) => PostThreadMessageW(_threadId, SetMessage, 0, 0);

    private void OnOpenChanged(bool _) => PostThreadMessageW(_threadId, OpenMessage, 0, 0);

    private async Task WorkAsync()
    {
        await foreach (var work in _work.Reader.ReadAllAsync())
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                log.LogError(ex, "A menu failed");
            }
        }
    }

    private void Do(Action work) => _work.Writer.TryWrite(work);

    private void Loop()
    {
        try
        {
            SetThreadDpiAwarenessContext(-4); // the hook then reports real pixels
            _threadId = GetCurrentThreadId();
            PeekMessageW(out _, 0, 0, 0, 0); // makes the queue that the other threads post to
            (_mouseProc, _keyboardProc) = (OnMouse, OnKeyboard);
            ReadSettings();
        }
        finally
        {
            _ready.Set();
        }
        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            try
            {
                switch (msg.message)
                {
                    case SetMessage:
                        ReadSettings();
                        break;
                    case OpenMessage:
                        UpdateHooks(menu.IsOpen);
                        break;
                    case WmHotkey when _shortcuts.TryGetValue((int)msg.wParam, out var shortcut):
                        OnShortcut(shortcut.Opener, shortcut.Key);
                        break;
                    case WmTimer:
                        OnTimer();
                        break;
                }
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Watching for menus failed");
            }
        }
        Unhook(ref _mouseHook);
        Unhook(ref _keyboardHook);
        foreach (var id in _shortcuts.Keys)
            UnregisterHotKey(0, id);
    }

    // ---- settings ----

    private void ReadSettings()
    {
        var open = profiles.Current.Menus.Where(m => !integrations.IsMenuOff(m.Value)).SelectMany(m => (m.Value?.OpenWith ?? []).Select(t => (Menu: m.Key, Trigger: t))).ToList();
        var set = string.Join('|', open.Select(o => $"{o.Menu}>{o.Trigger.Input}>{o.Trigger.How}>{o.Trigger.InFullScreen}"));
        if (set != _set)
        {
            _set = set;
            _presses.Reset();
            _buttons.Clear();
            foreach (var id in _shortcuts.Keys)
                UnregisterHotKey(0, id);
            _shortcuts.Clear();
            foreach (var (name, trigger) in open)
                Add(name, trigger);
        }
        UpdateHooks(menu.IsOpen);
    }

    private void Add(string name, MenuTrigger trigger)
    {
        if (!RingInput.TryParse(trigger.Input, out var parsed) || !parsed.Value.IsAllowed)
        {
            log.LogWarning("'{Input}' can't open the menu '{Menu}'", trigger.Input, name);
            return;
        }
        var input = parsed.Value;
        var opener = new MenuOpener(input, name, trigger.How, trigger.InFullScreen);
        if (_buttons.ContainsKey(input) || _shortcuts.Values.Any(s => s.Opener.Input == input))
        {
            log.LogWarning("'{Input}' opens another menu already, not '{Menu}'", trigger.Input, name);
            return;
        }
        if (input.IsMouse)
        {
            _buttons[input] = opener;
            return;
        }
        int key;
        try
        {
            key = WindowsInput.ParseChord(input.Key!)[0];
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException)
        {
            log.LogWarning("'{Input}' can't open the menu '{Menu}': unknown key", trigger.Input, name);
            return;
        }
        var modifiers = (input.Modifiers.HasFlag(RingModifiers.Alt) ? 1 : 0) | (input.Modifiers.HasFlag(RingModifiers.Ctrl) ? 2 : 0)
            | (input.Modifiers.HasFlag(RingModifiers.Shift) ? 4 : 0) | (input.Modifiers.HasFlag(RingModifiers.Win) ? 8 : 0);
        var id = _shortcuts.Count + 1;
        if (RegisterHotKey(0, id, modifiers | ModNoRepeat, key))
            _shortcuts[id] = (key, opener);
        else
            log.LogWarning("The shortcut {Input} for the menu '{Menu}' is taken by another app", trigger.Input, name);
    }

    private void UpdateHooks(bool open)
    {
        // They stay until what they kept from the other programs is let go, so that no release arrives alone.
        Set(ref _mouseHook, open || _buttons.Count > 0 || _swallowed.Count > 0, WhMouseLl, _mouseProc!);
        Set(ref _keyboardHook, open || _swallowedKeys.Count > 0, WhKeyboardLl, _keyboardProc!);
        UpdateTimer();
    }

    private void Set(ref IntPtr hook, bool wanted, int id, HookProc proc)
    {
        if (!wanted)
            Unhook(ref hook);
        else if (hook == 0)
        {
            hook = SetWindowsHookExW(id, proc, GetModuleHandleW(null), 0);
            _hookedAt = Environment.TickCount64;
            if (hook == 0)
                log.LogWarning("Windows won't report the {What} (error {Error}); menus can't follow it", id == WhMouseLl ? "mouse" : "keyboard", Marshal.GetLastWin32Error());
        }
    }

    private static void Unhook(ref IntPtr hook)
    {
        if (hook != 0)
            UnhookWindowsHookEx(hook);
        hook = 0;
    }

    // ---- shortcuts ----

    private void OnShortcut(MenuOpener opener, int key)
    {
        if (menu.IsOpen)
        {
            Do(menu.Cancel); // the shortcut also closes it
            return;
        }
        GetCursorPos(out var at);
        (_heldKey, _opens) = (key, opener.Menu);
        Run(_presses.Down(opener.Input, [opener.How], at.X, at.Y, Environment.TickCount64));
        UpdateTimer();
    }

    /// <summary>Runs often while something is held or waits, and once a minute otherwise.</summary>
    private void UpdateTimer()
    {
        var wait = _presses.Held is { IsMouse: false } ? 15 : _presses.DueAt is { } due ? (int)Math.Clamp(due - Environment.TickCount64, 10, 1000) : _mouseHook != 0 ? 60_000 : 0;
        if (wait > 0)
            _timer = SetTimer(0, _timer, wait, 0); // the same id again moves the timer
        else if (_timer != 0)
        {
            KillTimer(0, _timer);
            _timer = 0;
        }
    }

    private void OnTimer()
    {
        var now = Environment.TickCount64;
        // Windows says when a shortcut is pressed, not when it is let go.
        if (_presses.Held is { IsMouse: false } && (GetAsyncKeyState(_heldKey) & 0x8000) == 0)
            Run(_presses.Up(null, now, out _));
        Run(_presses.Tick(now));
        // Windows drops a hook that once answered too late, without a word. A fresh one costs nothing.
        if (now - _hookedAt > 55_000 && _mouseHook != 0 && _presses is { Held: null, DueAt: null } && _swallowed.Count == 0 && !menu.IsOpen)
        {
            Unhook(ref _mouseHook);
            UpdateHooks(open: false);
            return;
        }
        UpdateTimer();
    }

    // ---- mouse ----

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0 && TakesMouse((int)wParam, Marshal.PtrToStructure<MouseEvent>(lParam)))
                return 1;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "A mouse event failed");
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    /// <summary>True keeps the event from every other program.</summary>
    private bool TakesMouse(int message, MouseEvent e)
    {
        if (e.ExtraInfo == WindowsInput.OwnMark)
            return false; // a click Dockhand passed on, or an action's
        if (message == WmMouseMove)
        {
            if (_presses.Held is not null)
                Run(_presses.Move(e.X, e.Y));
            if (menu.IsOpen)
                QueueMove(e.X, e.Y);
            return false; // the pointer moves as always
        }
        if (message == WmMouseWheel)
        {
            if (!menu.IsOpen)
                return false;
            var up = unchecked((short)(e.Data >> 16)) > 0;
            Do(() => menu.Turn(up ? -1 : 1));
            return true;
        }
        if (Decode(message, e.Data) is not var (button, down))
            return false;
        if (!down)
        {
            if (_swallowed.Remove(button))
            {
                PostThreadMessageW(_threadId, OpenMessage, 0, 0); // the hook may go now
                return true;
            }
            var steps = _presses.Up(button, Environment.TickCount64, out var mine);
            if (steps.Any(s => s.Step == RingStep.Release))
                QueueMove(e.X, e.Y); // where it was let go counts
            Run(steps);
            UpdateTimer();
            return mine;
        }
        _swallowed.Remove(button); // its release got lost, e.g. while the PC was locked
        if (menu.IsOpen)
        {
            _swallowed.Add(button);
            if (button == RingButton.Left && !menu.IsHeld)
                Do(() => menu.Click(e.X, e.Y));
            else
                Do(menu.Cancel);
            return true;
        }
        var input = new RingInput(HeldModifiers(), button, null);
        if (!_buttons.TryGetValue(input, out var opener) || (!opener.InFullScreen && RingScreen.FullScreenInFront()))
            return false;
        if ((input.Modifiers & (RingModifiers.Alt | RingModifiers.Win)) != 0)
            Do(() => WindowsInput.Tap(NoKey)); // or letting go of them would open the program's menu bar or Start
        _opens = opener.Menu;
        Run(_presses.Down(input, [opener.How], e.X, e.Y, Environment.TickCount64));
        UpdateTimer();
        return true;
    }

    private static (RingButton Button, bool Down)? Decode(int message, uint data) => message switch
    {
        0x0201 => (RingButton.Left, true),
        0x0202 => (RingButton.Left, false),
        0x0204 => (RingButton.Right, true),
        0x0205 => (RingButton.Right, false),
        0x0207 => (RingButton.Middle, true),
        0x0208 => (RingButton.Middle, false),
        0x020B => (data >> 16 == 1 ? RingButton.Back : RingButton.Forward, true),
        0x020C => (data >> 16 == 1 ? RingButton.Back : RingButton.Forward, false),
        _ => null,
    };

    private void QueueMove(int x, int y)
    {
        Interlocked.Exchange(ref _at, ((long)x << 32) | (uint)y);
        if (Interlocked.Exchange(ref _moveQueued, 1) == 1)
            return;
        Do(() =>
        {
            Interlocked.Exchange(ref _moveQueued, 0);
            var at = Interlocked.Read(ref _at);
            menu.Move((int)(at >> 32), (int)at);
        });
    }

    private void Run(IReadOnlyList<(RingStep Step, RingInput Input)> steps)
    {
        var opens = _opens;
        foreach (var (step, input) in steps)
        {
            switch (step)
            {
                case RingStep.OpenHeld:
                    Do(() => menu.Open(opens, held: true));
                    break;
                case RingStep.OpenStaying:
                    Do(() => menu.Open(opens, held: false));
                    break;
                case RingStep.Release:
                    Do(menu.Release);
                    break;
                case RingStep.PassClick when input.Button is { } button:
                    Do(() => WindowsInput.Click(Native(button)));
                    break;
                case RingStep.PassDown when input.Button is { } button:
                    Do(() => WindowsInput.Press(Native(button)));
                    break;
            }
        }
    }

    private static WindowsInput.MouseButton Native(RingButton button) => button switch
    {
        RingButton.Right => WindowsInput.MouseButton.Right,
        RingButton.Middle => WindowsInput.MouseButton.Middle,
        RingButton.Back => WindowsInput.MouseButton.Back,
        RingButton.Forward => WindowsInput.MouseButton.Forward,
        _ => WindowsInput.MouseButton.Left,
    };

    private static RingModifiers HeldModifiers()
    {
        static bool Held(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
        return (Held(0x11) ? RingModifiers.Ctrl : 0) | (Held(0x12) ? RingModifiers.Alt : 0) | (Held(0x10) ? RingModifiers.Shift : 0)
            | (Held(0x5B) || Held(0x5C) ? RingModifiers.Win : 0);
    }

    // ---- keyboard, while it is open ----

    private IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0 && TakesKey((int)wParam, (uint)Marshal.ReadInt32(lParam, 0), injected: (Marshal.ReadInt32(lParam, 8) & 0x10) != 0))
                return 1;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "A key failed");
        }
        return CallNextHookEx(0, code, wParam, lParam);
    }

    private bool TakesKey(int message, uint key, bool injected)
    {
        if (message is WmKeyUp or WmSysKeyUp)
        {
            if (!_swallowedKeys.Remove(key))
                return false;
            PostThreadMessageW(_threadId, OpenMessage, 0, 0);
            return true;
        }
        if (injected || !menu.IsOpen || message is not (WmKeyDown or WmSysKeyDown))
            return false;
        Action? work = key switch
        {
            0x1B => menu.Cancel,
            0x0D => menu.Confirm,
            0x27 or 0x28 => () => menu.Turn(1), // right, down
            0x25 or 0x26 => () => menu.Turn(-1), // left, up
            _ => null,
        };
        if (work is null)
            return false;
        _swallowedKeys.Add(key);
        Do(work);
        return true;
    }

    // ---- Win32 ----

    private const int SetMessage = 0x8001, OpenMessage = 0x8002, WmQuit = 0x12, WmHotkey = 0x312, WmTimer = 0x113;
    private const int WmMouseMove = 0x200, WmMouseWheel = 0x20A, WmKeyDown = 0x100, WmKeyUp = 0x101, WmSysKeyDown = 0x104, WmSysKeyUp = 0x105;
    /// <summary>A key code that means nothing to any program.</summary>
    private const ushort NoKey = 0xE8;
    private const int WhKeyboardLl = 13, WhMouseLl = 14, ModNoRepeat = 0x4000;

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct Msg { public IntPtr hwnd; public int message; public IntPtr wParam; public IntPtr lParam; public int time; public Point pt; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseEvent { public int X, Y; public uint Data, Flags, Time; public IntPtr ExtraInfo; }

    [DllImport("user32.dll")] private static extern int GetMessageW(out Msg msg, IntPtr hwnd, int min, int max);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out Msg msg, IntPtr hwnd, int min, int max, int remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(uint thread, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookExW(int id, HookProc proc, IntPtr module, int thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern IntPtr SetTimer(IntPtr hwnd, IntPtr id, int ms, IntPtr proc);
    [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr hwnd, IntPtr id);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);
}
