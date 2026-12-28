using Dockhand.Core.Connect;
using Dockhand.Core.Rendering;
using Dockhand.Device;
using SkiaSharp;

namespace Dockhand.Core.Companion;

public enum HeliMood { Awake, Asleep, Drinking, Waving }

/// <summary>What Heli knows about the day, from the key he visits.</summary>
public sealed record HeliDay(HeliMood Mood = HeliMood.Awake, bool Calling = false, bool Rain = false, bool Late = false, DayOff? Off = null, SmallWin? Win = null, bool Calm = false);

/// <summary>
/// Heli on the deck. His home is Feierabend. Here he visits the "right now" key, walks behind what the other keys show,
/// and goes home while Feierabend's window is in front. A clock looks eight times a second what he does, but a key is drawn again only when
/// that changed, and nothing runs while nobody can see him.
/// </summary>
public sealed class HeliLife : IDisposable
{
    internal const int TickMs = 120;
    private const int SteamMs = 960; // each puff is a new picture for the deck, so they are slow
    private const int Gap = 7, StrollEveryMs = 180_000, WaitForHimMs = 3000;

    private readonly Together? _together;
    private readonly Func<long> _now;
    private readonly Func<DateTime> _clock;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private readonly Dictionary<Control, Action> _homes = [];
    private Control? _home;
    private HeliDay _day = new();
    private bool _away;            // he is with the other app
    private long? _calledAt;       // he was asked to come back from there
    private bool _moving, _left, _strolling, _strollBack;
    private int _x, _step;
    private long _quietSince, _homelessSince = -1;
    private (string Move, long At)? _reaction;
    private (SmallWin Win, bool Jumps, long At)? _win;
    private string _seen = "";
    private int[] _walkedOver = [];

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public HeliLife(Together together) : this(together, null, null) { }

    /// <summary>For tests: the time in milliseconds and the time of day.</summary>
    internal HeliLife(Together? together, Func<long>? now, Func<DateTime>? clock, bool runs = true)
    {
        (_together, _now, _clock) = (together, now ?? (() => Environment.TickCount64), clock ?? (() => DateTime.Now));
        _timer = new Timer(_ => Tick());
        Runs = runs;
    }

    private bool Runs { get; }

    // Set by the runtime.
    internal Func<bool> CanBeSeen { get; set; } = () => true;
    internal Action<IReadOnlyCollection<int>> Redraw { get; set; } = _ => { };
    internal Func<(int Keys, int Columns, int KeySize)> Deck { get; set; } = () => (6, 3, 60);

    internal bool IsAway { get { lock (_gate) return _away; } }
    internal bool IsWalking { get { lock (_gate) return _moving; } }

    // ---- his key ----

    /// <summary>A key where he can live is on the page now. With several, he takes the first.</summary>
    public void MoveIn(Control key, Action redraw)
    {
        lock (_gate)
        {
            _homes[key] = redraw;
            Settle();
        }
        if (Runs)
            _timer.Change(TickMs, TickMs);
    }

    public void MoveOut(Control key)
    {
        lock (_gate)
        {
            _homes.Remove(key);
            Settle();
        }
    }

    private void Settle()
    {
        var home = _homes.Count == 0 ? (Control?)null : _homes.Keys.MinBy(k => k.Index);
        if (home == _home)
            return;
        _home = home;
        (_moving, _strolling, _quietSince) = (false, false, _now());
        _homelessSince = home is null ? _now() : -1;
        if (home is { } key)
            _x = HomeX(key);
    }

    public void Update(HeliDay day)
    {
        lock (_gate)
        {
            if (day.Win is { } win && _day.Win is null)
                _win = (win, !day.Calm, _now());
            _day = day;
        }
    }

    public bool LivesOn(Control key) { lock (_gate) return _home == key; }

    // ---- what he notices ----

    /// <summary>Somebody used the deck: he looks over, or nods along with a knob.</summary>
    public void Noticed(InputEvent input)
    {
        lock (_gate)
        {
            if (_home is not { } home || input.Control == home || input.Kind == InputKind.Up)
                return;
            var columns = Deck().Columns;
            React(input.Control.Type != ControlType.Key || input.Kind == InputKind.Turn ? "nod"
                : input.Control.Index % columns is var to && home.Index % columns is var own && to == own ? (input.Control.Index > home.Index ? "down" : "above")
                : to > own ? "right" : "left");
        }
    }

    /// <summary>A short move of his own, such as "giggle", "sip" or "hello" (see <see cref="Moves.During"/>).</summary>
    public void React(string move)
    {
        lock (_gate)
        {
            if (move == "nod" && _reaction is { Move: "nod" } last && Moves.During("nod", _now() - last.At) is not null)
                return; // a knob that keeps turning doesn't start it over
            _reaction = (move, _now());
        }
    }

    /// <summary>Sends him for a walk along his row now, not only every few minutes.</summary>
    public void Stroll()
    {
        lock (_gate)
            _quietSince = _now() - StrollEveryMs - 1;
    }

    // ---- the clock ----

    private int Pixels => HeliPainter.PixelsOn(Deck().KeySize);
    private int KeyAt(int column) => column * (Pixels + Gap);
    private int HomeX(Control home) => KeyAt(home.Index % Deck().Columns) + Pixels / 2;

    internal void Tick()
    {
        List<int> redraw = [];
        Action? home = null;
        try
        {
            lock (_gate)
            {
                var now = _now();
                if (_home is not { } key)
                {
                    // Another page: the other app has its own for as long as that lasts. A page that comes right back doesn't count.
                    if (_homelessSince >= 0 && now - _homelessSince > 1000)
                    {
                        _homelessSince = -1;
                        (_away, _calledAt) = (false, null);
                        _together?.HeliIs(Together.InBoth);
                        _timer.Change(Timeout.Infinite, Timeout.Infinite);
                    }
                    return;
                }
                if (!CanBeSeen())
                {
                    _quietSince = now;
                    return;
                }
                Walk(key, now);
                var over = Covered(key);
                redraw.AddRange(over.Union(_walkedOver).Where(k => k != key.Index));
                _walkedOver = over;
                var seen = Look(now);
                if (seen != _seen || _moving)
                    home = _homes[key];
                _seen = seen;
            }
        }
        finally
        {
            home?.Invoke();
            if (redraw.Count > 0)
                Redraw(redraw);
        }
    }

    private void Walk(Control key, long now)
    {
        var (columns, homeX) = (Deck().Columns, HomeX(key));
        var edge = KeyAt(columns) + 34;
        var front = _together is { HeliMayVisit: true } t && t.Day!.Front;
        var reward = front && _together!.Day!.InReward;
        var visit = front && !_day.Calling || reward;
        if (_away)
        {
            _moving = false;
            if (visit)
            {
                _calledAt = null;
                _together!.HeliIs(Together.InApp);
                return;
            }
            // He walks out of the other window first. If that takes too long, or it was closed, he comes anyway.
            _calledAt ??= now;
            _together!.HeliIs(Together.OnDeck);
            if (_together is { HeliMayVisit: true, Day.HeliLeft: false } && now - _calledAt < WaitForHimMs)
                return;
            (_away, _calledAt, _x) = (false, null, edge);
        }
        else
        {
            _together?.HeliIs(Together.OnDeck);
        }
        if (_day.Calling || visit || _day.Mood != HeliMood.Awake || _reaction is not null || _win is not null)
            (_quietSince, _strolling) = (now, false);
        else if (!_strolling && _x == homeX && now - _quietSince > StrollEveryMs)
            (_strolling, _strollBack) = (true, false);
        var far = KeyAt(key.Index % columns == columns - 1 ? 0 : columns - 1) + Pixels / 2;
        var goal = visit ? edge : _strolling && !_strollBack ? far : homeX;
        var way = goal - _x;
        _moving = way != 0;
        if (_moving)
        {
            _left = way < 0;
            _x += Math.Sign(way) * Math.Min(reward ? 20 : _day.Calling ? 14 : visit ? 8 : 4, Math.Abs(way));
            _step++;
            return;
        }
        if (visit)
        {
            _away = true;
            _together!.HeliIs(Together.InApp);
        }
        else if (_strolling && !_strollBack)
            _strollBack = true;
        else if (_strolling)
            (_strolling, _quietSince) = (false, now); // the next walk is minutes away
    }

    /// <summary>The keys he is behind while he walks.</summary>
    private int[] Covered(Control home)
    {
        if (!_moving)
            return [];
        var (keys, columns, _) = Deck();
        var row = home.Index / columns * columns;
        return [.. Enumerable.Range(0, columns).Where(c => row + c < keys && _x + 36 > KeyAt(c) && _x - 36 < KeyAt(c) + Pixels).Select(c => row + c)];
    }

    private double Hour => _clock().TimeOfDay.TotalHours;

    private Visitor? VisitorNow(long now) => _day is { Mood: HeliMood.Awake, Rain: false, Calling: false } ? Moves.Passing(now) : null;

    private string Pose(long now)
    {
        if (_moving)
            return _step / 2 % 2 == 0 ? "walk0" : "walk1";
        if (_day.Calling)
            return "alert";
        if (Winning(now) is { } act)
            return act.Pose;
        if (_reaction is { } r)
        {
            if (Moves.During(r.Move, now - r.At) is { } pose)
                return pose;
            _reaction = null;
        }
        if (_day.Off is { } off)
            return Moves.Off(off, now).Pose;
        switch (_day.Mood)
        {
            case HeliMood.Asleep: return Moves.Asleep(now);
            case HeliMood.Drinking: return Moves.Drinking(now);
            case HeliMood.Waving: return Moves.Waving(now);
        }
        return VisitorNow(now) is { } v ? Moves.Toward((v.Along - 0.5) * Pixels) : Moves.Idle(now, _day.Late);
    }

    /// <summary>What he does about a small win, or null. While something calls or he walks, there is no time for it.</summary>
    private Act? Winning(long now)
    {
        if (_win is not { } win || _day.Calling || _moving)
            return null;
        var act = Moves.Win(win.Win, now - win.At, win.Jumps);
        if (act is null)
            _win = null;
        return act;
    }

    private string? Hat => _day.Rain ? Otter.RainHat : _day.Off is { } off && !_moving ? Moves.Off(off, 0).Hat : null;

    private int Hop(long now) => _day.Calling && !_moving && now % 1500 < 240 ? 1 : 0;

    /// <summary>Everything his key shows of him, in short: it is drawn again when this changes.</summary>
    private string Look(long now) => _away && _day.Rain is false
        ? $"away {(int)Hour} {VisitorNow(now)?.Along}"
        : $"{(_away ? "away" : Pose(now))} {_x} {_day.Rain} {(int)Hour} {VisitorNow(now)?.Along} {Hop(now)} {(_day.Rain && !_day.Calling ? now / 480 : 0)} {(_win is not null && !_moving && !_day.Calling ? now / TickMs : _day.Off == DayOff.Sick ? now / SteamMs : 0)}";

    // ---- drawing ----

    /// <summary>His meadow, with him on it unless he is out. Covers the key.</summary>
    public void DrawHome(KeyCanvas canvas, Control key)
    {
        lock (_gate)
        {
            var (now, size) = (_now(), Pixels);
            var sheet = new PixelSheet(size, size);
            HeliPainter.Meadow(sheet, Hour);
            if (_day.Rain)
                HeliPainter.Rain(sheet, now / 480);
            else if (VisitorNow(now) is { } visitor)
                Moves.Draw(sheet, visitor, size / 5, Hour is < 7 or >= 18);
            if (_home is null) // drawn before he moved in
                HeliPainter.Stand(sheet, "sit", size / 2, size - 1);
            else if (_home == key && !_away)
            {
                var (act, x) = (Winning(now), _x - KeyAt(key.Index % Deck().Columns));
                if (act is not null && _win is { Jumps: true } win)
                    Moves.Sparkle(sheet, win.Win, now - win.At, x, size / 2);
                // On a small key there is little room to jump: his ears may leave it for a moment.
                HeliPainter.Stand(sheet, Pose(now), x, size - (_moving ? 0 : 1) - (int)Math.Round((act?.Up ?? 0) * Math.Clamp(size - 56, 5, 12)), Hat, _moving && _left);
                if (_day is { Off: DayOff.Sick, Rain: false } && !_moving && act is null)
                    Moves.Steam(sheet, now / SteamMs * SteamMs, x, size - 21);
            }
            HeliPainter.Draw(canvas.Canvas, sheet);
        }
    }

    /// <summary>He looks in from below, under what the key says.</summary>
    public void DrawCalling(KeyCanvas canvas, Control key)
    {
        lock (_gate)
        {
            if (_away || _home != key)
                return;
            var (now, size) = (_now(), Pixels);
            var sheet = new PixelSheet(size, size);
            if (_moving)
                HeliPainter.Stand(sheet, Pose(now), _x - KeyAt(key.Index % Deck().Columns), size, Hat, _left);
            else
                HeliPainter.Stand(sheet, "alert", size / 2, size + 27 - Hop(now), Hat);
            HeliPainter.Draw(canvas.Canvas, sheet);
        }
    }

    /// <summary>What to draw behind the text of another key while he walks past, or null.</summary>
    internal Action<SKCanvas>? Behind(int key)
    {
        PixelSheet sheet;
        lock (_gate)
        {
            if (!_moving || _away || _home is not { } home || home.Index == key || !Covered(home).Contains(key))
                return null;
            sheet = new PixelSheet(Pixels, Pixels);
            HeliPainter.Stand(sheet, Pose(_now()), _x - KeyAt(key % Deck().Columns), Pixels, Hat, _left);
        }
        return canvas => HeliPainter.Draw(canvas, sheet);
    }

    public void Dispose() => _timer.Dispose();
}
