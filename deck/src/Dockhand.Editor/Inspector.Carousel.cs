using Avalonia.Controls;
using Dockhand.Core.Configuration;
using DeckControl = Dockhand.Device.Control;

namespace Dockhand.Editor;

/// <summary>The press of a carousel key: its entries, and how it turns.</summary>
internal sealed partial class Inspector
{
    private void BuildCarousel(DeckControl control, KeyCarousel carousel)
    {
        BuildEntries(new EntryList($"{_session.Page} {control}", () => _session.CarouselOf(control)?.Items ?? [],
            (entries, field) => _session.ChangeCarousel(control, c => c.Items = entries, field))
        {
            Hint = "Drag tiles from below into this list, or click one to add it at the end.",
        });

        var turning = Section("Turning");
        turning.Children.Add(Dropdown("Next one after", "CarouselSeconds",
            new[] { 3, 6, 10, 15, 30, 60 }.Append(carousel.Seconds).Where(s => s > 0).Distinct().Order().Append(0).Select(s => (s, s == 0 ? "Only by hand" : s == 1 ? "1 second" : $"{s} seconds")), Math.Max(0, carousel.Seconds),
            seconds => _session.ChangeCarousel(control, c => c.Seconds = seconds), "After a press it stays for at least 10 seconds."));
        var other = carousel.Turn == KeyCarousel.ByKnob && _session.TurnedByKnob is { } first && first != control ? first : (DeckControl?)null;
        turning.Children.Add(Dropdown("By hand with", "CarouselTurn",
            [(KeyCarousel.ByKnob, "The big knob"), (KeyCarousel.ByHolding, "A long press"), (KeyCarousel.ByNothing, "Nothing")], carousel.Turn,
            turn => _session.ChangeCarousel(control, c => c.Turn = turn),
            other is { } taken ? $"On this page the big knob already turns the carousel on {Heading(taken).ToLowerInvariant()}."
                : carousel.Turn == KeyCarousel.ByKnob ? "On this page, turning the big knob then does nothing else. Pressing it works as usual."
                : carousel.Turn == KeyCarousel.ByHolding ? "Hold the key to see the next one. A normal press then runs when you let go." : null));
        var attention = new ToggleSwitch { Name = "CarouselAttention", IsChecked = carousel.Attention, OnContent = "On", OffContent = "Off" };
        attention.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
                _session.ChangeCarousel(control, c => c.Attention = attention.IsChecked == true);
        };
        turning.Children.Add(Field("Come to the front when needed", attention, "A countdown that has finished shows at once, with an amber frame, and stays until you press the key."));
    }
}
