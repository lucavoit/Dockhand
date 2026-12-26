using Dockhand.Core.Configuration;

namespace Dockhand.Core.Rings;

public enum RingStep
{
    /// <summary>Opens the ring until the button or key is let go.</summary>
    OpenHeld,

    /// <summary>Opens the ring until something is chosen.</summary>
    OpenStaying,

    /// <summary>Let go: takes what is under the pointer.</summary>
    Release,

    /// <summary>It was a normal click after all: do it for the program below.</summary>
    PassClick,

    /// <summary>It is a normal drag: press the button for the program below. The release then reaches it by itself.</summary>
    PassDown,
}

/// <summary>
/// Tells hold, press and double press of the ring's inputs apart, and which mouse clicks were meant for the
/// program below. Keeps no time itself, like <see cref="Runtime.PressSorter{T}"/>: <see cref="DueAt"/> says
/// when to call <see cref="Tick"/>. Used on one thread.
/// </summary>
public sealed class RingPresses
{
    public const int HoldMs = 180, DoubleMs = 300, DragPixels = 8;

    private sealed record Touch(RingInput Input, bool Hold, bool Press, bool Double, int X, int Y, long HoldAt)
    {
        public bool Done { get; set; }
        public bool Opened { get; set; }
        public bool Passed { get; set; }
    }

    private Touch? _held;
    private (RingInput Input, bool Press, long Until)? _waiting;

    /// <summary>What is held down now, if it is one of the ring's.</summary>
    public RingInput? Held => _held?.Input;

    public long? DueAt => _held is { Done: false, Hold: true } held ? held.HoldAt : _waiting?.Until;

    public IReadOnlyList<(RingStep Step, RingInput Input)> Down(RingInput input, IReadOnlyCollection<string> hows, int x, int y, long now)
    {
        List<(RingStep, RingInput)> steps = [];
        var second = false;
        if (_waiting is { } waiting)
        {
            second = waiting.Input == input && now < waiting.Until;
            if (!second)
                Single(waiting.Input, waiting.Press, steps);
            _waiting = null;
        }
        var hold = hows.Contains(RingTrigger.Hold);
        // A key that only holds has nothing to wait for. A mouse button may become a click.
        var atOnce = hold && !input.IsMouse && hows.Count == 1;
        var held = _held = new Touch(input, hold, hows.Contains(RingTrigger.Press), hows.Contains(RingTrigger.Double), x, y, now + HoldMs);
        if (second && held.Double)
        {
            held.Done = true;
            steps.Add((RingStep.OpenStaying, input));
        }
        else if (atOnce)
            Open(held, steps);
        return steps;
    }

    public IReadOnlyList<(RingStep Step, RingInput Input)> Move(int x, int y)
    {
        if (_held is not { Done: false, Input.IsMouse: true } held || Math.Max(Math.Abs(x - held.X), Math.Abs(y - held.Y)) <= DragPixels)
            return [];
        List<(RingStep, RingInput)> steps = [];
        if (held.Hold)
            Open(held, steps);
        else
        {
            held.Done = held.Passed = true;
            steps.Add((RingStep.PassDown, held.Input));
        }
        return steps;
    }

    /// <summary><paramref name="mine"/> is false if the release belongs to the program below.</summary>
    public IReadOnlyList<(RingStep Step, RingInput Input)> Up(RingButton? button, long now, out bool mine)
    {
        mine = false;
        if (_held is not { } held || held.Input.Button != button)
            return [];
        _held = null;
        mine = !held.Passed;
        if (held.Done)
            return held.Opened ? [(RingStep.Release, held.Input)] : [];
        if (held.Double)
        {
            _waiting = (held.Input, held.Press, now + DoubleMs);
            return [];
        }
        List<(RingStep, RingInput)> steps = [];
        Single(held.Input, held.Press, steps);
        return steps;
    }

    public IReadOnlyList<(RingStep Step, RingInput Input)> Tick(long now)
    {
        List<(RingStep, RingInput)> steps = [];
        if (_held is { Done: false, Hold: true } held && now >= held.HoldAt)
            Open(held, steps);
        if (_waiting is { } waiting && now >= waiting.Until)
        {
            _waiting = null;
            Single(waiting.Input, waiting.Press, steps);
        }
        return steps;
    }

    public void Reset() => (_held, _waiting) = (null, null);

    private static void Open(Touch held, List<(RingStep, RingInput)> steps)
    {
        held.Done = held.Opened = true;
        steps.Add((RingStep.OpenHeld, held.Input));
    }

    private static void Single(RingInput input, bool press, List<(RingStep, RingInput)> steps)
    {
        if (press)
            steps.Add((RingStep.OpenStaying, input));
        else if (input.IsMouse)
            steps.Add((RingStep.PassClick, input));
    }
}
