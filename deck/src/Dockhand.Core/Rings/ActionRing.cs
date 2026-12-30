using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Device;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Rings;

/// <summary>
/// The look of a menu that opens at the mouse pointer. It runs what is chosen
/// without ever taking the focus: "Save" goes to the program you were in. The mouse and keyboard come from the
/// host, turns and presses from the deck.
/// </summary>
public sealed class ActionRing : IDisposable
{
    private const int FrameMs = 16;
    private const float FadeMs = 90;
    private const int StillMs = 160;
    private const int LiveMs = 500;
    private const int MovedPixels = 6;

    private readonly IRingScreen _screen;
    private readonly PopupMenus _popups;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly Timer _timer;
    private readonly HashSet<Control> _taken = [];

    private IReadOnlyList<MenuChoice> _entries = [];
    private RingChoice? _choice; // null while closed
    private volatile bool _open, _held;
    private bool _moved;
    private Control _opener;
    private OverlayPlace _place;
    private (int X, int Y) _from, _at;
    private float _size = 1;
    private long _openedAt, _movedAt, _liveAt;
    private bool _stillSeen;
    private string _title = "";
    private SKColor _accent;
    private KeyStyle? _style;

    public ActionRing(IRingScreen screen, PopupMenus popups, ILogger<ActionRing> log)
    {
        (_screen, _popups, _log) = (screen, popups, log);
        _timer = new Timer(_ => Tick());
    }

    /// <summary>The time in milliseconds, for tests.</summary>
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>Never waits: the mouse hook asks this for every event of the PC.</summary>
    public bool IsOpen => _open;

    /// <summary>Open, and closes when the button or key that opened it is let go.</summary>
    public bool IsHeld => _open && _held;

    /// <summary>Raised after it opened (true) or closed. The host watches the mouse and keyboard in between.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>The name of the slice or entry that is chosen now, for tests and the log.</summary>
    internal string? Chosen { get { lock (_gate) return Current()?.Name; } }

    internal string Title { get { lock (_gate) return _title; } }

    /// <summary>Shows a menu as a ring. False if there is no screen for it, or it offers nothing now.</summary>
    /// <param name="held">Until the button or key is let go; otherwise until a choice.</param>
    internal bool Show(PopupMenu menu, DeckMenu settings, KeyStyle? style, SKColor accent, Control opener, bool held)
    {
        if (!_screen.IsAvailable || Arrange(menu.OnRing()) is not { Count: > 0 } entries)
            return false;
        var pointer = _screen.Pointer;
        var area = _screen.AreaAt(pointer.X, pointer.Y);
        lock (_gate)
        {
            _entries = entries;
            _choice = new RingChoice([.. entries.Select(e => e.Fan.Count)]);
            (_held, _moved, _stillSeen, _opener) = (held, false, false, opener);
            _size = style?.Scale ?? 1;
            _place = PlaceIn(area, settings.At == DeckMenu.AtCenter ? ((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2) : pointer, _size);
            _from = _at = pointer;
            _openedAt = _movedAt = Clock();
            _open = true;
            _liveAt = 0;
            _title = menu.Title;
            _accent = accent;
            _style = style?.WithScene(null);
            _timer.Change(0, FrameMs);
        }
        OpenChanged?.Invoke(true);
        return true;
    }

    /// <summary>A ring has room for so many slices, and so many entries in a fan.</summary>
    public const int MaxSlices = 8, MaxFan = 6;

    /// <summary>What doesn't fit goes into the fan of a last slice, "More", as far as there is room.</summary>
    internal static IReadOnlyList<MenuChoice> Arrange(IReadOnlyList<MenuChoice> choices)
    {
        static MenuChoice Trimmed(MenuChoice choice) => choice.Fan.Count > MaxFan ? choice with { Fan = [.. choice.Fan.Take(MaxFan)] } : choice;
        if (choices.Count <= MaxSlices)
            return [.. choices.Select(Trimmed)];
        var rest = choices.Skip(MaxSlices - 1).SelectMany(c => c.Fan.Count > 0 ? c.Fan : [c]).Take(MaxFan).ToList();
        return [.. choices.Take(MaxSlices - 1).Select(Trimmed), new MenuChoice(T("More", "Mehr"), Theme.Dim, () => "", ActionFaces.IconOf("ellipsis", Theme.Dim)) { Fan = rest }];
    }

    /// <summary>What a choice shows on the ring.</summary>
    internal static RingFace FaceOf(MenuChoice choice)
    {
        ActionNow? now = null;
        try
        {
            now = choice.Now?.Invoke();
        }
        catch (Exception)
        {
            // Its service isn't ready: the plain face stays.
        }
        RingFace[] fan = [.. choice.Fan.Select(FaceOf)];
        return now is null ? new RingFace(choice.Name, choice.Color, choice.Icon, fan)
            : new RingFace(now.Label ?? choice.Name, now.Color, now.Icon is null || choice.OwnIcon ? choice.Icon : ActionFaces.IconOf(now.Icon, now.Color), fan);
    }

    /// <summary>The middle of the ring: as close to the point as the monitor's edges allow.</summary>
    internal static OverlayPlace PlaceIn(RingArea area, (int X, int Y) at, float size)
    {
        var reach = (int)MathF.Ceiling((RingShape.FanOuter + 5) * size * area.Scale);
        static int Fit(int value, int low, int high) => low > high ? (low + high) / 2 : Math.Clamp(value, low, high);
        return new OverlayPlace(Fit(at.X, area.Left + reach, area.Right - reach), Fit(at.Y, area.Top + reach, area.Bottom - reach), area.Scale);
    }

    /// <summary>The mouse moved, in physical pixels.</summary>
    public void Move(int x, int y)
    {
        lock (_gate)
        {
            if (_choice is null)
                return;
            // Right after opening near an edge the ring isn't under the pointer: nothing is chosen until it moves.
            if (!_moved && Math.Max(Math.Abs(x - _from.X), Math.Abs(y - _from.Y)) < MovedPixels)
                return;
            _moved = true;
            _at = (x, y);
            (_movedAt, _stillSeen) = (Clock(), false);
            Point(still: false);
            _timer.Change(0, FrameMs);
        }
    }

    /// <summary>The button or key was let go: runs what is chosen. The middle and a slice with a fan run nothing.</summary>
    public void Release()
    {
        MenuChoice? run;
        lock (_gate)
        {
            if (_choice is null || !_held)
                return;
            run = _choice.IsComplete ? Current() : null;
            Close();
        }
        _popups.FromPc = true;
        Ended(run);
    }

    /// <summary>A left click while the ring stays open. Well outside it, it only closes.</summary>
    public void Click(int x, int y)
    {
        lock (_gate)
        {
            if (_choice is null)
                return;
            _at = (x, y);
            _moved = true;
            Point(still: true);
            var (dx, dy) = Offset();
            if (MathF.Sqrt(dx * dx + dy * dy) > RingShape.FanOuter + 24)
                _choice = new RingChoice([]); // nothing chosen
        }
        _popups.FromPc = true;
        Confirm();
    }

    /// <summary>Runs what is chosen, or goes into its fan.</summary>
    public void Confirm()
    {
        MenuChoice? run;
        lock (_gate)
        {
            if (_choice is null)
                return;
            if (_choice.EnterFan())
            {
                Draw();
                return;
            }
            run = _choice.IsComplete ? Current() : null;
            Close();
        }
        Ended(run);
    }

    public void Turn(int delta)
    {
        lock (_gate)
        {
            if (_choice is null)
                return;
            _choice.Turn(delta);
            _stillSeen = true; // the resting pointer must not take the choice back
            Draw();
        }
    }

    /// <summary>Closes it without running anything.</summary>
    public void Cancel()
    {
        lock (_gate)
        {
            if (_choice is null)
                return;
            Close();
        }
        Ended(null);
    }

    /// <summary>
    /// Input from the deck while the ring is open: any knob turns through it and takes the choice with a press,
    /// what opened it closes it, and anything else closes it too. False = the control does its normal job.
    /// </summary>
    internal bool Handle(InputEvent input)
    {
        bool opened;
        lock (_gate)
        {
            if (input.Kind == InputKind.Up)
                return _taken.Remove(input.Control);
            if (_choice is null)
                return false;
            opened = input.Control == _opener;
            if (input.Kind == InputKind.Down && (opened || input.Control.Type == ControlType.Knob))
                _taken.Add(input.Control);
        }
        if (input.Kind == InputKind.Turn)
        {
            Turn(input.Delta);
            return true;
        }
        if (input.Control.Type == ControlType.Knob && (!opened || Chosen is not null))
        {
            Confirm();
            return true;
        }
        Cancel();
        return opened;
    }

    // ---- inside ----

    private MenuChoice? Current() => _choice is not { Slice: >= 0 } c || c.Slice >= _entries.Count ? null
        : c.Entry >= 0 ? _entries[c.Slice].Fan[c.Entry] : _entries[c.Slice];

    private (float X, float Y) Offset()
    {
        var unit = _place.Scale * _size;
        return ((_at.X - _place.X) / unit, (_at.Y - _place.Y) / unit);
    }

    private void Point(bool still)
    {
        var before = (_choice!.Slice, _choice.Entry);
        var (x, y) = Offset();
        _choice.Point(x, y, still);
        if (before != (_choice.Slice, _choice.Entry))
            Draw();
    }

    private void Close()
    {
        _open = false;
        _choice = null;
        _entries = [];
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        _screen.Hide();
    }

    private void Ended(MenuChoice? run)
    {
        OpenChanged?.Invoke(false);
        if (run?.Run is { } work)
            _ = RunAsync(run.Name, work);
    }

    private async Task RunAsync(string name, Func<Task> work)
    {
        try
        {
            _log.LogInformation("Ring: {What}", name);
            await _popups.ModifiersUpAsync();
            await Task.Run(work);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "{What} on the ring failed", name);
            _popups.Tell($"{name}: {ex.GetBaseException().Message}");
        }
    }

    private IReadOnlyList<RingFace> _faces = [];

    private void Draw()
    {
        if (_choice is null)
            return;
        var now = Clock();
        if (_liveAt == 0 || now - _liveAt >= LiveMs)
            (_faces, _liveAt) = ([.. _entries.Select(FaceOf)], now);
        _screen.Show(new RingPicture(_title, _accent, _faces, _choice.Slice, _choice.Entry, _style, _size,
            Math.Clamp((now - _openedAt) / FadeMs, 0.2f, 1), _place));
    }

    private void Tick()
    {
        try
        {
            lock (_gate)
            {
                if (_choice is null)
                    return;
                var now = Clock();
                var fading = now - _openedAt < FadeMs + 2 * FrameMs;
                if (_moved && !_stillSeen && now - _movedAt >= StillMs)
                {
                    _stillSeen = true;
                    Point(still: true);
                }
                if (fading || _liveAt == 0 || (now - _liveAt >= LiveMs && _entries.Any(e => e.Now is not null || e.Fan.Any(f => f.Now is not null))))
                    Draw();
                if (!fading && (_stillSeen || !_moved))
                    _timer.Change(LiveMs, LiveMs); // nothing moves: only the states
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Drawing the ring failed");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_choice is not null)
                Close();
        }
        _timer.Dispose();
    }
}
