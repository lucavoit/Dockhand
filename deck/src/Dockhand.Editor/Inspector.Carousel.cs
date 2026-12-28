using Avalonia.Controls;
using Dockhand.Core.Configuration;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The press of a carousel key: its entries, and how it turns.</summary>
internal sealed partial class Inspector
{
    private void BuildCarousel(DeckControl control, KeyCarousel carousel)
    {
        BuildEntries(null);

        var turning = Section(T("Turning", "Weiterschalten"));
        turning.Children.Add(Dropdown(T("Next one after", "Nächstes nach"), "CarouselSeconds",
            new[] { 3, 6, 10, 15, 30, 60 }.Append(carousel.Seconds).Where(s => s > 0).Distinct().Order().Append(0).Select(s => (s, s == 0 ? T("Only by hand", "Nur von Hand") : s == 1 ? T("1 second", "1 Sekunde") : T($"{s} seconds", $"{s} Sekunden"))), Math.Max(0, carousel.Seconds),
            seconds => _session.ChangeCarousel(control, c => c.Seconds = seconds), T("After a press it stays for at least 10 seconds.", "Nach einem Druck bleibt es mindestens 10 Sekunden.")));
        var other = carousel.Turn == KeyCarousel.ByKnob && _session.TurnedByKnob is { } first && first != control ? first : (DeckControl?)null;
        turning.Children.Add(Dropdown(T("By hand with", "Von Hand mit"), "CarouselTurn",
            [(KeyCarousel.ByKnob, T("The big knob", "Dem großen Regler")), (KeyCarousel.ByHolding, T("A long press", "Langem Drücken")), (KeyCarousel.ByNothing, T("Nothing", "Nichts"))], carousel.Turn,
            turn => _session.ChangeCarousel(control, c => c.Turn = turn),
            other is { } taken ? T($"On this page the big knob already turns the carousel on {Heading(taken).ToLowerInvariant()}.", $"Auf dieser Seite schaltet der große Regler schon das Karussell auf {Heading(taken)} weiter.")
                : carousel.Turn == KeyCarousel.ByKnob ? T("On this page, turning the big knob then does nothing else. Pressing it works as usual.", "Auf dieser Seite tut der große Regler beim Drehen dann nichts anderes. Drücken geht wie gewohnt.")
                : carousel.Turn == KeyCarousel.ByHolding ? T("Hold the key to see the next one. A normal press then runs when you let go.", "Halte die Taste, um das nächste zu sehen. Ein normaler Druck läuft dann beim Loslassen.") : null));
        var attention = new ToggleSwitch { Name = "CarouselAttention", IsChecked = carousel.Attention, OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
        attention.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
                _session.ChangeCarousel(control, c => c.Attention = attention.IsChecked == true);
        };
        turning.Children.Add(Field(T("Come to the front when needed", "Nach vorne holen, wenn nötig"), attention, T("A countdown that has finished shows at once, with an amber frame, and stays until you press the key.", "Ein abgelaufener Countdown zeigt sich sofort, mit gelbem Rahmen, und bleibt, bis du die Taste drückst.")));
    }
}
