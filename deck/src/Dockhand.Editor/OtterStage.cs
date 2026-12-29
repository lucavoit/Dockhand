using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Companion;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>
/// Dockmar in the getting-started wizard. On the first page he waves at full size, with Helpmut beside him if Feierabend
/// runs. On his own page he turns into pixels and hops onto his key, and that key shows what he does there.
/// </summary>
internal sealed class OtterStage : Control
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly bool _withHelpmut;

    /// <param name="withHelpmut">Helpmut visits: Feierabend runs.</param>
    public OtterStage(bool withHelpmut)
    {
        _withHelpmut = withHelpmut;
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
            if (_withHelpmut)
            {
                // As large as each other, and both wave.
                size = Bounds.Width / 112;
                OtterArt.DrawFull(context, now, new OtterSpot(52 * size, Bounds.Height - 60 * size, size), stands: true);
                OtterArt.DrawFull(context, now, new OtterSpot(0, Bounds.Height - 60 * size, size), Otter.Dockmar);
                return;
            }
            OtterArt.DrawFull(context, now, new OtterSpot((Bounds.Width - 56 * size) / 2, Bounds.Height - 60 * size, size), Otter.Dockmar);
            return;
        }
        if (!Lives || Key.TranslatePoint(default, this) is not { } corner || Key.TranslatePoint(new Point(Key.Bounds.Width, Key.Bounds.Height), this) is not { } end)
            return;
        var key = new Rect(corner, end);
        const int pixels = 60;
        var to = new OtterSpot(key.X + (pixels / 2 - 25) * key.Width / pixels, key.Bottom - 57 * key.Height / pixels, key.Width / pixels);
        const int arrived = OtterArt.Arrived;
        if (now >= arrived)
        {
            DrawKey(context, key, now - arrived);
            return;
        }
        DrawKey(context, key, null); // his pier, before he is there
        var room = Bounds.Width * 0.42; // the left part, beside the picture of the deck
        var large = Math.Min(4, room / 62);
        OtterArt.DrawChange(context, now, new OtterSpot((room - 56 * large) / 2, (Bounds.Height - 58 * large) / 2, large), to, Otter.Dockmar);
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
            OtterPainter.Harbor(sheet, 12);
        if (arrived is not null)
            OtterPainter.Stand(sheet, Otter.Dockmar, pose, 30, calls ? 87 - (ms / 220 % 3 == 0 ? 1 : 0) : 59);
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
