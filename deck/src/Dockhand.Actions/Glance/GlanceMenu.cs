using Dockhand.Actions.Departures;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Glance;

/// <summary>
/// Cards to read, nothing to choose: all of them together, and with a turn of the knob one after the other
/// with everything they know. A press only closes it.
/// </summary>
public sealed class GlanceMenu(IServiceProvider provider, IEnumerable<GlanceCardKind> kinds, Integrations? integrations = null) : PopupMenu
{
    public const string All = "all", Single = "single";

    /// <summary>What it shows until the user changes it.</summary>
    public static readonly IReadOnlyList<MenuCard> Starters = [new("departures"), new("weather"), new("toggl"), new("pc")];

    private const float Width = 420, Left = 18, Head = 24, Line = 34, Gap = 10, Row = 50, MinHeight = 250, MaxHeight = 560;

    private IReadOnlyList<GlanceCard>? _cards;
    private float _height;

    /// <summary>The card that fills the menu; -1 = all of them.</summary>
    private int _index;

    private IReadOnlyList<GlanceCard> List
    {
        get
        {
            if (_cards is not null)
                return _cards;
            var cards = new List<GlanceCard>();
            foreach (var entry in Cards ?? Starters)
            {
                if (entry.Hidden || kinds.FirstOrDefault(k => string.Equals(k.Id, entry.Show, StringComparison.OrdinalIgnoreCase)) is not { } kind)
                    continue; // a kind from a later version
                if (integrations?.IsCardOff(kind.Id) == true)
                    continue;
                var card = (GlanceCard)ActivatorUtilities.CreateInstance(provider, kind.Type);
                card.Kind = kind;
                card.Name = string.IsNullOrWhiteSpace(entry.Name) ? kind.Name : entry.Name;
                card.Bind(entry.Settings);
                cards.Add(card);
            }
            _cards = cards;
            _index = HasOverview ? -1 : 0;
            _height = Math.Clamp(HasOverview ? 2 * Gap + 4 + cards.Sum(HeightOf) - Gap : 0, MinHeight, MaxHeight);
            return cards;
        }
    }

    /// <summary>With a single card, all of them is that one.</summary>
    private bool HasOverview => Look != Single && _cards is { Count: > 1 };

    private static float HeightOf(GlanceCard card) => Head + card.OverviewRows * Line + Gap;

    public override SKSize Size
    {
        get
        {
            _ = List;
            return new(Width, _height);
        }
    }

    /// <summary>The name of the card that fills the menu, or null for all of them.</summary>
    internal string? Open => List.Count > 0 && _index >= 0 ? List[_index].Name : null;

    public override void Turn(int delta)
    {
        var count = List.Count;
        if (count == 0)
            return;
        // The overview is one more stop on the way round.
        var first = HasOverview ? -1 : 0;
        var stops = count - first;
        _index = ((_index - first + delta) % stops + stops) % stops + first;
    }

    public override void Draw(KeyCanvas canvas)
    {
        var cards = List;
        if (cards.Count == 0)
            canvas.Text(T("No cards to show. Add some in the editor.", "Keine Karten zu zeigen. Füg im Editor welche hinzu."), Width / 2, _height / 2, 16, Theme.Dim, FontWeight.SemiBold);
        else if (_index < 0)
            DrawAll(canvas, cards);
        else
            DrawOne(canvas, cards[_index]);
    }

    /// <summary>A card must not take the menu down with it.</summary>
    private static IReadOnlyList<GlanceRow> Read(Func<IReadOnlyList<GlanceRow>> rows)
    {
        try
        {
            return rows();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return [new GlanceRow(ex.GetBaseException().Message) { Faded = true }];
        }
    }

    private void DrawAll(KeyCanvas canvas, IReadOnlyList<GlanceCard> cards)
    {
        var y = Gap + 2;
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            var room = _height - y - (i < cards.Count - 1 ? 22 : 0);
            if (HeightOf(card) - Gap > room)
            {
                canvas.Text(T($"{cards.Count - i} more: turn the knob", $"{cards.Count - i} weitere: Regler drehen"), Width / 2, _height - 13, 13, Theme.Dim, FontWeight.SemiBold);
                return;
            }
            canvas.Icon(card.Kind.Icon, Left + 7, y + Head / 2 + 1, 15, card.Kind.Color);
            canvas.Text(canvas.Fit(card.Name, Width - 2 * Left - 22, 13, FontWeight.SemiBold), Left + 21, y + 17, 13, Theme.Dim, FontWeight.SemiBold, SKTextAlign.Left);
            y += Head;
            foreach (var row in Read(card.Overview).Take(card.OverviewRows))
            {
                DrawLine(canvas, card, row, y);
                y += Line;
            }
            y = Gap + 2 + cards.Take(i + 1).Sum(HeightOf);
            if (i < cards.Count - 1)
                canvas.Rect(Left, y - Gap / 2, Width - 2 * Left, 1, Theme.Dim.WithAlpha(50));
        }
    }

    private void DrawOne(KeyCanvas canvas, GlanceCard card)
    {
        canvas.Icon(card.Kind.Icon, Left + 11, 27, 23, card.Kind.Color);
        canvas.Text(canvas.Fit(card.Name, Width - 2 * Left - 90, 18, FontWeight.SemiBold), Left + 32, 33, 18, Theme.Text, FontWeight.SemiBold, SKTextAlign.Left);
        if (List.Count > 1)
            canvas.Text(T($"{_index + 1} of {List.Count}", $"{_index + 1} von {List.Count}"), Width - Left, 32, 13, Theme.Dim, align: SKTextAlign.Right);
        var footer = card.Footer;
        var bottom = _height - (footer.Length > 0 ? 30 : 12);
        var y = 50f;
        foreach (var row in Read(card.Details))
        {
            if (y + Row > bottom)
                break;
            DrawRow(canvas, card, row, y);
            y += Row;
        }
        if (footer.Length > 0)
            canvas.Text(canvas.Fit(footer, Width - 2 * Left, 12), Left, _height - 14, 12, Theme.Dim, align: SKTextAlign.Left);
    }

    private static SKColor Ink(GlanceRow row) => row.Faded ? Theme.Dim : Theme.Text;

    private static float Badge(KeyCanvas canvas, GlanceCard card, GlanceRow row, float y, float height)
    {
        if (row.Badge is not { Length: > 0 } badge)
        {
            if (row.Icon is not { } icon)
                return Left;
            canvas.Icon(icon, Left + 11, y + height / 2, 21, row.Faded ? Theme.Dim : row.Color ?? card.Kind.Color);
            return Left + 32;
        }
        const float size = 14;
        var width = Math.Clamp(canvas.Measure(badge, size, FontWeight.Bold) + 12, 40, 76);
        var color = row.Color ?? card.Kind.Color;
        GlanceBadge.Draw(canvas, badge, Left, y, width, height, size, row.Faded ? color.WithAlpha(120) : color);
        return Left + width + 10;
    }

    /// <summary>Everything in one line; the notes give way first.</summary>
    private static void DrawLine(KeyCanvas canvas, GlanceCard card, GlanceRow row, float y)
    {
        var x = Badge(canvas, card, row, y + 4, 23);
        var right = Width - Left;
        var baseline = y + 21;
        if (row.Value.Length > 0)
        {
            canvas.Text(row.Value, right, baseline, 17, row.ValueColor ?? Ink(row), FontWeight.SemiBold, SKTextAlign.Right);
            right -= canvas.Measure(row.Value, 17, FontWeight.SemiBold) + 10;
        }
        var text = canvas.Fit(row.Text, right - x, 16, FontWeight.SemiBold);
        canvas.Text(text, x, baseline, 16, Ink(row), FontWeight.SemiBold, SKTextAlign.Left);
        x += canvas.Measure(text, 16, FontWeight.SemiBold) + 8;
        if (row.Note.Length > 0 && right - x > 40)
            canvas.Text(canvas.Fit(row.Note, right - x, 13), x, baseline, 13, Theme.Dim, align: SKTextAlign.Left);
        if (row.Level is { } level)
            Bar(canvas, card, row, y + 27, level);
    }

    private static void DrawRow(KeyCanvas canvas, GlanceCard card, GlanceRow row, float y)
    {
        var x = Badge(canvas, card, row, y + 9, 26);
        var right = Width - Left;
        var single = row.Note.Length == 0 && row.ValueNote.Length == 0;
        var baseline = y + (single ? 27 : 20);
        var valueWidth = 0f;
        if (row.Value.Length > 0)
        {
            canvas.Text(row.Value, right, baseline, 18, row.ValueColor ?? Ink(row), FontWeight.SemiBold, SKTextAlign.Right);
            valueWidth = canvas.Measure(row.Value, 18, FontWeight.SemiBold) + 12;
        }
        canvas.Text(canvas.Fit(row.Text, right - x - valueWidth, 17, FontWeight.SemiBold), x, baseline, 17, Ink(row), FontWeight.SemiBold, SKTextAlign.Left);
        var noteWidth = 0f;
        if (row.ValueNote.Length > 0)
        {
            canvas.Text(row.ValueNote, right, y + 38, 13, row.ValueColor ?? Theme.Dim, align: SKTextAlign.Right);
            noteWidth = canvas.Measure(row.ValueNote, 13) + 12;
        }
        if (row.Note.Length > 0)
            canvas.Text(canvas.Fit(row.Note, right - x - noteWidth, 13), x, y + 38, 13, Theme.Dim, align: SKTextAlign.Left);
        if (row.Level is { } level)
            Bar(canvas, card, row, y + (single ? 36 : 43), level);
    }

    private static void Bar(KeyCanvas canvas, GlanceCard card, GlanceRow row, float y, float level)
    {
        const float width = Width - 2 * Left;
        canvas.RoundRect(Left, y, width, 4, 2, Theme.Dim.WithAlpha(60));
        if (level > 0)
            canvas.RoundRect(Left, y, Math.Max(4, width * Math.Clamp(level, 0, 1)), 4, 2, row.Color ?? card.Kind.Color);
    }
}
