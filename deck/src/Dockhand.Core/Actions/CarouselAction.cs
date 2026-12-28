using Dockhand.Core.Rendering;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Actions;

/// <summary>
/// deck.carousel while nothing is in it. With entries the key runs those instead, see
/// <see cref="Runtime.CarouselTurner"/>.
/// </summary>
public sealed class CarouselAction : DeckAction
{
    public override Task OnKeyDownAsync()
    {
        ShowAlert();
        return Task.CompletedTask;
    }

    public override void Render(KeyCanvas canvas)
    {
        canvas.Surface();
        canvas.IconAndLabel((x, y, size) => canvas.Icon("gallery-horizontal", x, y, size, canvas.IconColor(Theme.Accent)), Title ?? T("Carousel", "Karussell"), Theme.Text);
    }

    public override void RenderPlaceholder(KeyCanvas canvas) => Render(canvas);

    /// <summary>One dot for each entry along the bottom edge, a larger one for the entry on show.</summary>
    public static void DrawDots(KeyCanvas canvas, int count, int at)
    {
        if (count < 2)
            return;
        const float step = 10, y = KeyCanvas.Size - 7;
        var left = KeyCanvas.Center - (count - 1) * step / 2;
        // On a dark strip, as the marks of a double press: it reads on any picture.
        canvas.RoundRect(left - 9, y - 6, (count - 1) * step + 18, 12, 6, new SkiaSharp.SKColor(0x0B, 0x0E, 0x15, 200));
        for (var i = 0; i < count; i++)
            canvas.Circle(left + i * step, y, i == at ? 3.6f : 2, i == at ? Theme.Accent : new SkiaSharp.SKColor(0xC3, 0xCB, 0xDA));
    }
}
