using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Dockhand.Editor;

/// <summary>
/// The editor's own title bar, in the colour of the header below it. Avalonia draws the window buttons on top and does the
/// moving, resizing and snapping. Where a system can't do that, its normal title bar stays and this one is hidden.
/// </summary>
internal static class TitleBar
{
    private const double BarHeight = 38;

    /// <summary>Puts the title bar above the content of the window.</summary>
    public static void Add(Window window, Control content)
    {
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = BarHeight;
        WindowDrawnDecorations.SetTitleBarDecorations(window, TitleBarDecorations.MinimizeButton | TitleBarDecorations.MaximizeButton | TitleBarDecorations.CloseButton);

        Control name = typeof(TitleBar).Assembly.GetManifestResourceStream("dockhand-logo.png") is { } logo
            ? new Image { Source = new Bitmap(logo), Height = 20, VerticalAlignment = VerticalAlignment.Center }
            : new TextBlock { Text = "Dockhand", FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        var bar = new Border
        {
            Name = "TitleBar",
            Height = BarHeight,
            Background = Ui.Surface,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(22, 0), IsHitTestVisible = false, Children = { name } },
        };
        bar[!Visual.IsVisibleProperty] = window[!Window.IsExtendedIntoWindowDecorationsProperty];
        DockPanel.SetDock(bar, Dock.Top);
        var inside = new DockPanel { Background = Ui.Bg, Children = { bar, content } };
        window.Content = inside;

        if (OperatingSystem.IsWindows())
        {
            // Windows treats it as its own: double click, dragging to an edge, right click for the window menu.
            WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
            return; // it also draws the edge and the shadow
        }
        // The desktop takes the mouse over as soon as moving starts, so that waits for the mouse to move. Otherwise the
        // second click of a double click would never arrive.
        PointerPressedEventArgs? pressed = null;
        bar.PointerPressed += (_, e) =>
        {
            pressed = null;
            if (!e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed)
                return;
            if (e.ClickCount == 2)
                window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else
                pressed = e;
        };
        bar.PointerMoved += (_, e) =>
        {
            if (pressed is not { } start || Point.Distance(start.GetPosition(bar), e.GetPosition(bar)) < 4)
                return;
            pressed = null;
            window.BeginMoveDrag(start);
        };
        bar.PointerReleased += (_, _) => pressed = null;
        // On Linux the shadow is part of the window, and its edge is where the mouse resizes it.
        window.TransparencyLevelHint = [WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None];
        window.Background = Brushes.Transparent;
        void Inset()
        {
            var m = window.WindowDecorationMargin;
            inside.Margin = m.Top > 0 ? new(m.Left, m.Top - BarHeight, m.Right, m.Bottom) : default;
            if (OperatingSystem.IsLinux() && window.TryGetPlatformHandle() is { HandleDescriptor: "XID" } handle)
                Shadow.Tell(handle.Handle, (int)Math.Round(Math.Max(0, m.Left - 1) * window.RenderScaling));
        }
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowDecorationMarginProperty)
                Inset();
        };
        Inset();
    }

    /// <summary>
    /// Tells the desktop how much of the window is only shadow. Otherwise a gap stays next to a window at the edge of the
    /// screen. Avalonia doesn't do this yet.
    /// </summary>
    private static class Shadow
    {
        public static void Tell(nint window, int width)
        {
            nint display;
            try { display = XOpenDisplay(0); }
            catch (DllNotFoundException) { return; }
            if (display == 0)
                return;
            const nint Cardinal = 6;
            nint[] edges = [width, width, width, width];
            XChangeProperty(display, window, XInternAtom(display, "_GTK_FRAME_EXTENTS", 0), Cardinal, 32, 0, edges, edges.Length);
            XCloseDisplay(display);
        }

        [DllImport("libX11.so.6")] private static extern nint XOpenDisplay(nint name);
        [DllImport("libX11.so.6")] private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPStr)] string name, int onlyIfExists);
        [DllImport("libX11.so.6")] private static extern int XChangeProperty(nint display, nint window, nint property, nint type, int format, int mode, nint[] data, int count);
        [DllImport("libX11.so.6")] private static extern int XCloseDisplay(nint display);
    }

    /// <summary>The colours of the buttons. Only the main window has any, so they are set for the whole app.</summary>
    public static void Style(Application app)
    {
        app.Resources["CaptionButtonHeight"] = BarHeight;
        app.Resources["CaptionButtonForeground"] = Ui.Text;
        app.Resources["CaptionButtonBackground"] = Brush.Parse("#14FFFFFF");
        app.Resources["CaptionButtonBorderBrush"] = Brush.Parse("#10FFFFFF");
    }
}
