using Dockhand.Core.Connect;
using Dockhand.Core.Rendering;
using Dockhand.Device;
using SkiaSharp;

namespace Dockhand.Core.Companion;

public enum OtterMood { Awake, Asleep, Drinking, Waving }

/// <summary>What Dockmar knows about the day, from his key. <paramref name="HomeTime"/>: what calls is the ride home.</summary>
public sealed record OtterDay(OtterMood Mood = OtterMood.Awake, bool Calling = false, bool HomeTime = false, bool Rain = false, bool Late = false, DayOff? Off = null, SmallWin? Win = null, bool Calm = false);

/// <summary>
/// The otters on the deck. Dockmar lives on the "right now" key, walks behind what the other keys show, and goes over to
/// Feierabend when he is invited there. Helpmut comes from Feierabend when it is time to go home, and Calmilla from Pensum while its
/// focus mode is on. A clock looks eight times
/// a second what they do, but a key is drawn again only when that changed, and nothing runs while nobody can see them.
/// </summary>
public sealed class OtterLife : IDisposable
{
    internal const int TickMs = 120;
    private const int SteamMs = 960; // each puff is a new picture for the deck, so they are slow
    private const int Gap = 7, StrollEveryMs = 180_000, WaitForHimMs = 3000;
    private const int HostAside = 14, GuestAside = 12; // where the two stand beside each other, from the middle of the key

    private readonly Together? _together;
    private readonly FocusTogether? _focus;
    private bool _student;          // the guest is Calmilla, not Helpmut
    private readonly Func<long> _now;
    private readonly Func<DateTime> _clock;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private readonly Dictionary<Control, Action> _homes = [];
    private Control? _home;
    private OtterDay _day = new();
    private bool _away;            // Dockmar is with the other app
    private long? _calledAt;       // he was asked to come back from there
    private int? _guest;           // where Helpmut is while he visits, as _x
    private long? _guestAskedAt;
    private bool _guestMoves, _guestLeaves;
    private bool _moving, _left, _strolling, _strollBack;
    private int _x, _step;
    private long _quietSince, _homelessSince = -1;
    private (string Move, long At)? _reaction;
    private (SmallWin Win, bool Jumps, long At)? _win;
    private string _seen = "";
    private int[] _walkedOver = [];

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public OtterLife(Together together, FocusTogether? focus = null) : this(together, null, null, focus: focus) { }

    /// <summary>For tests: the time in milliseconds and the time of day.</summary>
    internal OtterLife(Together? together, Func<long>? now, Func<DateTime>? clock, bool runs = true, FocusTogether? focus = null)
    {
        _focus = focus;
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

    /// <summary>Helpmut is here, also while he still walks in or out.</summary>
    internal bool HasGuest { get { lock (_gate) return _guest is not null; } }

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
        (_moving, _strolling, _quietSince, _guest, _guestAskedAt) = (false, false, _now(), null, null);
        _homelessSince = home is null ? _now() : -1;
        if (home is { } key)
            _x = HomeX(key);
    }

    public void Update(OtterDay day)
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

    private int Pixels => OtterPainter.PixelsOn(Deck().KeySize);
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
                        _together?.OttersAre(heli: Together.InBoth, dockmar: Together.OnDeck);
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
                Visit(key, now);
                var over = Covered(key);
                redraw.AddRange(over.Union(_walkedOver).Where(k => k != key.Index));
                _walkedOver = over;
                var seen = Look(now);
                if (seen != _seen || _moving || _guestMoves)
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
        var day = _together is { HeliMayVisit: true } t ? t.Day : null;
        var reward = day is { Invites: true, InReward: true };
        var visit = (day is { Invites: true } && (!_day.Calling || _day.HomeTime) || reward) // he tells the ride home over there
            && _focus is not { Visiting: true }; // unless he has company at home
        if (_away)
        {
            _moving = false;
            if (visit)
            {
                _calledAt = null;
                return;
            }
            // He walks out of the other window first. If that takes too long, or it was closed, he comes anyway.
            _calledAt ??= now;
            _together!.OttersAre(dockmar: Together.OnDeck);
            if (_together is { HeliMayVisit: true, Day.DockmarLeft: false } && now - _calledAt < WaitForHimMs)
                return;
            (_away, _calledAt, _x) = (false, null, edge);
        }
        else
        {
            _together?.OttersAre(dockmar: Together.OnDeck);
        }
        if (_guest is not null)
            homeX -= HostAside; // he makes room
        if (_day.Calling || visit || _guest is not null || _day.Mood != OtterMood.Awake || _reaction is not null || _win is not null)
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
            _together!.OttersAre(dockmar: Together.InApp);
        }
        else if (_strolling && !_strollBack)
            _strollBack = true;
        else if (_strolling)
            (_strolling, _quietSince) = (false, now); // the next walk is minutes away
    }

    /// <summary>Helpmut comes from Feierabend when it is time to go home and when the day is over, unless its window is in use: then he is needed there.</summary>
    private void Visit(Control key, long now)
    {
        var edge = KeyAt(Deck().Columns) + 34;
        var day = _together is { HeliMayVisit: true } t ? t.Day : null;
        var heli = day is { Front: false, InReward: false } && !_away && (_day.HomeTime || _day.Mood == OtterMood.Waving);
        var studies = !heli && _focus is { Visiting: true } && !_away && !_day.Calling;
        _guestMoves = false;
        if (_guest is null)
            _student = studies;
        // Whoever is here leaves before the other comes.
        var wanted = _student ? studies : heli;
        if (_guest is not { } at)
        {
            if (!wanted)
            {
                _guestAskedAt = null;
                _together?.OttersAre(heli: Together.InApp);
                return;
            }
            if (_student)
                at = edge;
            else
            {
                // He walks out of the other window first, as Dockmar does.
                _guestAskedAt ??= now;
                _together!.OttersAre(heli: Together.OnDeck);
                if (!day!.HeliLeft && now - _guestAskedAt < WaitForHimMs)
                    return;
                (at, _guestAskedAt) = (edge, null);
            }
        }
        var goal = wanted ? HomeX(key) + GuestAside : edge;
        var way = goal - at;
        (_guestMoves, _guestLeaves) = (way != 0, !wanted);
        if (_guestMoves && !_moving)
            _step++;
        _guest = at + Math.Sign(way) * Math.Min(day is { InReward: true } ? 20 : _day.Calling ? 14 : 8, Math.Abs(way));
        if (wanted || _guest != edge)
            return;
        (_guest, _guestMoves) = (null, false);
        _together?.OttersAre(heli: Together.InApp);
    }

    /// <summary>The keys they are behind while they walk.</summary>
    private int[] Covered(Control home)
    {
        var (keys, columns, _) = Deck();
        var row = home.Index / columns * columns;
        IEnumerable<int> Under(int x) => Enumerable.Range(0, columns).Where(c => row + c < keys && x + 36 > KeyAt(c) && x - 36 < KeyAt(c) + Pixels).Select(c => row + c);
        return [.. (_moving ? Under(_x) : []).Union(_guestMoves ? Under(_guest!.Value) : [])];
    }

    private double Hour => _clock().TimeOfDay.TotalHours;

    private Visitor? VisitorNow(long now) => _day is { Mood: OtterMood.Awake, Rain: false, Calling: false } ? Moves.Passing(now) : null;

    /// <summary>With a guest on the key both are further away, so that there is room for two.</summary>
    private Otter Host => _guest is null ? Otter.Dockmar : Otter.Dockmar.Small;

    private string Steps => _step / 2 % 2 == 0 ? "walk0" : "walk1";

    private Otter GuestOtter => _student ? Otter.Named("calmilla-small") : Otter.Helpmut.Small;

    private string GuestPose(long now) => _guestMoves ? Steps : _student ? now % 6000 < 5600 ? "read" : "read1" : _day.Calling ? now % 1500 < 700 ? "happy" : "laugh" : Moves.Waving(now);

    /// <summary>In the evening he has his lantern with him.</summary>
    private string WithLamp(string pose) => _guest is not null || !OtterPainter.IsEvening(Hour) ? pose
        : Otter.Dockmar.Poses.Contains("lamp" + pose) ? "lamp" + pose : pose is "scratch0" or "scratch1" or "ear" ? "lampsit" : pose;

    private string Pose(long now)
    {
        if (_moving)
            return Steps;
        if (_day.Calling)
            return _guest is null ? "alert" : now % 1500 < 700 ? "laugh" : "happy"; // no room for four arms
        if (_guest is not null)
            return _student ? now % 5000 < 4700 ? "sit" : "blink" : now % 2600 < 1700 ? "happy" : "sit"; // he keeps quiet while she reads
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
            case OtterMood.Asleep: return Moves.Asleep(now);
            case OtterMood.Drinking: return Moves.Drinking(now);
            case OtterMood.Waving: return Moves.Waving(now);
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
        : $"{(_away ? "away" : Pose(now))} {_x} {(_guest is null ? "" : GuestPose(now))}{_guest} {_day.Rain} {(int)Hour} {VisitorNow(now)?.Along} {Hop(now)} {(_day.Rain && !_day.Calling ? now / 480 : 0)} {(_win is not null && !_moving && !_day.Calling ? now / TickMs : _day.Off == DayOff.Sick ? now / SteamMs : 0)}";

    // ---- drawing ----

    /// <summary>His pier, with him on it unless he is out. Covers the key.</summary>
    public void DrawHome(KeyCanvas canvas, Control key)
    {
        lock (_gate)
        {
            var (now, size) = (_now(), Pixels);
            var sheet = new PixelSheet(size, size);
            OtterPainter.Harbor(sheet, Hour, afar: _guest is not null);
            if (_day.Rain)
                OtterPainter.Rain(sheet, now / 480);
            else if (VisitorNow(now) is { } visitor)
                Moves.Draw(sheet, visitor, size / 5, Hour is < 7 or >= 18);
            if (_home is null) // drawn before he moved in
                OtterPainter.Stand(sheet, Otter.Dockmar, WithLamp("sit"), size / 2, size - 1);
            else if (_home == key && !_away)
            {
                var (act, x) = (Winning(now), _x - KeyAt(key.Index % Deck().Columns));
                if (act is not null && _win is { Jumps: true } win)
                    Moves.Sparkle(sheet, win.Win, now - win.At, x, size / 2);
                // On a small key there is little room to jump: his ears may leave it for a moment.
                var feet = size - (_guest is null ? 1 : OtterPainter.Afar);
                OtterPainter.Stand(sheet, Host, WithLamp(Pose(now)), x, feet - (int)Math.Round((act?.Up ?? 0) * Math.Clamp(size - 56, 5, 12)), Hat, _moving && _left);
                if (_day is { Off: DayOff.Sick, Rain: false } && !_moving && act is null)
                    Moves.Steam(sheet, now / SteamMs * SteamMs, x, size - 21);
                if (_guest is { } guest)
                    OtterPainter.Stand(sheet, GuestOtter, GuestPose(now), guest - KeyAt(key.Index % Deck().Columns), feet, _day.Rain ? Otter.RainHat : null, _guestMoves && !_guestLeaves);
            }
            OtterPainter.Draw(canvas.Canvas, sheet);
        }
    }

    /// <summary>They look in from below, under what the key says.</summary>
    public void DrawCalling(KeyCanvas canvas, Control key)
    {
        lock (_gate)
        {
            if (_away || _home != key)
                return;
            var (now, size) = (_now(), Pixels);
            var sheet = new PixelSheet(size, size);
            var column = KeyAt(key.Index % Deck().Columns);
            OtterPainter.Stand(sheet, Host, Pose(now), _moving || _guest is not null ? _x - column : size / 2, _guest is not null ? size + 12 - Hop(now) : _moving ? size : size + 27 - Hop(now), Hat, _moving && _left);
            if (_guest is { } guest)
                OtterPainter.Stand(sheet, GuestOtter, GuestPose(now), guest - column, size + 12 - Hop(now + 750), _day.Rain ? Otter.RainHat : null, _guestMoves && !_guestLeaves);
            OtterPainter.Draw(canvas.Canvas, sheet);
        }
    }

    /// <summary>What to draw behind the text of another key while he walks past, or null.</summary>
    internal Action<SKCanvas>? Behind(int key)
    {
        PixelSheet sheet;
        lock (_gate)
        {
            if (!_moving && !_guestMoves || _away || _home is not { } home || home.Index == key || !Covered(home).Contains(key))
                return null;
            sheet = new PixelSheet(Pixels, Pixels);
            if (_moving)
                OtterPainter.Stand(sheet, Host, Steps, _x - KeyAt(key % Deck().Columns), Pixels, Hat, _left);
            if (_guestMoves)
                OtterPainter.Stand(sheet, GuestOtter, Steps, _guest!.Value - KeyAt(key % Deck().Columns), Pixels, _day.Rain ? Otter.RainHat : null, !_guestLeaves);
        }
        return canvas => OtterPainter.Draw(canvas, sheet);
    }

    public void Dispose() => _timer.Dispose();
}
