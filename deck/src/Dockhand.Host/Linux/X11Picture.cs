using Dockhand.Core.Popups;
using SkiaSharp;

namespace Dockhand.Host.Linux;

/// <summary>A picture over the screen, transparent where nothing is drawn. Used on the screen's thread.</summary>
internal sealed class X11Picture(X11Screen screen, string name, nint events = 0, Action<X11.Event>? handler = null)
{
    private nint _pixmap, _gc;
    private SKBitmap? _bitmap;
    private (int X, int Y) _at;

    public nint Window { get; private set; }
    public bool IsShown { get; private set; }

    /// <summary>Paints it with its top left corner at the point <paramref name="place"/> gives for its size.</summary>
    public void Draw(SKSize size, float scale, float opacity, Func<int, int, (int X, int Y)> place, Action<SKCanvas, float> paint)
    {
        var display = screen.Display;
        if (Window == 0)
        {
            Window = screen.CreateWindow(name, events, handler);
            if (handler is null)
                screen.LetClicksThrough(Window);
        }
        var width = Math.Max(1, (int)MathF.Ceiling(size.Width * scale));
        var height = Math.Max(1, (int)MathF.Ceiling(size.Height * scale));
        var resized = _bitmap?.Width != width || _bitmap.Height != height;
        if (resized)
        {
            _bitmap?.Dispose();
            _bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (_pixmap != 0)
                X11.XFreePixmap(display, _pixmap);
            _pixmap = X11.XCreatePixmap(display, Window, (uint)width, (uint)height, 32);
            if (_gc == 0)
                _gc = X11.XCreateGC(display, _pixmap, 0, 0);
        }
        using (var canvas = new SKCanvas(_bitmap!))
        using (var fade = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * Math.Clamp(opacity, 0, 1))) })
        {
            canvas.Clear(SKColors.Transparent);
            canvas.SaveLayer(fade);
            paint(canvas, scale);
            canvas.Restore();
        }
        var image = X11.XCreateImage(display, screen.Visual.Visual, 32, 2, 0, _bitmap!.GetPixels(), (uint)width, (uint)height, 32, width * 4);
        X11.XPutImage(display, _pixmap, _gc, image, 0, 0, 0, 0, (uint)width, (uint)height);
        X11.XFree(image); // only its description; the pixels are the bitmap's
        // As the background the picture is there from the first moment, without waiting to be asked for it.
        X11.XSetWindowBackgroundPixmap(display, Window, _pixmap);
        var at = place(width, height);
        if (resized || at != _at)
            X11.XMoveResizeWindow(display, Window, at.X, at.Y, (uint)width, (uint)height);
        _at = at;
        X11.XClearWindow(display, Window);
        if (!IsShown)
            X11.XMapRaised(display, Window);
        X11.XSync(display, 0);
        IsShown = true;
    }

    public void Hide()
    {
        if (!IsShown)
            return;
        IsShown = false;
        X11.XUnmapWindow(screen.Display, Window);
        X11.XFlush(screen.Display);
    }
}

/// <summary>Shows the newest picture and skips older ones, so a slow screen never falls behind.</summary>
internal sealed class X11Overlay(X11Screen screen, LinuxFront front, string name)
{
    private readonly X11Picture _window = new(screen, name);
    private IOverlayPicture? _next;
    private int _queued;
    private WorkArea _area;

    /// <summary>For tests.</summary>
    internal X11Picture Window => _window;

    public void Show(IOverlayPicture? picture)
    {
        Volatile.Write(ref _next, picture);
        if (Interlocked.Exchange(ref _queued, 1) == 0)
            screen.Post(Update);
    }

    private void Update()
    {
        Volatile.Write(ref _queued, 0);
        Thread.MemoryBarrier();
        if (Volatile.Read(ref _next) is not { } picture)
        {
            _window.Hide();
            return;
        }
        if (picture.Place is null && !_window.IsShown)
            _area = front.WorkArea(screen);
        _window.Draw(picture.Size, picture.Place?.Scale ?? _area.Scale, picture.Opacity,
            (w, h) => picture.Place is { } middle ? (middle.X - w / 2, middle.Y - h / 2) : ((_area.Left + _area.Right - w) / 2, _area.Bottom - h), picture.Paint);
    }
}
