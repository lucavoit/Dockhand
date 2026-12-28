using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Popups;

/// <summary>A menu with choices one after the other, drawn as a list or a dial.</summary>
public abstract class ChoiceMenu : PopupMenu
{
    public const string List = "list", Dial = "dial", Ring = DeckMenu.Ring;

    /// <summary>More circles than this would touch; the dial then turns to the next set.</summary>
    internal const int PerDial = 8;

    /// <summary>The choices. Must stay the same once it isn't empty, so nothing moves under the user's hand.</summary>
    protected abstract IReadOnlyList<MenuChoice> Choices { get; }

    /// <summary>Above a list.</summary>
    protected virtual string Heading => Title;

    /// <summary>Shown while there is nothing to choose.</summary>
    protected abstract string EmptyText { get; }

    protected int Index { get; set; }

    private bool _turned;

    /// <summary>The choice whose fan is open, and where that choice stands.</summary>
    private MenuChoice? _inside;
    private int _outsideIndex;
    private IReadOnlyList<MenuChoice> _fan = [];

    /// <summary>What is turned through now: the choices, or an open fan with the way back at its end.</summary>
    private IReadOnlyList<MenuChoice> Shown => _inside is null ? Choices : _fan;

    public override bool Round => Look == Dial;
    public override SKSize Size => Round ? new(300, 300) : new(330, 286);

    internal string? Selected => Shown is { Count: > 0 } items ? items[Index].Name : null;

    public override void Turn(int delta)
    {
        if (Shown.Count is not (> 0 and var count))
            return;
        _turned = true;
        Index = ((Index + delta) % count + count) % count;
    }

    /// <summary>Running out of time without a turn only closes; a press takes what is highlighted.</summary>
    public override Func<Task>? Choose(bool pressed)
    {
        if (Shown.Count == 0 || !(_turned || pressed))
            return null;
        return _inside is null && Shown[Index].Fan.Count == 0 ? Take(Index) : Shown[Index].Run;
    }

    public override bool Enter()
    {
        if (Shown.ElementAtOrDefault(Index) is not { } choice)
            return false;
        if (choice.IsBack)
            Leave();
        else if (_inside is null && choice.Fan.Count > 0)
            Open(choice);
        else
            return false;
        _turned = false; // the time running out must not take what was only passed on the way
        return true;
    }

    private void Open(MenuChoice choice)
    {
        (_inside, _outsideIndex) = (choice, Index);
        _fan = [.. choice.Fan, new MenuChoice(T("Back", "Zurück"), Theme.Dim, () => "", ActionFaces.IconOf("arrow-left", Theme.Dim)) { IsBack = true }];
        Index = 0;
    }

    private void Leave() => (_inside, Index) = (null, _outsideIndex);

    public override IReadOnlyList<MenuChoice> OnRing() => [.. Choices.Select((c, i) => c.Fan.Count > 0 ? c : c with { Run = c.Run ?? Take(i) })];

    public override void Highlight(int index, int inFan)
    {
        if (_inside is not null)
            Leave();
        if (index < 0 || index >= Choices.Count)
            return;
        Index = index;
        if (inFan < 0 || inFan >= Choices[index].Fan.Count)
            return;
        Open(Choices[index]);
        Index = inFan;
    }

    /// <summary>The work for a choice, or null if there is nothing to do.</summary>
    protected abstract Func<Task>? Take(int index);

    public override void Draw(KeyCanvas canvas)
    {
        var items = Shown;
        if (items.Count == 0)
        {
            var y = Size.Height / 2;
            foreach (var line in canvas.Wrap(EmptyText, Size.Width - 90, 16, 3, FontWeight.SemiBold))
            {
                canvas.Text(line, Size.Width / 2, y, 16, Theme.Dim, FontWeight.SemiBold);
                y += 22;
            }
            return;
        }
        if (Round)
            DrawDial(canvas, items);
        else
            DrawList(canvas, items);
    }

    private static void Faded(KeyCanvas canvas, byte alpha, Action draw)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) };
        canvas.Canvas.SaveLayer(paint);
        draw();
        canvas.Canvas.Restore();
    }

    private void DrawList(KeyCanvas canvas, IReadOnlyList<MenuChoice> items)
    {
        const float left = 12, row = 44, selected = 54;
        var width = Size.Width - 2 * left;
        canvas.Text(canvas.Fit(_inside is null ? Heading : $"{Title} \u203A {_inside.Name}", width - 80, 13), left + 8, 27, 13, Theme.Dim, align: SKTextAlign.Left);
        canvas.Text(items[Index].IsBack ? "" : T($"{Index + 1} of {items.Count(i => !i.IsBack)}", $"{Index + 1} von {items.Count(i => !i.IsBack)}"), Size.Width - left - 8, 27, 13, Theme.Dim, align: SKTextAlign.Right);

        // The choice stays in the middle and the list moves. Short lists don't repeat.
        var around = Math.Min(2, (items.Count - 1) / 2);
        var extra = items.Count is 2 or 4 ? 1 : 0;
        for (var offset = -around; offset <= around + extra && offset <= 2; offset++)
        {
            var item = items[((Index + offset) % items.Count + items.Count) % items.Count];
            var middle = 40 + 2 * row + selected / 2 + offset switch { 0 => 0, < 0 => offset * row - 5, _ => offset * row + 5 };
            var alpha = Math.Abs(offset) switch { 0 => (byte)255, 1 => (byte)225, _ => (byte)125 };
            if (offset == 0)
            {
                var cartoon = canvas.Preset == KeyStyle.Cartoon;
                var fill = canvas.Preset switch
                {
                    KeyStyle.Cartoon => KeyCanvas.Mix(item.Color, SKColors.White, 0.3f),
                    KeyStyle.Glass => SKColors.White.WithAlpha(44),
                    _ => item.Color.WithAlpha(70),
                };
                if (cartoon)
                    canvas.RoundRect(left + 3, middle - selected / 2 + 4, width - 1, selected, 15, KeyCanvas.Ink);
                canvas.RoundRect(left, middle - selected / 2, width, selected, cartoon ? 15 : 11, fill);
                canvas.RoundRectOutline(left + 1, middle - selected / 2 + 1, width - 2, selected - 2, cartoon ? 14 : 10, cartoon ? 3.5f : canvas.Preset == KeyStyle.Glass ? 1.5f : 2,
                    canvas.Preset switch { KeyStyle.Cartoon => KeyCanvas.Ink, KeyStyle.Glass => SKColors.White.WithAlpha(150), _ => item.Color });
            }
            if (item.Icon is null)
                Faded(canvas, alpha, () =>
                {
                    if (canvas.Preset == KeyStyle.Cartoon)
                        canvas.Circle(left + 19, middle, 10, KeyCanvas.Ink);
                    canvas.Circle(left + 19, middle, 7, item.Color);
                });
            else
                Faded(canvas, alpha, () => item.Icon(canvas, left + 20, middle, 20));
            var note = item.Note();
            var fan = item.Fan.Count > 0;
            if (fan)
                Faded(canvas, alpha, () => canvas.Icon("chevron-right", Size.Width - left - 20, middle, 18, offset == 0 ? Theme.Text : Theme.Dim));
            var noteWidth = fan ? 24 : note.Length == 0 ? 0 : canvas.Measure(note, 13) + 12;
            var weight = offset == 0 ? FontWeight.SemiBold : FontWeight.Regular;
            canvas.Text(canvas.Fit(item.Name, width - 38 - 14 - noteWidth, 16, weight), left + 38, middle + 5.5f, 16,
                (offset == 0 ? Theme.Text : Theme.Dim).WithAlpha(alpha), weight, SKTextAlign.Left);
            if (note.Length > 0 && !fan)
                canvas.Text(note, Size.Width - left - 14, middle + 4.5f, 13, Theme.Dim.WithAlpha(alpha), align: SKTextAlign.Right);
        }
    }

    private void DrawDial(KeyCanvas canvas, IReadOnlyList<MenuChoice> items)
    {
        var middle = Size.Width / 2;
        var first = Index / PerDial * PerDial;
        var count = Math.Min(PerDial, items.Count - first);
        for (var i = 0; i < count; i++)
        {
            var item = items[first + i];
            var chosen = first + i == Index;
            var angle = (i / (float)count * 360 - 90) * MathF.PI / 180;
            var (x, y) = (middle + 112 * MathF.Cos(angle), middle + 112 * MathF.Sin(angle));
            var cartoon = canvas.Preset == KeyStyle.Cartoon;
            var color = chosen ? item.Color : cartoon ? KeyCanvas.Mix(item.Color, SKColors.White, 0.35f) : KeyCanvas.Mix(new SKColor(0x10, 0x14, 0x1D), item.Color, 0.6f);
            if (chosen && cartoon)
                canvas.Circle(x + 3, y + 4, 31, KeyCanvas.Ink);
            if (chosen || cartoon)
                canvas.Circle(x, y, chosen ? cartoon ? 31 : 30 : 26, cartoon ? KeyCanvas.Ink : SKColors.White);
            if (item.Fan.Count > 0)
                FanMark(canvas, x, y, angle, chosen ? 34 : 30);
            if (item.Icon is { } icon)
            {
                // Icons have their own colour, so they sit on a dark circle with a coloured ring.
                if (cartoon)
                    canvas.Circle(x, y, chosen ? 27 : 23, KeyCanvas.Mix(item.Color, SKColors.White, chosen ? 0.25f : 0.6f));
                else
                {
                    canvas.Circle(x, y, chosen ? 27 : 23, canvas.Preset == KeyStyle.Glass && chosen ? KeyCanvas.Mix(new SKColor(0x10, 0x14, 0x1D), item.Color, 0.7f) : canvas.Raised);
                    canvas.Arc(x, y, chosen ? 26 : 22, 0, 359.9f, 2, color);
                }
                Faded(canvas, chosen || cartoon ? (byte)255 : (byte)170, () => icon(canvas, x, y, chosen ? 28 : 23));
                continue;
            }
            canvas.Circle(x, y, chosen ? 27 : 23, color);
            var ink = color.Red * 0.3f + color.Green * 0.59f + color.Blue * 0.11f > (cartoon ? 125 : 165) ? new SKColor(0x10, 0x14, 0x1D) : SKColors.White;
            canvas.Text(item.Mark ?? Initials(item.Name), x, y + (chosen ? 6 : 5), chosen ? 17 : 15, ink, FontWeight.Bold, exactColor: true);
        }
        var current = items[Index];
        var lines = canvas.Wrap(current.Name, 144, 17, 2, FontWeight.SemiBold);
        var note = current.Note();
        if (current.Fan.Count > 0)
            note = T($"{current.Fan.Count} more", $"{current.Fan.Count} weitere");
        else if (note.Length == 0 && _inside is not null)
            note = T($"in {_inside.Name}", $"in {_inside.Name}");
        if (note.Length == 0 && items.Count > PerDial)
            note = T($"{Index + 1} of {items.Count}", $"{Index + 1} von {items.Count}");
        var top = middle + 6 - (lines.Count - 1) * 11 - (note.Length > 0 ? 9 : 0);
        foreach (var line in lines)
        {
            canvas.Text(canvas.Fit(line, 150, 17, FontWeight.SemiBold), middle, top, 17, Theme.Text, FontWeight.SemiBold);
            top += 22;
        }
        if (note.Length > 0)
            canvas.Text(canvas.Fit(note, 150, 13), middle, top - 1, 13, Theme.Dim);
    }

    /// <summary>A small arrow outside a circle that has more.</summary>
    private static void FanMark(KeyCanvas canvas, float x, float y, float angle, float from)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.4f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
            Color = canvas.Preset == KeyStyle.Cartoon ? KeyCanvas.Ink : SKColors.White.WithAlpha(200),
        };
        canvas.Canvas.Save();
        canvas.Canvas.Translate(x, y);
        canvas.Canvas.RotateRadians(angle + MathF.PI); // towards the middle: outside there is no room
        using var path = new SKPath();
        path.MoveTo(from, -5);
        path.LineTo(from + 4, 0);
        path.LineTo(from, 5);
        canvas.Canvas.DrawPath(path, paint);
        canvas.Canvas.Restore();
    }

    /// <summary>"Web Shop" → "WS", "Admin" → "A": two letters tell more projects apart.</summary>
    internal static string Initials(string name)
    {
        var words = name.Split([' ', '-', '_', '/', '.'], StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToList();
        return words.Count == 0 ? "?" : string.Concat(words.Take(2).Select(w => char.ToUpperInvariant(w[0])));
    }
}
