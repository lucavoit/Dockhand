using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Microsoft.Extensions.Logging;

namespace Dockhand.Host.Linux;

/// <summary>
/// The on-screen deck on Linux: the same picture and keys as on Windows (<see cref="DeckOverlayModel"/>), in a
/// window that never takes the focus. A click elsewhere can't be seen here, so it closes when another program comes to the front.
/// </summary>
internal sealed class LinuxDeckOverlay : IDeckOverlay, IDisposable
{
    private readonly DeckRuntime _runtime;
    private readonly ProfileStore _profiles;
    private readonly X11Screen _screen;
    private readonly LinuxFront _front;
    private readonly LinuxShortcuts _shortcuts;
    private readonly ILogger<LinuxDeckOverlay> _log;
    private readonly Timer _refresh;

    // Only used on the screen's thread.
    private readonly DeckOverlayModel _model = new();
    private readonly X11Picture _window;
    private WorkArea _area;
    private (Control Control, int By)? _held;

    /// <summary>For tests.</summary>
    internal X11Picture Window => _window;

    public LinuxDeckOverlay(DeckRuntime runtime, ProfileStore profiles, X11Screen screen, LinuxFront front, LinuxShortcuts shortcuts, ILogger<LinuxDeckOverlay> log)
    {
        (_runtime, _profiles, _screen, _front, _shortcuts, _log) = (runtime, profiles, screen, front, shortcuts, log);
        _window = new X11Picture(screen, "Dockhand deck", X11.ButtonPressMask | X11.ButtonReleaseMask | X11.PointerMotionMask, OnMouse);
        _refresh = new Timer(_ => screen.Post(Refresh));
        front.Changed += Close;
    }

    public void Toggle()
    {
        if (!_screen.IsAvailable)
            _log.LogWarning("The on-screen deck needs a desktop with X11 or Xwayland");
        _screen.Post(() =>
        {
            if (_window.IsShown)
                Hide();
            else
                Open();
        });
    }

    public void Close() => _screen.Post(Hide);

    private void Open()
    {
        _area = _front.WorkArea(_screen);
        _model.Update(_runtime.Snapshot());
        Draw();
        _shortcuts.Add([.. Keys.Select(k => new LinuxShortcuts.Shortcut($"deck-{k.Modifiers}-{k.Key}", "On-screen deck: " + k.Text, new Hotkey(k.Modifiers, k.Key),
            () => _screen.Post(() => OnKey(k)), () => _screen.Post(() => LetGo(k.Key)), Repeats: k.Repeats))]);
        _refresh.Change(250, 250);
    }

    private void Hide()
    {
        if (!_window.IsShown)
            return;
        _window.Hide();
        _refresh.Change(Timeout.Infinite, Timeout.Infinite);
        _shortcuts.Remove([.. Keys.Select(k => $"deck-{k.Modifiers}-{k.Key}")]);
        if (_held is { } held)
        {
            _held = null;
            _runtime.Simulate(new InputEvent(held.Control, InputKind.Up));
        }
    }

    private void Refresh()
    {
        if (!_window.IsShown)
            return;
        var before = _model.Version;
        _model.Update(_runtime.Snapshot(before));
        if (_model.Version != before)
            Draw();
    }

    private void Draw()
    {
        // Bottom right, where the tray icon is; the picture's margin holds the shadow.
        var margin = (int)(DeckOverlayModel.Margin * _area.Scale / 2);
        _window.Draw(_model.Size, _area.Scale, 1, (w, h) => (_area.Right - w + margin, _area.Bottom - h + margin), _model.Paint);
    }

    // ---- keyboard ----

    private sealed record DeckKey(int Key, string Text, Func<DeckOverlayModel, OverlayCommand?> Does, int Modifiers = 0, bool Repeats = false);

    private static readonly DeckKey[] Keys =
    [
        new(0x1B, "close", m => m.Handle(OverlayKey.Escape)),
        new(0x25, "left", m => m.Handle(OverlayKey.Left), Repeats: true), new(0x26, "up", m => m.Handle(OverlayKey.Up), Repeats: true),
        new(0x27, "right", m => m.Handle(OverlayKey.Right), Repeats: true), new(0x28, "down", m => m.Handle(OverlayKey.Down), Repeats: true),
        new(0x0D, "press", m => m.Handle(OverlayKey.Enter)), new(0x20, "press", m => m.Handle(OverlayKey.Enter)),
        new(0x09, "next page", m => m.Handle(OverlayKey.NextPage)), new(0x09, "previous page", m => m.Handle(OverlayKey.PreviousPage), Hotkey.Shift),
        new(0x22, "next page", m => m.Handle(OverlayKey.NextPage)), new(0x21, "previous page", m => m.Handle(OverlayKey.PreviousPage)),
        new(0xBD, "turn left", m => m.Handle(OverlayKey.TurnLeft), Repeats: true), new(0xBB, "turn right", m => m.Handle(OverlayKey.TurnRight), Repeats: true),
        .. Enumerable.Range(1, 9).Select(n => new DeckKey('0' + n, $"key {n}", m => m.Digit(n))),
    ];

    private void OnKey(DeckKey key)
    {
        if (!_window.IsShown)
            return;
        Run(key.Does(_model), key.Key);
        if (_window.IsShown)
            Draw();
    }

    // ---- mouse ----

    private void OnMouse(X11.Event e)
    {
        var (x, y) = (e.X / _area.Scale, e.Y / _area.Scale);
        switch (e.Type)
        {
            case X11.ButtonPress when e.Detail == 1:
                Run(_model.Click(x, y), by: 0);
                if (_window.IsShown)
                    Draw();
                break;
            case X11.ButtonPress when e.Detail is 4 or 5 && _model.KnobAt(x, y) is { } knob:
                _runtime.Simulate(new InputEvent(Control.Knob(knob), InputKind.Turn, e.Detail == 4 ? 1 : -1));
                break;
            case X11.ButtonRelease when e.Detail == 1:
                LetGo(0);
                break;
            case X11.MotionNotify when _model.Hover(x, y):
                Draw();
                break;
        }
    }

    // ---- both ----

    private void Run(OverlayCommand? command, int by)
    {
        switch (command)
        {
            case OverlayCommand.PressControl press:
                if (_held is { } before)
                    _runtime.Simulate(new InputEvent(before.Control, InputKind.Up));
                _held = (press.Control, by);
                _runtime.Simulate(new InputEvent(press.Control, InputKind.Down));
                break;
            case OverlayCommand.TurnKnob turn:
                _runtime.Simulate(new InputEvent(Control.Knob(turn.Index), InputKind.Turn, turn.Delta));
                break;
            case OverlayCommand.GoToPage page:
                _runtime.GoToPage(page.Name);
                _model.Update(_runtime.Snapshot());
                break;
            case OverlayCommand.Close:
                Hide();
                break;
        }
    }

    /// <summary>Together with the press this makes long presses work here too.</summary>
    private void LetGo(int by)
    {
        if (_held is not { } held || held.By != by)
            return;
        _held = null;
        _runtime.Simulate(new InputEvent(held.Control, InputKind.Up));
        // A press that can still become a double press keeps the window open for the second one.
        var page = _profiles.Current.Pages.GetValueOrDefault(_runtime.CurrentPage);
        if (_profiles.Current.Popup?.CloseAfterPress == true && page?.Get(held.Control)?.Double is null)
            Hide();
    }

    public void Dispose()
    {
        _front.Changed -= Close;
        _refresh.Dispose();
    }
}
