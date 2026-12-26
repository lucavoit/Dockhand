using Dockhand.Actions.Desktop;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using Dockhand.Core.Rings;
using SkiaSharp;

namespace Dockhand.Actions.Deck;

/// <summary>deck.ring: opens the ring of actions at the mouse pointer.</summary>
public sealed class OpenRingAction(IRingOpener ring) : LabelledAction<LabelSettings>
{
    protected override string DefaultLabel => "Ring";
    protected override string? DefaultIcon => "circle-dashed";
    protected override SKColor DefaultAccent => KeyCanvas.Color("#f59e0b");

    public override Task OnKeyDownAsync()
    {
        if (!ring.Open(held: false))
            ShowAlert();
        return Task.CompletedTask;
    }
}

/// <summary>deck.screen: shows or hides the on-screen deck.</summary>
public sealed class OnScreenDeckAction(IDeckOverlay overlay) : LabelledAction<LabelSettings>
{
    protected override string DefaultLabel => "Deck";
    protected override string? DefaultIcon => "layout-dashboard";
    protected override SKColor DefaultAccent => KeyCanvas.Color("#a78bfa");

    public override Task OnKeyDownAsync()
    {
        overlay.Toggle();
        return Task.CompletedTask;
    }
}
