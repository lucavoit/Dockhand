using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Device;
using Microsoft.Extensions.Logging;

namespace Dockhand.Core.Runtime;

/// <summary>
/// Carousel keys (see <see cref="KeyCarousel"/>). Each entry is a binding of its own that keeps running while
/// another one shows, so timers go on. The one on show is the one in <see cref="_bindings"/>: it gets the
/// presses and draws the key, like any other.
/// </summary>
public sealed partial class DeckRuntime
{
    /// <summary>Which entry showed last, so that a page looks the same when you come back to it.</summary>
    private readonly Dictionary<(string Page, Control Control), int> _carouselAt = new();

    private sealed record Carousel(KeyCarousel Settings, IReadOnlyList<Binding> Items, CarouselTurner Turner, string Page)
    {
        public Binding Shown => Items[Turner.At];

        /// <summary>The entry that was pressed and gets the release too, even if another one shows by then.</summary>
        public Binding? Pressed { get; set; }

        public bool TurnsByHolding => Settings.Turn == KeyCarousel.ByHolding && Items.Count > 1;
    }

    /// <summary>The bindings of a carousel key; returns the one on show. Null if the key has no entries.</summary>
    private Binding? CreateCarousel(Control control, Slot slot)
    {
        if (!control.HasDisplay || control.Index >= InputBinding.PadBase || KeyCarousel.Of(slot) is not { } settings || settings.SlotsOn(slot) is not { Count: > 0 } slots)
            return null;
        var items = slots.Select(s => CreateBinding(control, s)).ToList();
        var turner = new CarouselTurner(items.Count, settings.Seconds, settings.Attention, _carouselAt.GetValueOrDefault((_page, control)), Environment.TickCount64);
        var carousel = new Carousel(settings, items, turner, _page);
        var fingerprint = FingerprintOf(slot);
        foreach (var item in items)
            (item.Carousel, item.Fingerprint) = (carousel, fingerprint);
        return carousel.Shown;
    }

    /// <summary>In a key group the picture is the group's, so nobody would see which action is up: there it stays.</summary>
    private bool CanTurn(Control control) => GroupOf(control.Index, _session?.Model.DisplayKeys ?? KeysWithoutModel) is null;

    /// <summary>Lets <paramref name="turn"/> change what a carousel shows, and shows it.</summary>
    private void Turn(Carousel carousel, Func<CarouselTurner, bool> turn)
    {
        lock (_gate)
        {
            var before = carousel.Shown;
            if (!ReferenceEquals(_bindings.GetValueOrDefault(before.Control), before) || !turn(carousel.Turner))
                return; // another page meanwhile, or nothing changed
            _bindings[before.Control] = carousel.Shown;
            _carouselAt[(carousel.Page, before.Control)] = carousel.Turner.At;
        }
        carousel.Shown.RequestRedraw();
    }

    private List<Carousel> Carousels()
    {
        lock (_gate)
            return [.. _bindings.Values.Select(b => b.Carousel).OfType<Carousel>().OrderBy(c => c.Shown.Control.Index)];
    }

    private void TickCarousels()
    {
        if (_popups?.IsOpen == true)
            return; // it belongs to the action on show
        foreach (var carousel in Carousels().Where(c => CanTurn(c.Shown.Control)))
            Turn(carousel, t => t.Tick(Environment.TickCount64));
    }

    /// <summary>The knob turns the page's first carousel that wants it, on a key or a group. False if there is none, or a menu is open.</summary>
    private bool TurnByKnob(InputEvent input)
    {
        if (input.Kind != InputKind.Turn || input.Control != Control.Knob(KeyCarousel.Knob) || _popups?.IsOpen == true)
            return false;
        var carousel = Carousels().FirstOrDefault(c => c.Settings.Turn == KeyCarousel.ByKnob && c.Items.Count > 1 && CanTurn(c.Shown.Control));
        var group = GroupTurns().Where(g => g.Settings.Turn == KeyCarousel.ByKnob).MinBy(g => g.Keys[0]);
        bool By(CarouselTurner t) => t.Turn(Math.Sign(input.Delta), Environment.TickCount64);
        if (group is not null && (carousel is null || group.Keys[0] < carousel.Shown.Control.Index))
            Turn(group, By);
        else if (carousel is not null)
            Turn(carousel, By);
        else
            return false;
        return true;
    }

    /// <summary>The binding a touch of a carousel key is meant for.</summary>
    private Binding Aim(Binding binding, InputKind kind, bool releases)
    {
        if (binding.Carousel is not { } carousel)
            return binding;
        if (kind == InputKind.Up)
        {
            lock (_gate)
            {
                carousel.Turner.Release();
                (var pressed, carousel.Pressed) = (carousel.Pressed, null);
                return pressed ?? binding;
            }
        }
        if (_popups?.IsOpen != true)
        {
            Turn(carousel, t => t.Press(Environment.TickCount64, releases));
            carousel.Shown.RequestRedraw(); // the frame of one that waited goes
        }
        return releases ? carousel.Pressed = carousel.Shown : carousel.Shown;
    }

    /// <summary>
    /// Draws an entry only to learn whether it needs someone: its state pulses. Entries that aren't on show get
    /// nothing but this, which also keeps those going that notice things while drawing, such as a countdown.
    /// </summary>
    private void Listen(Carousel carousel, Binding item)
    {
        if (!item.ShownReady)
            return;
        var needed = false;
        try
        {
            // Also while live states are off: then the key only looks as usual, but a finished countdown still counts.
            var style = new KeyStyle { Live = new LiveKey(LiveStateAttribute.Of(item.Shown.GetType()), item.Slot.Live) };
            KeyRenderer.Record(item.Shown.Render, style, out var drawn);
            needed = drawn.Pulses;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Can't tell whether {Action} needs someone", item.Slot.Action); // the key itself shows the error
        }
        lock (_gate)
            carousel.Turner.Call(carousel.Items.ToList().IndexOf(item), needed);
    }
}
