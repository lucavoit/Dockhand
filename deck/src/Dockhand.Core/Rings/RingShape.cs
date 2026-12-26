using SkiaSharp;

namespace Dockhand.Core.Rings;

/// <summary>Sizes and shapes of the ring, in logical pixels around its middle. Angles are degrees clockwise from the top.</summary>
public static class RingShape
{
    public const float Hole = 40, Inner = 46, Outer = 124, FanInner = 127, FanOuter = 183;

    /// <summary>The angle one entry of a fan takes.</summary>
    public const float FanStep = 27;

    private const float Gap = 3;

    public static float Middle(int index, int count) => index * 360f / count;

    public static SKPoint At(float radius, float degrees)
    {
        var a = degrees * MathF.PI / 180;
        return new SKPoint(radius * MathF.Sin(a), -radius * MathF.Cos(a));
    }

    /// <summary>Below the middle, clockwise runs from right to left; a fan there is turned around so that it still reads left to right.</summary>
    public static bool Mirrored(int slice, int slices) => Middle(slice, slices) is > 91 and < 269;

    /// <summary>The middle angle of a fan's entry.</summary>
    public static float FanMiddle(int slice, int slices, int entry, int entries) =>
        Middle(slice, slices) + (Mirrored(slice, slices) ? -1 : 1) * (entry - (entries - 1) / 2f) * FanStep;

    public static SKPath Slice(int index, int count) => Arc(Middle(index, count), 360f / count, Inner, Outer);

    public static SKPath FanEntry(int slice, int slices, int entry, int entries) => Arc(FanMiddle(slice, slices, entry, entries), FanStep, FanInner, FanOuter);

    /// <summary>A piece of a ring whose straight sides leave the same gap at every radius.</summary>
    private static SKPath Arc(float middle, float width, float inner, float outer)
    {
        float Inset(float radius) => Gap / radius * 180 / MathF.PI / 2;
        var path = new SKPath();
        var (o, i) = (Inset(outer), Inset(inner));
        path.ArcTo(new SKRect(-outer, -outer, outer, outer), middle - width / 2 + o - 90, width - 2 * o, true);
        path.ArcTo(new SKRect(-inner, -inner, inner, inner), middle + width / 2 - i - 90, -(width - 2 * i), false);
        path.Close();
        return path;
    }
}

/// <summary>
/// What is chosen on a ring, by pointer or by turning. A fan sits right on the outside of its slice and is wider
/// than it, so on the way to an outer entry the pointer crosses the slice next door: the fan stays open for that.
/// </summary>
public sealed class RingChoice(IReadOnlyList<int> fans)
{
    /// <summary>How far beside a fan it still counts as pointed at.</summary>
    private const float FanMargin = 14;

    private float _last;

    /// <summary>The slice, or -1.</summary>
    public int Slice { get; private set; } = -1;

    /// <summary>The entry of the slice's fan, or -1.</summary>
    public int Entry { get; private set; } = -1;

    private int FanCount => Slice < 0 ? 0 : fans[Slice];

    /// <summary>True if something would run now; a slice with a fan runs nothing itself.</summary>
    public bool IsComplete => Slice >= 0 && (FanCount == 0 || Entry >= 0);

    /// <summary>The pointer is at (x, y) from the middle. <paramref name="still"/>: it has stopped moving there.</summary>
    public void Point(float x, float y, bool still = false)
    {
        var count = fans.Count;
        var radius = MathF.Sqrt(x * x + y * y);
        var outward = radius >= _last;
        _last = radius;
        if (radius < RingShape.Hole || count == 0)
        {
            (Slice, Entry) = (-1, -1);
            return;
        }
        var angle = MathF.Atan2(x, -y) * 180 / MathF.PI;
        var slice = (int)MathF.Floor((angle + 360 + 180f / count) % 360 / (360f / count)) % count;
        if (FanCount is > 0 and var entries)
        {
            var span = entries * RingShape.FanStep;
            var at = Turned(angle - RingShape.Middle(Slice, count)) + span / 2;
            if (radius > RingShape.Outer)
            {
                if (at > -FanMargin && at < span + FanMargin)
                {
                    var entry = Math.Clamp((int)MathF.Floor(at / RingShape.FanStep), 0, entries - 1);
                    Entry = RingShape.Mirrored(Slice, count) ? entries - 1 - entry : entry;
                    return;
                }
            }
            else if (slice != Slice && at >= 0 && at < span && outward && !still)
            {
                Entry = -1; // on the way to the fan
                return;
            }
        }
        (Slice, Entry) = (slice, -1);
    }

    /// <summary>Turns through the slices, or through the entries once in a fan.</summary>
    public void Turn(int delta)
    {
        if (fans.Count == 0 || delta == 0)
            return;
        if (Entry >= 0)
            Entry = Wrap(Entry + delta, FanCount);
        else
            Slice = Slice < 0 ? Wrap(delta > 0 ? delta - 1 : delta, fans.Count) : Wrap(Slice + delta, fans.Count);
    }

    /// <summary>Goes into the fan of the slice. False if there is none, or it is in there already.</summary>
    public bool EnterFan()
    {
        if (FanCount == 0 || Entry >= 0)
            return false;
        Entry = 0;
        return true;
    }

    private static int Wrap(int value, int count) => ((value % count) + count) % count;

    private static float Turned(float degrees) => ((degrees + 540) % 360 + 360) % 360 - 180;
}
