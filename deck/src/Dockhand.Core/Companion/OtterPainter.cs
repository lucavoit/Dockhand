using System.Runtime.InteropServices;
using Dockhand.Core.Rendering;
using SkiaSharp;

namespace Dockhand.Core.Companion;

/// <summary>What is around Dockmar: his pier, the sky over it, and how his pixels get on a key.</summary>
internal static class OtterPainter
{
    /// <summary>
    /// How many of his pixels fit on a key. On a key of 60 or 64 pixels each one is a pixel of the deck, so they are all
    /// the same size; larger keys take whole multiples.
    /// </summary>
    public static int PixelsOn(int keySize) => keySize / Math.Max(1, keySize / 56);

    public const int Afar = 7;

    /// <summary>True while the sky is dark enough for his lantern.</summary>
    public static bool IsEvening(double hour) => hour is < 7 or >= 17;

    /// <summary>The pier he works on, with the sea and the far shore behind it. The sky follows the hour. From <paramref name="afar"/> there is
    /// room for two small otters, whose feet are <see cref="Afar"/> rows above the edge.</summary>
    public static void Harbor(PixelSheet on, double hour, bool afar = false)
    {
        var (sky, shore, sea, glint) = hour switch
        {
            >= 6 and < 8 => (0xFF51507Du, 0xFF6D6794u, 0xFF3B4C7Au, 0xFF8E93C4u),
            >= 8 and < 17 => (0xFF6DBADBu, 0xFF8FC3D6u, 0xFF3C95C2u, 0xFFA9DCECu),
            >= 17 and < 19 => (0xFF9A4F62u, 0xFF6A3E62u, 0xFF3A3A6Eu, 0xFFE59A6Au),
            _ => (0xFF2C3560u, 0xFF3B4573u, 0xFF1F2A52u, 0xFF6A7BB5u),
        };
        var (pier, sheer) = afar ? (on.Height - 13, on.Height - 26) : (on.Height - 5, on.Height - 20);
        on.Fill(0, 0, on.Width, on.Height, sky);
        for (var x = 0; x < on.Width; x++)
            on.Fill(x, sheer - 4 - (int)Math.Round(6 * Math.Abs(Math.Sin(x / 11.0 + 1))), 1, 14, shore);
        on.Fill(0, sheer, on.Width, 20, sea);
        foreach (var (x, y) in new[] { (3, 4), (50, 6), (8, 9), (44, 11) })
            on.Fill(x, sheer + y, 5, 1, glint);
        if (hour is < 6 or >= 19)
        {
            foreach (var (x, y) in new[] { (5, 6), (48, 4), (54, 14) })
                on.Dot(x, y, 0xFFFFFFFF);
        }
        on.Fill(0, pier, on.Width, on.Height - pier, 0xFF7C5234);
        on.Fill(0, pier, on.Width, 1, 0xFF9A6A43);
        if (afar)
        {
            on.Fill(0, pier + 4, on.Width, 1, 0xFF5B3B27);
            on.Fill(0, pier + 9, on.Width, 1, 0xFF5B3B27);
            return;
        }
        for (var x = 6; x < on.Width; x += 11)
            on.Fill(x, pier + 1, 1, 4, 0xFF5B3B27);
    }

    public static void Rain(PixelSheet on, long step)
    {
        for (var i = 0; i < on.Width / 9; i++)
            on.Fill((int)((i * 29 + step * 7) % on.Width), (int)((i * 17 + step * 13) % (on.Height - 14)), 1, 3, 0xCCBEE1FF);
    }

    /// <summary>Puts an otter on a sheet: its middle over <paramref name="x"/>, its feet on the row above <paramref name="y"/>.</summary>
    public static void Stand(PixelSheet on, Otter who, string pose, int x, int y, string? hat = null, bool left = false)
    {
        var picture = who.Picture(pose, out var middle, hat, left);
        on.Stamp(picture, x - middle, y - picture.Height);
    }

    /// <summary>Draws a sheet over the whole key.</summary>
    public static void Draw(SKCanvas canvas, PixelSheet sheet)
    {
        var info = new SKImageInfo(sheet.Width, sheet.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var small = SKImage.FromPixelCopy(info, MemoryMarshal.AsBytes(sheet.Pixels.AsSpan()));
        var whole = new SKRect(0, 0, KeyCanvas.Size, KeyCanvas.Size);
        var matrix = canvas.TotalMatrix; // a deck may want its pictures turned or mirrored
        var each = MathF.Sqrt(matrix.ScaleX * matrix.ScaleX + matrix.SkewY * matrix.SkewY) * KeyCanvas.Size / sheet.Width;
        if (Math.Abs(each - Math.Round(each)) < 0.01) // on the deck: each of his pixels is one of the key's, or a whole number of them
        {
            canvas.DrawImage(small, whole, new SKSamplingOptions(SKFilterMode.Nearest));
            return;
        }
        const int times = 4; // enlarged first, so that no size of picture makes some of his pixels wider than others
        using var large = SKSurface.Create(new SKImageInfo(sheet.Width * times, sheet.Height * times));
        large.Canvas.DrawImage(small, new SKRect(0, 0, sheet.Width * times, sheet.Height * times), new SKSamplingOptions(SKFilterMode.Nearest));
        using var image = large.Snapshot();
        canvas.DrawImage(image, whole, new SKSamplingOptions(SKFilterMode.Linear));
    }
}
