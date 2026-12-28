using System.Runtime.InteropServices;
using Dockhand.Core.Rendering;
using SkiaSharp;

namespace Dockhand.Core.Companion;

/// <summary>What is around Heli: his small meadow, the sky over it, and how his pixels get on a key.</summary>
internal static class HeliPainter
{
    /// <summary>
    /// How many of his pixels fit on a key. On a key of 60 or 64 pixels each one is a pixel of the deck, so they are all
    /// the same size; larger keys take whole multiples.
    /// </summary>
    public static int PixelsOn(int keySize) => keySize / Math.Max(1, keySize / 56);

    /// <summary>The meadow around him, like the one at home. The sky follows the hour.</summary>
    public static void Meadow(PixelSheet on, double hour)
    {
        var (sky, hills) = hour switch
        {
            >= 6 and < 8 => (0xFF51507Du, 0xFF6D6794u),
            >= 8 and < 17 => (0xFF4D9FBDu, 0xFF83BFC6u),
            >= 17 and < 19 => (0xFFD9703Fu, 0xFFEEA25Au),
            _ => (0xFF2C3560u, 0xFF46507Du),
        };
        var ground = on.Height - 13;
        on.Fill(0, 0, on.Width, on.Height, sky);
        for (var x = 0; x < on.Width; x++)
            on.Fill(x, ground - 7 - (int)Math.Round(8 * Math.Abs(Math.Sin(x / 13.0)) + (x % 3 == 0 ? 1 : 0)), 1, 20, hills);
        on.Fill(0, ground, on.Width, 13, 0xFF56834A);
        on.Fill(0, ground, on.Width, 3, 0xFF6FA257);
        foreach (var (x, y) in new[] { (5, 5), (14, 9), (27, 7), (44, 10), (55, 6) })
        {
            on.Fill(x, ground + y, 1, 3, 0xFF416A3D);
            on.Fill(x + 2, ground + y + 1, 1, 2, 0xFF416A3D);
        }
    }

    public static void Rain(PixelSheet on, long step)
    {
        for (var i = 0; i < on.Width / 9; i++)
            on.Fill((int)((i * 29 + step * 7) % on.Width), (int)((i * 17 + step * 13) % (on.Height - 14)), 1, 3, 0xCCBEE1FF);
    }

    /// <summary>Puts him on a sheet: his middle over <paramref name="x"/>, his feet on the row above <paramref name="y"/>.</summary>
    public static void Stand(PixelSheet on, string pose, int x, int y, string? hat = null, bool left = false)
    {
        var picture = Otter.Helpmut.Picture(pose, out var middle, hat, left);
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
