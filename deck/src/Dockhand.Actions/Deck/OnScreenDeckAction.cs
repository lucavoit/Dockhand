using Dockhand.Actions.Desktop;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using SkiaSharp;

namespace Dockhand.Actions.Deck;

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
