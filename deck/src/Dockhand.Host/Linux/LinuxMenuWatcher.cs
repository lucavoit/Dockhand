using System.Threading.Channels;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;
using Dockhand.Core.Runtime;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using static Dockhand.Core.Texts;

namespace Dockhand.Host.Linux;

/// <summary>
/// Opens menus and the on-screen deck with shortcuts, takes the shortcuts of extra pads, and follows mouse and
/// keyboard while a menu is open. No Linux desktop lets a program take mouse buttons from others, so those open nothing here.
/// </summary>
internal sealed class LinuxMenuWatcher(SteeredMenu menu, ProfileStore profiles, Integrations integrations, DeckRuntime runtime, IDeckOverlay overlay,
    LinuxFront front, LinuxShortcuts shortcuts, LinuxPointer pointer, ILogger<LinuxMenuWatcher> log) : IHostedService
{
    private readonly Channel<Action> _work = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });
    private Task? _worker;

    // Only used by the worker.
    private readonly RingPresses _presses = new();
    private readonly List<string> _set = [];
    private string _setKey = "", _opens = "";
    private bool _follows;
    private long _at;
    private int _moveQueued;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _worker = Task.Run(WorkAsync, CancellationToken.None);
        menu.OpenChanged += OnOpenChanged;
        profiles.Changed += OnProfileChanged;
        pointer.Moved += OnMoved;
        pointer.Clicked += OnClicked;
        front.Changed += OnFrontChanged;
        Do(ReadSettings);
        OnFrontChanged();
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        menu.OpenChanged -= OnOpenChanged;
        profiles.Changed -= OnProfileChanged;
        pointer.Moved -= OnMoved;
        pointer.Clicked -= OnClicked;
        front.Changed -= OnFrontChanged;
        _work.Writer.TryComplete();
        if (_worker is not null)
            await _worker.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private void Do(Action work) => _work.Writer.TryWrite(work);

    private async Task WorkAsync()
    {
        var work = _work.Reader;
        while (true)
        {
            // Hold and double press are told apart by time.
            if (_presses.DueAt is { } due)
            {
                var wait = Task.Delay((int)Math.Clamp(due - Environment.TickCount64, 0, 1000));
                await Task.WhenAny(work.WaitToReadAsync().AsTask(), wait);
                Run(() => Take(_presses.Tick(Environment.TickCount64)));
            }
            else if (!await work.WaitToReadAsync())
                return;
            while (work.TryRead(out var next))
                Run(next);
            if (work.Completion.IsCompleted)
                return;
        }
    }

    private void Run(Action work)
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

    /// <summary>The page of the program in front.</summary>
    private void OnFrontChanged() => Do(() => runtime.SetFrontApp(front.Program));

    // ---- settings ----

    private void OnProfileChanged(Profile _) => Do(ReadSettings);

    private void ReadSettings()
    {
        var profile = profiles.Current;
        var deck = profile.Popup is { } p ? p.Hotkey : new PopupSettings().Hotkey;
        var inputs = profile.AllInputs().Where(i => i.IsValid).ToList();
        var opens = profile.Menus.Where(m => !integrations.IsMenuOff(m.Value)).SelectMany(m => (m.Value?.OpenWith ?? []).Select(t => (Menu: m.Key, Trigger: t))).ToList();
        var key = string.Join('|', [deck, .. inputs.Select(i => $"{i.Chord}>{i.Control}{i.Index}{i.Kind}"), .. opens.Select(o => $"{o.Menu}>{o.Trigger.Input}>{o.Trigger.How}")]);
        if (key == _setKey)
            return;
        _setKey = key;
        _presses.Reset();
        shortcuts.Remove([.. _set]);
        _set.Clear();
        List<LinuxShortcuts.Shortcut> next = [];
        HashSet<Hotkey> taken = [];

        void Add(string id, string text, string shortcut, Action down, Action? up = null, bool bare = false, bool repeats = false)
        {
            if (Hotkey.Parse(shortcut, bare) is not { } hotkey)
                log.LogWarning("'{Shortcut}' is not a valid shortcut for '{Text}'", shortcut, text);
            else if (!taken.Add(hotkey))
                log.LogWarning("'{Shortcut}' has another job already, not '{Text}'", shortcut, text);
            else
                next.Add(new LinuxShortcuts.Shortcut(id, text, hotkey, down, up, repeats));
        }

        if (!string.IsNullOrWhiteSpace(deck))
            Add("deck", T("On-screen deck", "Deck am Bildschirm"), deck, overlay.Toggle);
        foreach (var (input, i) in inputs.Select((input, i) => (input, i)))
            Add($"input-{i}", T($"Other input: {input.Chord}", $"Andere Eingabe: {Keys(input.Chord!)}"), input.Chord!, () => runtime.Trigger(input), bare: true, repeats: input.Delta is not null);
        foreach (var ((name, trigger), i) in opens.Select((open, i) => (open, i)))
        {
            if (!RingInput.TryParse(trigger.Input, out var parsed))
                log.LogWarning("'{Input}' can't open the menu '{Menu}'", trigger.Input, name);
            else if (parsed.Value.IsMouse)
                log.LogWarning("'{Input}' can't open the menu '{Menu}': on Linux only shortcuts can", trigger.Input, name);
            else
                Add($"menu-{i}", T($"Menu: {name}", $"Menü: {name}"), trigger.Input, () => Do(() => OnShortcut(parsed.Value, name, trigger.How)), () => Do(OnLetGo));
        }
        _set.AddRange(next.Select(s => s.Id));
        shortcuts.Add(next);
    }

    // ---- shortcuts ----

    private void OnShortcut(RingInput input, string opens, string how)
    {
        if (menu.IsOpen)
        {
            menu.Cancel(); // the shortcut also closes it
            return;
        }
        _opens = opens;
        Take(_presses.Down(input, [how], 0, 0, Environment.TickCount64));
    }

    private void OnLetGo() => Take(_presses.Up(null, Environment.TickCount64, out _));

    private void Take(IReadOnlyList<(RingStep Step, RingInput Input)> steps)
    {
        foreach (var (step, _) in steps)
            if (step is RingStep.OpenHeld or RingStep.OpenStaying)
                menu.Open(_opens, held: step == RingStep.OpenHeld);
            else if (step == RingStep.Release)
                menu.Release();
    }

    // ---- while a menu is open ----

    private static (string Id, string Text, int Key)[] Keys =>
    [
        ("open-close", T("Menu: close", "Menü: schließen"), 0x1B), ("open-take", T("Menu: choose", "Menü: auswählen"), 0x0D),
        ("open-right", T("Menu: next", "Menü: weiter"), 0x27), ("open-down", T("Menu: next", "Menü: weiter"), 0x28), ("open-left", T("Menu: previous", "Menü: zurück"), 0x25), ("open-up", T("Menu: previous", "Menü: zurück"), 0x26),
    ];

    private void OnOpenChanged(bool _) => Do(() =>
    {
        var open = menu.IsOpen;
        if (open == _follows)
            return;
        _follows = open;
        pointer.Follow(open);
        if (open)
            shortcuts.Add([.. Keys.Select(k => new LinuxShortcuts.Shortcut(k.Id, k.Text, new Hotkey(0, k.Key), () => Do(() => OnKey(k.Key)), Repeats: true, Brief: true))]);
        else
            shortcuts.Remove([.. Keys.Select(k => k.Id)]);
    });

    private void OnKey(int key)
    {
        if (key == 0x1B)
            menu.Cancel();
        else if (key == 0x0D)
            menu.Confirm();
        else
            menu.Turn(key is 0x27 or 0x28 ? 1 : -1);
    }

    /// <summary>Moves come faster than anything needs them, so only the newest counts.</summary>
    private void OnMoved(int x, int y)
    {
        Interlocked.Exchange(ref _at, ((long)x << 32) | (uint)y);
        if (Interlocked.Exchange(ref _moveQueued, 1) == 0)
            Do(() =>
            {
                Interlocked.Exchange(ref _moveQueued, 0);
                var at = Interlocked.Read(ref _at);
                menu.Move((int)(at >> 32), (int)at);
            });
    }

    private void OnClicked(uint button, int x, int y, bool down)
    {
        if (!down)
            return;
        Do(button switch
        {
            1 when !menu.IsHeld => () => menu.Click(x, y),
            4 => () => menu.Turn(-1),
            5 => () => menu.Turn(1),
            6 or 7 => () => { }, // the wheel sideways
            _ => menu.Cancel,
        });
    }
}
