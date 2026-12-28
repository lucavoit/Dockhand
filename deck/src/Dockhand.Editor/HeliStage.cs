using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Companion;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>
/// Helpmut in the getting-started wizard. On the first page he waves at full size; on his own page he turns into pixels
/// and hops onto the key where he lives, and that key shows what he does there.
/// </summary>
internal sealed class HeliStage : Control
{
    /// <summary>How long he takes to walk in when he is known already and comes small.</summary>
    private const int WalksIn = 1500, HopsUp = 800;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly bool _known;

    /// <param name="known">Feierabend introduced him already.</param>
    public HeliStage(bool known)
    {
        _known = known;
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => InvalidateVisual();
        AttachedToVisualTree += (_, _) => _timer.Start();
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    /// <summary>The key he hops onto; null on the first page.</summary>
    public Control? Key { get; init; }

    /// <summary>False while he shouldn't live there.</summary>
    public bool Lives { get; set; } = true;

    /// <summary>For tests: a fixed moment in ms.</summary>
    internal long? Moment { get; set; }

    public void Again()
    {
        _clock.Restart();
        InvalidateVisual();
    }

    private long Now => Moment ?? _clock.ElapsedMilliseconds;

    public override void Render(DrawingContext context)
    {
        var now = Now;
        if (Key is null)
        {
            // Beside the text, with his feet near the bottom.
            var size = Math.Min(Bounds.Width, Bounds.Height) / 64;
            OtterArt.DrawFull(context, now, new OtterSpot((Bounds.Width - 56 * size) / 2, Bounds.Height - 60 * size, size));
            return;
        }
        if (!Lives || Key.TranslatePoint(default, this) is not { } corner || Key.TranslatePoint(new Point(Key.Bounds.Width, Key.Bounds.Height), this) is not { } end)
            return;
        var key = new Rect(corner, end);
        const int pixels = 60;
        var to = new OtterSpot(key.X + (pixels / 2 - 25) * key.Width / pixels, key.Bottom - 57 * key.Height / pixels, key.Width / pixels);
        var arrived = _known ? WalksIn + HopsUp : OtterArt.Arrived;
        if (now >= arrived)
        {
            DrawKey(context, key, now - arrived);
            return;
        }
        DrawKey(context, key, null); // his meadow, before he is there
        var room = Bounds.Width * 0.42; // the left part, beside the picture of the deck
        if (!_known)
        {
            var size = Math.Min(4, room / 62);
            OtterArt.DrawChange(context, now, new OtterSpot((room - 56 * size) / 2, (Bounds.Height - 58 * size) / 2, size), to);
            return;
        }
        var (stop, feet) = (room - 70, Bounds.Height / 2 + 56);
        if (now < WalksIn)
            OtterArt.Stand(context, now / 130 % 2 == 0 ? "walk0" : "walk1", 40 + (stop - 40) * now / WalksIn, feet, 2);
        else
            OtterArt.DrawHop(context, (now - WalksIn) / (double)HopsUp, new OtterSpot(stop - 50, feet - 112, 2), to);
    }

    /// <summary>His life in short: he sits, calls because the tea is ready, is happy, and has a cup.</summary>
    private static void DrawKey(DrawingContext context, Rect key, long? arrived)
    {
        var ms = arrived ?? 0;
        var at = ms % 16000;
        var calls = at is >= 8200 and < 11200;
        var pose = ms < 900 ? "happy" : at < 8200 ? Moves.Idle(ms) : calls ? "alert" : at < 11900 ? "happy" : Moves.Drinking(at - 9500);
        var sheet = new PixelSheet(60, 60);
        if (calls)
            sheet.Fill(0, 0, 60, 60, 0xFF3A2A12);
        else
            HeliPainter.Meadow(sheet, 12);
        if (arrived is not null)
            HeliPainter.Stand(sheet, pose, 30, calls ? 87 - (ms / 220 % 3 == 0 ? 1 : 0) : 59);
        using var clip = context.PushClip(new RoundedRect(key, 8));
        OtterArt.Draw(context, sheet, key.X, key.Y, key.Width / 60);
        if (!calls)
            return;
        void Line(string text, double size, double y, IBrush color)
        {
            var line = new FormattedText(text, Culture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, weight: FontWeight.Bold), size, color);
            context.DrawText(line, new Point(key.Center.X - line.Width / 2, key.Y + y));
        }
        Line(T("Tea", "Tee"), key.Height * 0.15, key.Height * 0.04, Ui.Amber);
        Line("0:00", key.Height * 0.25, key.Height * 0.2, Brushes.White);
    }
}
