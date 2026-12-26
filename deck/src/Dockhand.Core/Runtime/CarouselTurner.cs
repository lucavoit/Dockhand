namespace Dockhand.Core.Runtime;

/// <summary>
/// Decides which action of a carousel key is on show. Like <see cref="PressSorter{T}"/> it keeps no time
/// itself: every call gets the time in milliseconds. Not thread-safe.
/// </summary>
public sealed class CarouselTurner
{
    /// <summary>It stays this long after a press or a turn by hand.</summary>
    public const int RestMs = 10_000;

    /// <summary>A press this soon after it turned by itself was meant for the action before.</summary>
    public const int AimMs = 400;

    /// <summary>Nothing comes to the front this soon after a press, so that pressing again hits the same action.</summary>
    public const int SettleMs = 2_000;

    /// <summary>A release that is this late got lost.</summary>
    private const int LongestHoldMs = 30_000;

    /// <summary>Later than this and the deck was asleep or covered: the wait starts over.</summary>
    private const int MissedMs = 2_000;

    private readonly int _count, _every;
    private readonly bool _attention;
    private readonly HashSet<int> _calling = [], _seen = [];
    private long _due, _settled;
    private long? _held;
    private int? _back; // after something was brought to the front of one that only turns by hand
    private (int Item, long At)? _before; // what it showed until it turned by itself

    public CarouselTurner(int count, int seconds, bool attention, int at, long now)
    {
        (_count, _every, _attention) = (count, Math.Max(0, seconds) * 1000, attention);
        At = at >= 0 && at < count ? at : 0;
        _due = now + _every;
    }

    /// <summary>The action on show.</summary>
    public int At { get; private set; }

    /// <summary>Which way it turned last: 1 to the next one, -1 back.</summary>
    public int Direction { get; private set; } = 1;

    /// <summary>True while the action on show waits for a press.</summary>
    public bool Waits => _attention && Unseen(At);

    private bool Unseen(int item) => _calling.Contains(item) && !_seen.Contains(item);

    /// <summary>An action tells whether it needs someone. It has to stop needing someone before it can call again.</summary>
    public void Call(int item, bool needed)
    {
        if (needed)
            _calling.Add(item);
        else if (_calling.Remove(item))
            _seen.Remove(item);
    }

    /// <summary>Turned by hand. True if another action shows now.</summary>
    public bool Turn(int by, long now)
    {
        if (_count < 2 || by == 0)
            return false;
        Seen(At); // turned away from it on purpose
        (_before, _back) = (null, null);
        Go(((At + by) % _count + _count) % _count, by);
        _due = now + Math.Max(RestMs, _every);
        _settled = now + SettleMs;
        return true;
    }

    /// <summary>A press begins. True if it brought back the action it was meant for; <see cref="At"/> is the one to run.</summary>
    /// <param name="releases">False if the deck never tells when a key is let go.</param>
    public bool Press(long now, bool releases = true)
    {
        var back = _before is { } before && now - before.At < AimMs && before.Item != At;
        if (back)
            Go(_before!.Value.Item, -Direction);
        _before = null;
        Seen(At);
        _held = releases ? now : null;
        _due = now + Math.Max(RestMs, _every);
        _settled = now + SettleMs;
        return back;
    }

    public void Release() => _held = null;

    /// <summary>Shows an item for a while, unless someone is just using what is there. True if another one shows now.</summary>
    public bool Bring(int item, long now)
    {
        if (_count < 2 || item < 0 || item >= _count || IsHeld(now) || now < _settled || Waits)
            return false;
        var before = At;
        if (before != item)
        {
            Itself(item, now);
            if (_every == 0)
                _back ??= before;
        }
        _due = now + Math.Max(RestMs, _every);
        return before != item;
    }

    private bool IsHeld(long now) => _held is { } since && now - since < LongestHoldMs;

    /// <summary>Time passes. True if it turned by itself.</summary>
    public bool Tick(long now)
    {
        if (_count < 2 || IsHeld(now) || Waits)
            return false;
        if (_attention && now >= _settled)
        {
            for (var step = 1; step < _count; step++)
            {
                if (Unseen((At + step) % _count))
                    return Itself((At + step) % _count, now);
            }
        }
        if (_every == 0)
        {
            if (_back is not { } back || now < _due)
                return false;
            _back = null;
            return back != At && Itself(back, now, -1);
        }
        if (now < _due)
            return false;
        if (now - _due > MissedMs)
        {
            _due = now + _every;
            return false;
        }
        return Itself((At + 1) % _count, now);
    }

    private bool Itself(int item, long now, int direction = 1)
    {
        _before = (At, now);
        Go(item, direction);
        _due = now + _every;
        return true;
    }

    private void Go(int item, int direction) => (At, Direction) = (item, Math.Sign(direction));

    private void Seen(int item)
    {
        if (_calling.Contains(item))
            _seen.Add(item);
    }
}
