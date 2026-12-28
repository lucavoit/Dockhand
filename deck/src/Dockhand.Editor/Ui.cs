using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.Threading;
using Dockhand.Core.Configuration;

namespace Dockhand.Editor;

/// <summary>
/// The editor's look: Dockhand amber on deep slate, or on light gray. Colours come from the brand (docs/brand);
/// everything else is the Fluent theme with a few class-based styles on top.
/// Each colour is one brush for the whole app that changes when the mode does, so an open window follows without being rebuilt.
/// </summary>
internal static class Ui
{
    private static readonly Dictionary<string, (SolidColorBrush Brush, Color Dark, Color Light)> Shades = [];
    private static Application? _app;

    public static bool Light { get; private set; }
    /// <summary>For the few pictures that can't change by themselves.</summary>
    public static event Action? ModeChanged;

    private static IBrush Shade(string dark, string light, [CallerMemberName] string name = "") => Shade(Color.Parse(dark), Color.Parse(light), name);

    private static IBrush Shade(Color dark, Color light, string name)
    {
        if (!Dispatcher.UIThread.CheckAccess()) // brushes that can change belong to the UI thread
            return new ImmutableSolidColorBrush(Light ? light : dark);
        if (!Shades.TryGetValue(name, out var shade))
            Shades[name] = shade = (new SolidColorBrush(Light ? light : dark), dark, light);
        return shade.Brush;
    }

    // Brand
    public static readonly Color AmberColor = Color.Parse("#F59E0B");
    /// <summary>Immutable, so it belongs to no thread: whoever uses this class first may be off the UI thread.</summary>
    private static ImmutableSolidColorBrush Paint(string color) => new(Color.Parse(color));

    /// <summary>Behind dark text, and on the deck. On anything else use <see cref="AmberInk"/>: amber on white can't be read.</summary>
    public static readonly IBrush Amber = new ImmutableSolidColorBrush(AmberColor);
    public static readonly IBrush AmberHover = Paint("#FBBF24");
    public static readonly IBrush AmberPressed = Paint("#D97706");
    public static readonly IBrush OnAmber = Paint("#1C1206");
    /// <summary>Text and icons in amber.</summary>
    public static IBrush AmberInk => Shade("#F59E0B", "#A34A08");
    /// <summary>Around what is chosen or open.</summary>
    public static IBrush AmberLine => Shade("#F59E0B", "#D97706");
    public static IBrush AmberSoft => Shade("#1FF59E0B", "#26F59E0B"); // for selected and hover fills

    // Surfaces, darkest first
    public static IBrush Bg => Shade("#0A0D14", "#EEF1F5");
    public static IBrush Surface => Shade("#0F131C", "#F8F9FB");
    public static IBrush Card => Shade("#151A25", "#FFFFFF");
    public static IBrush Raised => Shade("#1B2130", "#E9EDF3");
    public static IBrush RaisedHover => Shade("#232B3D", "#DDE3EC");
    public static IBrush Line => Shade("#222A3A", "#CFD6E0");
    public static IBrush LineSoft => Shade("#181E2B", "#DFE4EB");
    /// <summary>Around something that floats, or a color to choose.</summary>
    public static IBrush Edge => Shade("#3A465F", "#AEB8C7");

    // Inputs: one step lighter than cards in the dark, white with a clear line in the light.
    public static IBrush Field => Shade("#0E121B", "#FFFFFF");
    public static IBrush FieldHover => Shade("#111623", "#F8F9FB");
    public static IBrush FieldLine => Shade("#263044", "#B4BECC");
    public static IBrush FieldLineHover => Shade("#334059", "#8A96A8");
    public static IBrush FieldOff => Shade("#151A25", "#EEF1F5");
    public static IBrush Placeholder => Shade("#7C879B", "#687386");
    /// <summary>Holds a few choices next to each other.</summary>
    public static IBrush Well => Shade("#0E121B", "#E9EDF3");
    public static IBrush KeyCap => Shade("#2A3346", "#DDE3EC");
    public static IBrush Hint => Shade("#16233A", "#E3EDFB");
    public static IBrush EntryBack => Shade("#00151A25", "#1C2230");
    /// <summary>Over what can't be dropped on, or behind the wizard.</summary>
    public static IBrush Veil => Shade("#B3121722", "#D9F8F9FB");
    public static IBrush Backdrop => Shade("#D005070B", "#B3667085");

    // Device: the deck is dark on the desk, so it is dark here in both modes.
    public static readonly IBrush DeckBody = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#1C2230"), 0), new GradientStop(Color.Parse("#141925"), 1) },
    }.ToImmutable();
    public static readonly IBrush Bezel = Paint("#07090E");
    public static readonly IBrush DeckLine = Paint("#262E40");
    public static readonly IBrush DeckCap = Paint("#10141E"), DeckCapLine = Paint("#232B3B");
    public static readonly IBrush DeckKnob = Paint("#222938"), DeckKnobLine = Paint("#2A3345"), DeckNotch = Paint("#5B6579");
    public static readonly IBrush DeckText = Paint("#E7EAF0"), DeckDim = Paint("#97A1B3"), DeckMark = Paint("#2E3748"), DeckOk = Paint("#34D399");
    private static readonly IBrush DeckHover = Paint("#1B2130"), DeckPressed = Paint("#151A25");
    public static IBrush DropRow => Shade("#F2121722", "#F2F8F9FB");
    public static IBrush CaptionButton => Shade("#14FFFFFF", "#14000000");

    // Text
    public static IBrush Text => Shade("#E7EAF0", "#161B26");
    public static IBrush Dim => Shade("#97A1B3", "#4A5568");
    public static IBrush Faint => Shade("#8A94A8", "#5A6577");

    // State
    public static IBrush Ok => Shade("#34D399", "#0B7A55");
    public static IBrush OkSoft => Shade("#2234D399", "#2234D399");
    public static IBrush Error => Shade("#F87171", "#C62828");

    /// <summary>The colour of a brand or an integration. In the light it gets darker until it stands out.</summary>
    public static IBrush Tint(Color color)
    {
        var light = color;
        while (Luminance(light) > 0.3) // 3:1 on white
            light = Color.FromArgb(light.A, (byte)(light.R * 0.92), (byte)(light.G * 0.92), (byte)(light.B * 0.92));
        return Shade(color, light, color.ToString());
    }

    internal static double Luminance(Color c)
    {
        static double Part(byte v) => v / 255.0 is var x && x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
    }

    /// <summary>The name of the app as a picture, for the mode that is on.</summary>
    public static Image? Logo(double height)
    {
        static Bitmap? Load() => typeof(Ui).Assembly.GetManifestResourceStream(Light ? "dockhand-logo-light.png" : "dockhand-logo.png") is { } png ? new Bitmap(png) : null;
        if (Load() is not { } picture)
            return null;
        var image = new Image { Name = "Logo", Source = picture, Height = height };
        void Change() => image.Source = Load();
        image.AttachedToVisualTree += (_, _) => { Change(); ModeChanged += Change; };
        image.DetachedFromVisualTree += (_, _) => ModeChanged -= Change;
        return image;
    }

    /// <summary>The icon of a menu entry. Its colour is chosen for a dark key, so in the light it stands on one.</summary>
    public static Border EntryPicture(byte[] png) => new()
    {
        Width = 24, Height = 24, Padding = new Thickness(3), CornerRadius = new CornerRadius(6), Background = EntryBack, VerticalAlignment = VerticalAlignment.Center,
        Child = new Image { Source = new Bitmap(new MemoryStream(png)) },
    };

    /// <summary>Light, dark, or whatever the system says.</summary>
    public static void Use(string? mode)
    {
        if (_app is not null)
            _app.RequestedThemeVariant = mode switch { AppSettings.Light => ThemeVariant.Light, AppSettings.Dark => ThemeVariant.Dark, _ => ThemeVariant.Default };
    }

    private static void Follow(Application app)
    {
        var light = app.ActualThemeVariant != ThemeVariant.Dark;
        if (light == Light)
            return;
        Light = light;
        foreach (var (brush, d, l) in Shades.Values)
            brush.Color = light ? l : d;
        ModeChanged?.Invoke();
    }

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI, Inter, Noto Sans, DejaVu Sans");
    public static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI, Inter Display, Inter, Noto Sans");

    public static void Apply(Application app)
    {
        _app = app;
        Shades.Clear();
        Light = app.ActualThemeVariant != ThemeVariant.Dark;
        app.ActualThemeVariantChanged += (_, _) => Follow(app);
        var r = app.Resources;
        r["SystemAccentColor"] = AmberColor;
        r["SystemAccentColorLight1"] = Color.Parse("#FBBF24");
        r["SystemAccentColorLight2"] = Color.Parse("#FCD34D");
        r["SystemAccentColorLight3"] = Color.Parse("#FDE68A");
        r["SystemAccentColorDark1"] = Color.Parse("#D97706");
        r["SystemAccentColorDark2"] = Color.Parse("#B45309");
        r["SystemAccentColorDark3"] = Color.Parse("#92400E");
        r["ControlCornerRadius"] = new CornerRadius(8);
        r["OverlayCornerRadius"] = new CornerRadius(12);
        // Inputs: one step lighter than cards, amber focus line from the accent.
        r["TextControlBackground"] = Field;
        r["TextControlBackgroundPointerOver"] = FieldHover;
        r["TextControlBackgroundFocused"] = Field;
        r["TextControlBorderBrush"] = FieldLine;
        r["TextControlBorderBrushPointerOver"] = FieldLineHover;
        r["TextControlBackgroundDisabled"] = FieldOff;
        r["TextControlBorderBrushDisabled"] = Line;
        foreach (var state in new[] { "", "PointerOver", "Focused" })
            r["TextControlPlaceholderForeground" + state] = Placeholder;
        r["ComboBoxPlaceHolderForeground"] = Placeholder;
        r["ComboBoxBackground"] = Field;
        r["ComboBoxBackgroundPointerOver"] = FieldHover;
        r["ComboBoxBorderBrush"] = FieldLine;
        r["ComboBoxBorderBrushPointerOver"] = FieldLineHover;
        r["ComboBoxDropDownBackground"] = Card;
        r["ButtonBackground"] = Raised;
        r["ButtonBackgroundPointerOver"] = RaisedHover;
        r["ButtonBackgroundPressed"] = Card;
        r["ButtonBorderBrush"] = Colors.Transparent;
        r["ButtonBorderBrushPointerOver"] = Colors.Transparent;
        r["FlyoutPresenterBackground"] = Card;
        r["FlyoutBorderThemeBrush"] = FieldLine;
        // Right-click menus: the same slate as everything else.
        r["MenuFlyoutPresenterBackground"] = Raised;
        r["MenuFlyoutPresenterBorderBrush"] = FieldLine;
        r["MenuFlyoutItemBackgroundPointerOver"] = KeyCap;
        r["MenuFlyoutItemBackgroundPressed"] = RaisedHover;
        r["ContentControlThemeFontFamily"] = Font; // popups and lists are not inside a window
        r["ToolTipBackground"] = Raised;
        r["ToolTipBorderBrush"] = FieldLine;

        app.Styles.Add(new Style(x => x.OfType<Window>())
        {
            Setters = { new Setter(Avalonia.Controls.Primitives.TemplatedControl.FontFamilyProperty, Font), new Setter(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, Text) },
        });

        // The theme halves them once more, which is too faint to read.
        app.Styles.Add(new Style(x => x.OfType<TextBox>().Template().OfType<TextBlock>().Name("PART_Placeholder")) { Setters = { new Setter(Visual.OpacityProperty, 1d) } });
        // A button that is off says why.
        app.Styles.Add(new Style(x => x.OfType<Button>()) { Setters = { new Setter(ToolTip.ShowOnDisabledProperty, true) } });

        // Primary: amber fill, dark text.
        AddButton(app, "primary", Amber, AmberHover, AmberPressed, OnAmber);
        // Ghost: no fill until hovered.
        AddButton(app, "ghost", Brushes.Transparent, Raised, Card, Dim);
        // Tab: page pills in the header; "selected" makes it amber.
        AddButton(app, "tab", Brushes.Transparent, Raised, Card, Dim);
        AddButton(app, "tab.selected", AmberSoft, AmberSoft, AmberSoft, AmberInk);
        // On the deck, which stays dark.
        AddButton(app, "ondeck", Brushes.Transparent, DeckHover, DeckPressed, DeckDim);
        // Quiet: a filled button next to a primary one, or alone on a card.
        AddButton(app, "quiet", Raised, RaisedHover, Card, Text);
        // Card: a picture to choose, with a border that shows the choice.
        AddButton(app, "card", Card, Raised, Card, Text);
        app.Styles.Add(new Style(x => x.OfType<Button>().Class("card"))
        {
            Setters =
            {
                new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.BorderThicknessProperty, new Thickness(1.5)),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(12)),
            },
        });
        // Bare: only its content, such as a color.
        AddButton(app, "bare", Brushes.Transparent, Brushes.Transparent, Brushes.Transparent, Text);
    }

    private static void AddButton(Application app, string classes, IBrush bg, IBrush hover, IBrush pressed, IBrush fg)
    {
        Selector Base(Selector? x)
        {
            var s = x!.OfType<Button>();
            foreach (var c in classes.Split('.'))
                s = s.Class(c);
            return s;
        }
        Selector Part(Selector s) => s.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");

        app.Styles.Add(new Style(x => Base(x))
        {
            Setters = { new Setter(Avalonia.Controls.Button.BackgroundProperty, bg), new Setter(Avalonia.Controls.Button.ForegroundProperty, fg) },
        });
        app.Styles.Add(new Style(x => Part(Base(x).Class(":pointerover")))
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, hover),
                new Setter(ContentPresenter.ForegroundProperty, classes is "ghost" or "tab" ? Text : classes == "ondeck" ? DeckText : fg),
                new Setter(ContentPresenter.BorderBrushProperty, classes == "card" ? Edge : Brushes.Transparent),
            },
        });
        app.Styles.Add(new Style(x => Part(Base(x).Class(":pressed")))
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, pressed), new Setter(ContentPresenter.ForegroundProperty, fg) },
        });
        if (classes is "ghost" or "tab" or "ondeck") // the theme would give a quiet button a gray box while it is off
            app.Styles.Add(new Style(x => Part(Base(x).Class(":disabled")))
            {
                Setters = { new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent), new Setter(ContentPresenter.BorderBrushProperty, Brushes.Transparent) },
            });
    }

    public static Button Button(string text, string kind = "ghost", string? tip = null)
    {
        var b = new Button { Content = text, Padding = new Thickness(12, 6), FontSize = 13, FontWeight = FontWeight.Medium };
        b.Classes.Add(kind);
        if (tip is not null)
            ToolTip.SetTip(b, tip);
        return b;
    }

    /// <summary>Small caps section label.</summary>
    public static TextBlock Label(string text) => new()
    {
        Text = text.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Faint, LetterSpacing = 0.8,
    };

    /// <summary>A link-like button for a small step inside a form.</summary>
    public static Button Link(string text, string name, string? tip = null)
    {
        var b = Button(text, "ghost", tip);
        b.Name = name;
        b.Foreground = AmberInk;
        b.Padding = new Thickness(8, 5);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }

    /// <summary>A rounded card that groups inspector fields.</summary>
    public static Border CardOf(Control content) => new()
    {
        Background = Card,
        BorderBrush = LineSoft,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(16, 14, 16, 16),
        Child = content,
    };
}
