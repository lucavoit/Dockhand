using Dockhand.Core.Actions;
using Dockhand.Core.Popups;
using Dockhand.Core.Rendering;
using SkiaSharp;

namespace Dockhand.Core.Rings;

/// <summary>What one slice or fan entry shows.</summary>
public sealed record RingFace(string Name, SKColor Color, Action<KeyCanvas, float, float, float>? Icon, IReadOnlyList<RingFace> Fan);

/// <summary>The ring as it is drawn at one moment, in the deck's look.</summary>
public sealed class RingPicture(string title, SKColor accent, IReadOnlyList<RingFace> faces, int slice, int entry, KeyStyle? style, float size = 1, float opacity = 1, OverlayPlace? place = null) : IOverlayPicture
{
    /// <summary>From the middle to the edge, with room for the shadow.</summary>
    public const float Radius = RingShape.FanOuter + 17;

    private static readonly SKColor Night = new(0x17, 0x1B, 0x26);

    public SKSize Size => new(2 * Radius * size, 2 * Radius * size);
    public float Opacity => opacity;
    public OverlayPlace? Place => place;

    public void Paint(SKCanvas canvas, float scale)
    {
        canvas.Clear(SKColors.Transparent);
        canvas.Save();
        canvas.Scale(scale * size);
        canvas.Translate(Radius, Radius);
        var keys = new KeyCanvas(canvas, PopupPicture.OnPanel(style));
        var tone = keys.Role(accent);

        for (var i = 0; i < faces.Count; i++)
        {
            using var path = RingShape.Slice(i, faces.Count);
            var chosen = i == slice;
            var chord = faces.Count < 3 ? 84 : 2 * 88 * MathF.Sin(MathF.PI / faces.Count) - 14;
            Piece(keys, path, faces[i], tone, chosen, RingShape.At(87, RingShape.Middle(i, faces.Count)), Math.Min(chord, 84), 24);
            if (faces[i].Fan.Count > 0)
                FanMark(keys, RingShape.Middle(i, faces.Count));
        }
        if (slice >= 0 && slice < faces.Count && faces[slice].Fan is { Count: > 0 } fan)
        {
            for (var j = 0; j < fan.Count; j++)
            {
                using var path = RingShape.FanEntry(slice, faces.Count, j, fan.Count);
                Piece(keys, path, fan[j], tone, j == entry, RingShape.At((RingShape.FanInner + RingShape.FanOuter) / 2, RingShape.FanMiddle(slice, faces.Count, j, fan.Count)), 62, 20);
            }
        }
        Center(keys, tone);
        canvas.Restore();
    }

    private void Center(KeyCanvas keys, SKColor tone)
    {
        using var circle = new SKPath();
        circle.AddCircle(0, 0, RingShape.Hole);
        var face = Fill(keys, circle, tone, chosen: false);
        keys.StandOn(face);
        var ink = InkOn(keys, face);
        const float room = 2 * RingShape.Hole - 12;
        if (slice < 0 || slice >= faces.Count)
        {
            keys.Canvas.DrawCircle(0, -10, 5.5f, new SKPaint { IsAntialias = true, Color = tone });
            var small = keys.Measure(title, 12, FontWeight.SemiBold) <= room ? 12 : 10.8f;
            keys.Text(keys.Fit(title, room + 2, small, FontWeight.SemiBold), 0, 13, small, ink, FontWeight.SemiBold);
            return;
        }
        var chosen = entry >= 0 && entry < faces[slice].Fan.Count ? faces[slice].Fan[entry] : faces[slice];
        var lines = keys.Wrap(chosen.Name, room, 13, 2, FontWeight.Bold);
        for (var i = 0; i < lines.Count; i++)
            keys.Text(keys.Fit(lines[i], room, 13, FontWeight.Bold), 0, 4.5f + (i - (lines.Count - 1) / 2f) * 15, 13, ink, FontWeight.Bold);
    }

    private static void Piece(KeyCanvas keys, SKPath path, RingFace what, SKColor tone, bool chosen, SKPoint at, float room, float icon)
    {
        var face = Fill(keys, path, tone, chosen);
        keys.StandOn(face);
        var ink = InkOn(keys, face);
        if (what.Icon is { } draw)
            draw(keys, at.X, at.Y - 7, icon);
        else
            keys.Circle(at.X, at.Y - 7, 6, chosen ? ink : what.Color);
        var text = keys.Measure(what.Name, 11.5f, FontWeight.SemiBold) <= room ? 11.5f : 10.4f; // a little smaller before anything is cut off
        keys.Text(keys.Fit(what.Name, room + 4, text, FontWeight.SemiBold), at.X, at.Y + 19 - (24 - icon) * 0.75f, text, ink, FontWeight.SemiBold);
    }

    /// <summary>A small arrow at the outside of a slice that has more.</summary>
    private static void FanMark(KeyCanvas keys, float angle)
    {
        keys.Canvas.Save();
        keys.Canvas.RotateDegrees(angle);
        using var path = new SKPath();
        path.MoveTo(-4.5f, -RingShape.Outer + 8.5f);
        path.LineTo(0, -RingShape.Outer + 4.5f);
        path.LineTo(4.5f, -RingShape.Outer + 8.5f);
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = InkOn(keys, keys.Face).WithAlpha(190) };
        keys.Canvas.DrawPath(path, paint);
        keys.Canvas.Restore();
    }

    private static SKColor InkOn(KeyCanvas keys, SKColor face) => keys.Preset == KeyStyle.Cartoon && Contrast.Luminance(face) > 0.2 ? KeyCanvas.Ink : Contrast.InkOn(face);

    /// <summary>Draws one piece with its shadow and edge, and returns the colour that text on it stands on.</summary>
    private static SKColor Fill(KeyCanvas keys, SKPath path, SKColor tone, bool chosen)
    {
        var canvas = keys.Canvas;
        var own = keys.Style?.ParsedBackground;
        var cartoon = keys.Preset == KeyStyle.Cartoon;
        var glass = keys.Preset == KeyStyle.Glass;
        var face = cartoon ? chosen ? KeyCanvas.Mix(tone, SKColors.White, 0.1f) : KeyCanvas.Mix(tone, SKColors.White, 0.72f)
            : glass ? KeyCanvas.Mix(own ?? new SKColor(0x0B, 0x0D, 0x18), tone, chosen ? 0.72f : 0.16f)
            : chosen ? KeyCanvas.Mix(own ?? Night, tone, 0.42f) : own ?? Night;
        using (var shadow = new SKPaint { IsAntialias = true, Color = cartoon ? KeyCanvas.Ink : SKColors.Black.WithAlpha(120) })
        using (var blur = cartoon ? null : SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5))
        {
            shadow.MaskFilter = blur;
            canvas.Save();
            canvas.Translate(cartoon ? 2.5f : 0, 3);
            canvas.DrawPath(path, shadow);
            canvas.Restore();
        }
        using (var fill = new SKPaint { IsAntialias = true, Color = glass && !chosen ? face.WithAlpha(222) : face })
        {
            if (glass)
                fill.BlendMode = SKBlendMode.Src; // no shadow under the pane
            canvas.DrawPath(path, fill);
        }
        var (width, edge) = cartoon ? (2.5f, KeyCanvas.Ink)
            : glass ? (1.2f, SKColors.White.WithAlpha((byte)(chosen ? 190 : 70)))
            : (chosen ? 1.8f : 1, chosen ? tone : KeyCanvas.Mix(face, Contrast.InkOn(face), 0.16f));
        using var line = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round, Color = edge };
        canvas.DrawPath(path, line);
        return face;
    }
}
