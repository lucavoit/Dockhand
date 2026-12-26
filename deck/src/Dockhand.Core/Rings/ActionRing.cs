using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Core.Runtime;
using Dockhand.Device;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace Dockhand.Core.Rings;

/// <summary>
/// The ring of actions at the mouse pointer. It shows what the program in front offers and runs what is chosen,
/// without ever taking the focus: "Save" goes to the program you were in. The mouse and keyboard come from the
/// host, turns and presses from the deck.
/// </summary>
public sealed class ActionRing : IRingOpener, IDisposable
{
    private const int FrameMs = 16;
    private const float FadeMs = 90;
    private const int StillMs = 160;
    private const int LiveMs = 500;
    private const int MovedPixels = 6;
    private static readonly TimeSpan ModifierLimit = TimeSpan.FromSeconds(1.5);

    private sealed record Entry(RingSlice Slice, RingFace Face, DeckAction? Live, IReadOnlyList<Entry> Fan);

    private readonly IRingScreen _screen;
    private readonly IServiceProvider _provider;
    private readonly ProfileStore _profiles;
    private readonly ActionRegistry _registry;
    private readonly PopupMenus _popups;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly Timer _timer;
    private readonly HashSet<Control> _taken = [];

    private IReadOnlyList<Entry> _entries = [];
    private RingChoice? _choice; // null while closed
    private volatile bool _open, _held;
    private bool _moved;
    private OverlayPlace _place;
    private (int X, int Y) _from, _at;
    private float _size = 1;
    private long _openedAt, _movedAt, _liveAt;
    private bool _stillSeen;
    private string _title = "";
    private SKColor _accent;
    private KeyStyle? _style;

    public ActionRing(IRingScreen screen, IServiceProvider provider, ProfileStore profiles, ActionRegistry registry, PopupMenus popups, ILogger<ActionRing> log)
    {
        (_screen, _provider, _profiles, _registry, _popups, _log) = (screen, provider, profiles, registry, popups, log);
        _timer = new Timer(_ => Tick());
    }

    /// <summary>Never waits: the mouse hook asks this for every event of the PC.</summary>
    public bool IsOpen => _open;

    /// <summary>Open, and closes when the button or key that opened it is let go.</summary>
    public bool IsHeld => _open && _held;

    /// <summary>Raised after it opened (true) or closed. The host watches the mouse and keyboard in between.</summary>
    public event Action<bool>? OpenChanged;

    /// <summary>The name of the slice or entry that is chosen now, for tests and the log.</summary>
    internal string? Chosen { get { lock (_gate) return Current()?.Face.Name; } }

    internal string Title { get { lock (_gate) return _title; } }

    /// <summary>Opens the ring of the program in front. False if it can't: no screen, locked, or nothing on it.</summary>
    /// <param name="held">Until the button or key is let go; otherwise until a choice.</param>
    public bool Open(bool held)
    {
        var runtime = _provider.GetRequiredService<DeckRuntime>();
        if (!_screen.IsAvailable || runtime.IsLocked)
            return false;
        var profile = _profiles.Current;
        var settings = profile.Ring;
        var app = _screen.FrontApp;
        var ring = settings?.For(app);
        if (settings is null || ring is null)
            return false;
        var entries = ring.Shown(profile).Select(s => Make(s, ring.Color, profile, fan: true)).ToList();
        if (entries.Count == 0)
        {
            _log.LogInformation("The ring '{Ring}' has nothing on it", ring.Name);
            return false;
        }
        _popups.Cancel(); // one thing at a time
        var pointer = _screen.Pointer;
        var area = _screen.AreaAt(pointer.X, pointer.Y);
        var size = Math.Clamp(settings.Size, 60, 160) / 100f;
        lock (_gate)
        {
            _entries = entries;
            _choice = new RingChoice([.. entries.Select(e => e.Fan.Count)]);
            (_held, _moved, _stillSeen) = (held, false, false);
            _size = size;
            _place = PlaceIn(area, settings.At == RingSettings.AtCenter ? ((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2) : pointer, size);
            _from = _at = pointer;
            _openedAt = _movedAt = Environment.TickCount64;
            _open = true;
            _liveAt = 0;
            _title = ring.Name;
            _accent = ring.Color is { Length: > 0 } color ? KeyCanvas.Color(color) : Theme.Accent;
            _style = runtime.PanelStyle;
            _timer.Change(0, FrameMs);
        }
        _log.LogInformation("Ring '{Ring}' opened for {App}", ring.Name, app ?? "no program");
        OpenChanged?.Invoke(true);
        return true;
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
            (_movedAt, _stillSeen) = (Environment.TickCount64, false);
            Point(still: false);
            _timer.Change(0, FrameMs);
        }
    }

    /// <summary>The button or key was let go: runs what is chosen. The middle and a slice with a fan run nothing.</summary>
    public void Release()
    {
        Entry? run;
        lock (_gate)
        {
            if (_choice is null || !_held)
                return;
            run = _choice.IsComplete ? Current() : null;
            Close();
        }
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
        Confirm();
    }

    /// <summary>Runs what is chosen, or goes into its fan.</summary>
    public void Confirm()
    {
        Entry? run;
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
    /// anything else closes it. False = the control does its normal job.
    /// </summary>
    /// <param name="input">The input.</param>
    /// <param name="opens">The control opens the ring, so another press only closes it.</param>
    internal bool Handle(InputEvent input, bool opens)
    {
        lock (_gate)
        {
            if (input.Kind == InputKind.Up)
                return _taken.Remove(input.Control);
            if (_choice is null)
                return false;
            if (input.Kind == InputKind.Down && (opens || input.Control.Type == ControlType.Knob))
                _taken.Add(input.Control);
        }
        if (input.Kind == InputKind.Turn)
        {
            Turn(input.Delta);
            return true;
        }
        if (input.Control.Type == ControlType.Knob && (!opens || Chosen is not null))
        {
            Confirm();
            return true;
        }
        Cancel();
        return opens;
    }

    // ---- inside ----

    private Entry? Current() => _choice is not { Slice: >= 0 } c || c.Slice >= _entries.Count ? null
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

    private void Ended(Entry? run)
    {
        OpenChanged?.Invoke(false);
        if (run is not null)
            _ = RunAsync(run);
    }

    private async Task RunAsync(Entry entry)
    {
        try
        {
            _log.LogInformation("Ring: {What}", entry.Face.Name);
            // Let go of Ctrl+Alt+Space first, or "Ctrl+S" would arrive as Ctrl+Alt+S.
            var until = Environment.TickCount64 + (long)ModifierLimit.TotalMilliseconds;
            while (_screen.ModifiersHeld && Environment.TickCount64 < until)
                await Task.Delay(15);
            await _provider.GetRequiredService<DeckRuntime>().RunFromRingAsync(entry.Slice, entry.Face.Name);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "{What} on the ring failed", entry.Face.Name);
            _popups.Tell($"{entry.Face.Name}: {ex.GetBaseException().Message}");
        }
    }

    private Entry Make(RingSlice slice, string? color, Profile profile, bool fan)
    {
        var entries = fan ? slice.FanOf(profile).Select(s => Make(s, color, profile, fan: false)).ToList() : [];
        var face = FaceOf(slice, color, profile, _registry, _provider);
        DeckAction? live = null;
        if (slice.Menu is null && _registry.Find(slice.Action) is { } type && ShowsNow(type))
        {
            try
            {
                live = (DeckAction)ActivatorUtilities.CreateInstance(_provider, type);
                live.Setup(slice.Name, slice.Settings);
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException)
            {
                live = null; // the plain face will do
            }
        }
        return new Entry(slice, face with { Fan = [.. entries.Select(e => e.Face)] }, live, entries);
    }

    private static bool ShowsNow(Type type) => type.GetProperty(nameof(DeckAction.StateNow))?.DeclaringType != typeof(DeckAction);

    /// <summary>What a slice shows: its own name, icon and colour, and the action's or the ring's for what is left open.</summary>
    public static RingFace FaceOf(RingSlice slice, string? ringColor, Profile? profile, ActionRegistry registry, IServiceProvider services)
    {
        var own = string.IsNullOrEmpty(slice.Color) ? string.IsNullOrEmpty(slice.Icon) && slice.Fan is not { Count: > 0 } ? null : ringColor : slice.Color;
        if (slice.Fan is { Count: > 0 } || (slice.Action.Length == 0 && slice.Menu is null))
        {
            var tint = string.IsNullOrEmpty(own) ? Theme.Accent : KeyCanvas.Color(own);
            return new RingFace(string.IsNullOrWhiteSpace(slice.Name) ? "More" : slice.Name, tint, ActionFaces.IconOf(string.IsNullOrEmpty(slice.Icon) ? "ellipsis" : slice.Icon, tint), []);
        }
        var press = slice.AsPress();
        press.Color = own;
        var (face, _) = ActionFaces.Of(press, profile, registry, services);
        return new RingFace(face.Label, face.Color, face.Icon, []);
    }

    private static RingFace WithNow(Entry entry)
    {
        ActionNow? now = null;
        try
        {
            now = entry.Live?.StateNow;
        }
        catch (Exception)
        {
            // Its service isn't ready: the plain face stays.
        }
        var fan = entry.Fan.Count == 0 ? entry.Face.Fan : [.. entry.Fan.Select(WithNow)];
        if (now is null)
            return entry.Face with { Fan = fan };
        var own = entry.Slice.Icon;
        var icon = !string.IsNullOrEmpty(own) ? own : now.Icon;
        return new RingFace(now.Label ?? entry.Face.Name, now.Color, icon is null ? entry.Face.Icon : ActionFaces.IconOf(icon, now.Color), fan);
    }

    private IReadOnlyList<RingFace> _faces = [];

    private void Draw()
    {
        if (_choice is null)
            return;
        var now = Environment.TickCount64;
        if (_liveAt == 0 || now - _liveAt >= LiveMs)
            (_faces, _liveAt) = ([.. _entries.Select(WithNow)], now);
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
                var now = Environment.TickCount64;
                var fading = now - _openedAt < FadeMs + 2 * FrameMs;
                if (_moved && !_stillSeen && now - _movedAt >= StillMs)
                {
                    _stillSeen = true;
                    Point(still: true);
                }
                if (fading || (now - _liveAt >= LiveMs && _entries.Any(e => e.Live is not null || e.Fan.Any(f => f.Live is not null))))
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
