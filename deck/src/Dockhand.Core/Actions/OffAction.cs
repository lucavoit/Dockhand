using Dockhand.Core.Rendering;
using SkiaSharp;

namespace Dockhand.Core.Actions;

/// <summary>Stands in for something whose integration is turned off: its icon and name, grey and faint. A press does nothing.</summary>
public sealed class OffAction(Action<KeyCanvas> face) : DeckAction
{
    /// <summary><paramref name="integration"/> lends its icon to an action without one of its own.</summary>
    public OffAction(ActionFace face, Configuration.Integration? integration = null) : this(canvas =>
    {
        canvas.Surface(face.Color);
        canvas.IconAndLabel((x, y, size) =>
        {
            if (face.Icon is { } icon)
                icon(canvas, x, y, size);
            else
                canvas.Icon(integration?.Icon ?? "power", x, y, size, face.Color);
        }, face.Label, Theme.Text);
    })
    {
    }

    public override void Render(KeyCanvas canvas) => RenderPlaceholder(canvas);

    public override void RenderPlaceholder(KeyCanvas canvas) => Dim(canvas, face);

    /// <summary>Draws something in grey and faint.</summary>
    public static void Dim(KeyCanvas canvas, Action<KeyCanvas> draw)
    {
        const float r = 0.30f, g = 0.59f, b = 0.11f;
        using var paint = new SKPaint();
        paint.Color = SKColors.White.WithAlpha(120);
        using var grey = SKColorFilter.CreateColorMatrix([r, g, b, 0, 0, r, g, b, 0, 0, r, g, b, 0, 0, 0, 0, 0, 1, 0]);
        paint.ColorFilter = grey;
        canvas.Clear(SKColors.Black);
        var saved = canvas.Canvas.SaveLayer(paint);
        try
        {
            draw(canvas);
        }
        finally
        {
            canvas.Canvas.RestoreToCount(saved);
        }
    }
}
