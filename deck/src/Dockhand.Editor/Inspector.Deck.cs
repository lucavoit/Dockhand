using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using KeyCanvas = Dockhand.Core.Rendering.KeyCanvas;
using KeyStyle = Dockhand.Core.Rendering.KeyStyle;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>What the inspector shows under Deck: a short first screen, and one screen per subject.</summary>
internal sealed partial class Inspector
{
    private void BuildDeckStyle()
    {
        switch (_session.ThemeScreen)
        {
            case DeckScreen.Themes:
                DeckHead(T("Themes", "Designs"));
                BuildThemes();
                break;
            case DeckScreen.EditTheme when _session.Theme.Scene is not null:
                BuildHoliday();
                break;
            case DeckScreen.EditTheme:
                BuildTheme();
                break;
            case DeckScreen.AddTheme:
                DeckHead(T("Add a theme", "Design hinzufügen"));
                BuildAddTheme();
                break;
            case DeckScreen.Dates:
                DeckHead(T("Switch on by date", "Nach Datum einschalten"));
                BuildDates();
                break;
            case DeckScreen.DayNight:
                DeckHead(T("Day and night", "Tag und Nacht"));
                BuildDayNight();
                break;
            case DeckScreen.Live:
                DeckHead(T("Live states and album colors", "Live-Zustände und Albumfarben"));
                BuildLiveScreen();
                break;
            case DeckScreen.Motion:
                DeckHead(T("Animations", "Animationen"));
                BuildMotionScreen();
                break;
            case DeckScreen.Sizes:
                DeckHead(T("Text and icon size", "Text- und Symbolgröße"));
                BuildSizes();
                break;
            case DeckScreen.Presses:
                DeckHead(T("Double and long press", "Doppelt und lang drücken"));
                BuildPressTiming();
                break;
            default:
                BuildDeckMain();
                break;
        }
    }

    // ---- parts ----

    /// <summary>A screen's title with the way back. Returns the title, for one that can change.</summary>
    private TextBlock DeckHead(string title)
    {
        var back = Ui.Button("", "ghost", T("Back", "Zurück"));
        back.Name = "DeckBack";
        back.Content = IconView("chevron-left", 18);
        back.Padding = new Thickness(6);
        back.Margin = new Thickness(-8, 0, 4, 0);
        Avalonia.Automation.AutomationProperties.SetName(back, T("Back", "Zurück"));
        back.Click += (_, _) => _session.CloseScreen();
        var text = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(text, 1);
        _panel.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(2, 0, 0, 0), Children = { back, text } });
        return text;
    }

    private static TextBlock Strong(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 13.5, Foreground = Ui.Text, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>A button with an icon in front, for the few steps that matter on a screen.</summary>
    private static Button Step(string name, string icon, string text, bool main = false)
    {
        var button = Ui.Button("", main ? "primary" : "quiet");
        button.Name = name;
        button.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7,
            Children = { IconView(icon, 15, main ? Ui.OnAmber : null)!, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } },
        };
        Avalonia.Automation.AutomationProperties.SetName(button, text);
        return button;
    }

    /// <summary>A few choices side by side.</summary>
    private static Border Choice(string name, IReadOnlyList<(string Value, string Text)> choices, string current, Action<string> pick)
    {
        var grid = new UniformGrid { Rows = 1 };
        foreach (var (value, text) in choices)
        {
            var button = Ui.Button(text, "tab");
            button.Padding = new Thickness(2, 6);
            button.Name = $"{name}_{value}";
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Classes.Set("selected", value == current);
            button.Click += (_, _) =>
            {
                foreach (var other in grid.Children.OfType<Button>())
                    other.Classes.Set("selected", ReferenceEquals(other, button));
                pick(value);
            };
            grid.Children.Add(button);
        }
        return new Border { Background = Ui.Well, CornerRadius = new CornerRadius(10), Padding = new Thickness(3), Child = grid };
    }

    private void Slide(StackPanel card, string label, string name, int min, int max, int value, Action<int> set, int step = 1)
    {
        var percent = new TextBlock { Text = $"{value} %", Foreground = Ui.Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right };
        var slider = new Slider { Name = name, Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = step > 1, Margin = new Thickness(0, -6) };
        slider.ValueChanged += (_, e) =>
        {
            var now = (int)Math.Round(e.NewValue / step) * step;
            percent.Text = $"{now} %";
            if (!_building && now != value)
                set(value = now);
        };
        card.Children.Add(new Panel { Children = { new TextBlock { Text = label, FontWeight = FontWeight.Medium, FontSize = 13 }, percent } });
        card.Children.Add(slider);
    }

    /// <summary>The page's keys in a theme. Drawn after the panel is there, so that a long list doesn't hold it up.</summary>
    private Image ThemeImage(DeckTheme theme, bool night)
    {
        var image = new Image { Stretch = Stretch.Uniform };
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(image) is not null) // else another screen is open by now
                image.Source = new Bitmap(new MemoryStream(_session.ThemePicture(theme, night)));
        }, DispatcherPriority.Background);
        return image;
    }

    /// <summary>Leads to another screen, and says how things stand there.</summary>
    private Button ScreenRow(DeckScreen screen, string title, string says)
    {
        var row = Ui.Button("", "ghost");
        row.Name = "Open" + screen;
        row.HorizontalAlignment = HorizontalAlignment.Stretch;
        row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        row.Padding = new Thickness(8, 9);
        var arrow = IconView("chevron-right", 16)!;
        Grid.SetColumn(arrow, 1);
        row.Content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { new StackPanel { Spacing = 2, Children = { Strong(title), Note(says) } }, arrow },
        };
        Avalonia.Automation.AutomationProperties.SetName(row, title);
        row.Click += (_, _) => _session.OpenScreen(screen);
        return row;
    }

    // ---- the first screen ----

    private void BuildDeckMain()
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(2, 0, -6, 0) };
        head.Children.Add(new TextBlock { Text = T("Deck", "Deck"), FontSize = 22, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont, VerticalAlignment = VerticalAlignment.Center });
        var close = Ui.Button(T("Close", "Schließen"), "ghost", T("Back to the selected key", "Zurück zur gewählten Taste"));
        close.Name = "CloseDeck";
        close.Click += (_, _) => _session.CloseDeckStyle();
        Grid.SetColumn(close, 1);
        head.Children.Add(close);
        _panel.Children.Add(head);

        var profile = _session.Document.Profile;
        var theme = Section(null);
        theme.Children.Add(new Border { Height = 196, Child = ThemeImage(_session.Theme, _session.Night) });
        var name = new StackPanel { Spacing = 2 };
        name.Children.Add(new TextBlock { Name = "ThemeName", Text = _session.ThemeTitle, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Ui.Text });
        if (_session.HolidayOn is { } holiday)
            name.Children.Add(Note(T($"{Of(holiday)} is on until {DayName(_session.HolidayUntil!.Value)}. Then {Themes.Title(_session.OwnThemeName)} comes back.", $"{Of(holiday)} ist bis {DayName(_session.HolidayUntil!.Value)} an. Danach kommt {Themes.Title(_session.OwnThemeName)} zurück.")));
        var own = _session.DeckPages.Where(p => _session.ThemeOf(p) is not null).Select(p => T($"{p} uses {Themes.Title(_session.ThemeOf(p)!)}", $"{p} verwendet {Themes.Title(_session.ThemeOf(p)!)}")).ToList();
        if (own.Count > 0)
            name.Children.Add(Note(string.Join(", ", own)));
        theme.Children.Add(name);
        var change = Step("ChangeTheme", "palette", T("Change theme", "Design wechseln"), main: true);
        change.Click += (_, _) => _session.OpenScreen(DeckScreen.Themes);
        var edit = Step("EditTheme", "sliders-horizontal", T("Edit", "Bearbeiten"));
        edit.Click += (_, _) => _session.OpenScreen(DeckScreen.EditTheme);
        theme.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { change, edit } });

        var visuals = _session.Visuals;
        var (turn, motion, album) = (visuals.Theme ?? new ThemeSettings(), visuals.Motion ?? new MotionSettings(), visuals.Album ?? new AlbumSettings());
        var rows = new StackPanel { Margin = new Thickness(-8, -6) };
        void Row(DeckScreen screen, string title, string says) => rows.Children.Add(ScreenRow(screen, title, says));
        Row(DeckScreen.DayNight, T("Day and night", "Tag und Nacht"), turn.Switch switch
        {
            ThemeSettings.ByTime => T($"Night from {turn.NightFrom}, day from {turn.DayFrom}", $"Nacht ab {turn.NightFrom}, Tag ab {turn.DayFrom}"),
            ThemeSettings.ByWindows => T("With Windows' light and dark mode", "Mit dem Hell- und Dunkelmodus von Windows"),
            ThemeSettings.AlwaysDay => T("Always the day colors", "Immer die Tagfarben"),
            _ => T("Always the night colors", "Immer die Nachtfarben"),
        });
        Row(DeckScreen.Live, T("Live states and album colors", "Live-Zustände und Albumfarben"), T($"Live states {(visuals.LiveStates ? "on" : "off")}, album colors {(album.Keys == AlbumSettings.None ? "off" : "on")}", $"Live-Zustände {(visuals.LiveStates ? "ein" : "aus")}, Albumfarben {(album.Keys == AlbumSettings.None ? "aus" : "ein")}"));
        Row(DeckScreen.Motion, T("Animations", "Animationen"), T($"Key press: {MotionName("press", motion.Press)}, page change: {MotionName("page", motion.Page)}", $"Tastendruck: {MotionName("press", motion.Press)}, Seitenwechsel: {MotionName("page", motion.Page)}"));
        Row(DeckScreen.Sizes, T("Text and icon size", "Text- und Symbolgröße"), T($"Text {profile.Style?.TextSize ?? 100} %, icons {profile.Style?.IconSize ?? 100} %", $"Text {profile.Style?.TextSize ?? 100} %, Symbole {profile.Style?.IconSize ?? 100} %"));
        Row(DeckScreen.Presses, T("Double and long press", "Doppelt und lang drücken"), T($"Second press within {Seconds(_session.Presses.DoubleWindow)}, hold for {Seconds(_session.Presses.LongHold)}", $"Zweiter Druck innerhalb von {Seconds(_session.Presses.DoubleWindow)}, halten für {Seconds(_session.Presses.LongHold)}"));
        Section(null).Children.Add(rows);

        if (_session.OwnLooks is > 0 and var count)
        {
            var reset = Ui.Link(T("Reset", "Zurücksetzen"), "ResetLooks", T("Lets them follow the theme. Undo brings their looks back.", "Lässt sie dem Design folgen. Rückgängig holt ihr Aussehen zurück."));
            reset.Click += (_, _) => _session.ResetLooks();
            Grid.SetColumn(reset, 1);
            var text = new TextBlock { Text = count == 1 ? T("1 key has its own look", "1 Taste hat ein eigenes Aussehen") : T($"{count} keys have their own look", $"{count} Tasten haben ein eigenes Aussehen"), FontSize = 13, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center };
            Section(null).Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, -4, -8, -6), Children = { text, reset } });
        }

        if (!turn.TakesTurns)
            Slide(Section(null), T("Brightness", "Helligkeit"), "Brightness", 5, 100, profile.Brightness, _session.SetBrightness);

        var toggle = new ToggleSwitch { Name = "TryKeys", IsChecked = _session.TryKeys, IsEnabled = _session.Live, OnContent = T("On: a click presses the key, also twice or held", "Ein: Ein Klick drückt die Taste, auch doppelt oder gehalten"), OffContent = T("Off: a click selects the key", "Aus: Ein Klick wählt die Taste aus") };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
                _session.TryKeys = toggle.IsChecked == true;
        };
        Section(null).Children.Add(Field(T("Try the keys", "Tasten ausprobieren"), toggle, _session.Live ? null : T("Start Dockhand to try them.", "Starte Dockhand, um sie auszuprobieren.")));
    }

    private void BuildDayNight()
    {
        var turn = _session.Visuals.Theme ?? new ThemeSettings();
        void Set(Action<ThemeSettings> change) => _session.SetVisuals(v => change(v.Theme ??= new ThemeSettings()));
        var card = Section(null);
        card.Children.Add(Strong(T("Colors to show", "Welche Farben zeigen")));
        card.Children.Add(Choice(T("Switch", "Umschalten"), [(ThemeSettings.AlwaysNight, T("Night", "Nacht")), (ThemeSettings.AlwaysDay, T("Day", "Tag")), (ThemeSettings.ByTime, T("By time", "Nach Zeit")), (ThemeSettings.ByWindows, T("Windows", "Windows"))], turn.Switch, v =>
        {
            Set(t => t.Switch = v);
            Dispatcher.UIThread.Post(Reload);
        }));
        if (turn.Switch == ThemeSettings.ByTime)
            AddForm(card, turn, v => Set(t => (t.DayFrom, t.NightFrom) = (v.DayFrom, v.NightFrom)), f => f.Key is "dayFrom" or "nightFrom");
        else
            card.Children.Add(Note(turn.Switch == ThemeSettings.ByWindows ? T("Follows the light or dark mode set in Windows.", "Folgt dem hellen oder dunklen Modus von Windows.") : T($"The deck shows the {(turn.Switch == ThemeSettings.AlwaysDay ? "day" : "night")} colors all day.", $"Das Deck zeigt den ganzen Tag die {(turn.Switch == ThemeSettings.AlwaysDay ? "Tagfarben" : "Nachtfarben")}.")));
        if (!turn.TakesTurns)
            return;
        if (_session.Theme.Night is null)
            card.Children.Add(Note(T($"{_session.ThemeTitle} has the same colors day and night. You can change that in the theme, under More.", $"{_session.ThemeTitle} hat bei Tag und Nacht dieselben Farben. Das kannst du im Design unter „Mehr“ ändern.")));
        var light = Section(null);
        Slide(light, T("Brightness by day", "Helligkeit bei Tag"), "DayBrightness", 5, 100, turn.DayBrightness, v => Set(t => t.DayBrightness = v));
        Slide(light, T("Brightness at night", "Helligkeit bei Nacht"), "NightBrightness", 5, 100, turn.NightBrightness, v => Set(t => t.NightBrightness = v));
        light.Children.Add(Note(T("A brightness knob still works until the next change.", "Ein Helligkeitsregler wirkt weiterhin, bis zum nächsten Wechsel.")));
    }

    private void BuildSizes()
    {
        var style = _session.Document.Profile.Style;
        var (text, icons) = (style?.TextSize ?? 100, style?.IconSize ?? 100);
        var card = Section(null);
        Slide(card, T("Text size", "Textgröße"), "TextSize", 50, 200, text, v => _session.SetSizes(text = v, icons), step: 5);
        Slide(card, T("Icon size", "Symbolgröße"), "IconSize", 50, 200, icons, v => _session.SetSizes(text, icons = v), step: 5);
        card.Children.Add(Note(T("An icon stops growing before it touches the label.", "Ein Symbol wächst nicht weiter, bevor es die Beschriftung berührt.")));
    }

    // ---- choosing ----

    /// <summary>A theme as a card: the page's own keys, and its name.</summary>
    private Button ThemeCard(string id, string name, DeckTheme theme, bool selected, Action pick)
    {
        var label = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { new TextBlock { Text = Themes.Title(name), FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis } } };
        if (selected)
        {
            var mark = IconView("check", 14, Ui.AmberInk)!;
            Grid.SetColumn(mark, 1);
            label.Children.Add(mark);
        }
        var card = CardButton(id, Themes.Title(name), new StackPanel { Spacing = 8, Children = { new Border { Height = 92, Child = ThemeImage(theme, _session.Night) }, label } });
        card.BorderBrush = selected ? Ui.AmberLine : Ui.LineSoft;
        card.Click += (_, _) => pick();
        return card;
    }

    private static Button CardButton(string id, string name, Avalonia.Controls.Control content)
    {
        var card = Ui.Button("", "card");
        card.Name = id;
        card.Content = content;
        Avalonia.Automation.AutomationProperties.SetName(card, name);
        return card;
    }

    private void BuildThemes()
    {
        var pages = _session.DeckPages;
        var whole = T("Whole deck", "Ganzes Deck");
        if (pages.Count > 1)
        {
            var choices = pages.Select(p => T($"Only page {p}", $"Nur Seite {p}")).Prepend(whole).ToList();
            var where = new ComboBox { Name = "ThemeFor", ItemsSource = choices, SelectedIndex = _session.ThemePage is { } page ? pages.ToList().IndexOf(page) + 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            where.SelectionChanged += (_, _) =>
            {
                if (_building || where.SelectedIndex < 0)
                    return;
                var chosen = where.SelectedIndex == 0 ? null : pages[where.SelectedIndex - 1];
                Dispatcher.UIThread.Post(() => _session.SetThemePage(chosen));
            };
            Grid.SetColumn(where, 1);
            _panel.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, Children = { new TextBlock { Text = T("Use on", "Gilt für"), Foreground = Ui.Dim, FontSize = 13, VerticalAlignment = VerticalAlignment.Center }, where } });
        }
        var follows = _session.ThemePage is { } one && _session.ThemeOf(one) is null;
        if (_session.ThemePage is not null && !follows)
        {
            var same = Step("SameAsDeck", "rotate-ccw", T("Same as the rest of the deck", "Wie der Rest des Decks"));
            same.HorizontalAlignment = HorizontalAlignment.Left;
            same.Click += (_, _) => _session.UseTheme(null);
            _panel.Children.Add(same);
        }
        var cards = new UniformGrid { Columns = 2, ColumnSpacing = 10, RowSpacing = 10 };
        foreach (var (name, theme) in Themes.All(_session.Document.Profile).Where(t => t.Theme.Scene is null))
            cards.Children.Add(ThemeCard("Theme_" + name, name, theme, Themes.Same(name, _session.ThemeName), () => _session.UseTheme(name)));
        var add = CardButton("AddTheme", T("Add a theme", "Design hinzufügen"), new StackPanel
        {
            Spacing = 8, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children = { IconView("plus", 20)!, new TextBlock { Text = T("Add a theme", "Design hinzufügen"), FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Ui.Dim } },
        });
        add.VerticalAlignment = VerticalAlignment.Stretch;
        add.MinHeight = 134;
        add.BorderBrush = Ui.Line;
        add.Background = Brushes.Transparent;
        add.Click += (_, _) => _session.OpenScreen(DeckScreen.AddTheme);
        cards.Children.Add(add);
        _panel.Children.Add(cards);
        BuildHolidayCards();
        var edit = Step("EditTheme", "sliders-horizontal", T($"Edit {_session.ThemeTitle}", $"{_session.ThemeTitle} bearbeiten"));
        edit.HorizontalAlignment = HorizontalAlignment.Stretch;
        edit.HorizontalContentAlignment = HorizontalAlignment.Center;
        edit.Click += (_, _) => _session.OpenScreen(DeckScreen.EditTheme);
        _panel.Children.Add(edit);
    }

    // ---- editing ----

    private void BuildTheme()
    {
        var title = DeckHead(_session.ThemeTitle);
        var night = _session.PreviewNight == true && _session.Theme.Night is not null;
        ThemeColors Now() => _session.Theme.ColorsAt(night);
        void SetColors(Func<ThemeColors, ThemeColors> change) => _session.EditTheme(t => night && t.Night is { } own ? t with { Night = change(own) } : t with { Day = change(t.Day) });

        var colors = Section(null);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Strong(T("Colors", "Farben")) } };
        if (_session.Theme.Night is not null)
        {
            var when = Choice(T("Colors", "Farben"), [("day", T("Day", "Tag")), ("night", T("Night", "Nacht"))], night ? "night" : "day", v => Dispatcher.UIThread.Post(() => _session.ShowNight(v == "night")));
            when.Width = 168;
            Grid.SetColumn(when, 1);
            head.Children.Add(when);
        }
        colors.Children.Add(head);
        var grid = new UniformGrid { Columns = 3, ColumnSpacing = 10, RowSpacing = 12 };
        foreach (var role in ThemeColors.Roles)
        {
            var fill = new Border { Height = 46, CornerRadius = new CornerRadius(9), BorderBrush = Ui.Edge, BorderThickness = new Thickness(1.5) };
            string Shown() => role.Get(Now()) ?? role.Usual;
            var swatch = Ui.Button("", "bare");
            swatch.Name = "Color_" + role.Name.Replace(" ", "");
            swatch.Padding = new Thickness(0);
            swatch.HorizontalAlignment = swatch.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            swatch.Content = new StackPanel { Spacing = 5, Children = { fill, new TextBlock { Text = Of(role.Name), FontSize = 12, Foreground = Ui.Dim, HorizontalAlignment = HorizontalAlignment.Center } } };
            Avalonia.Automation.AutomationProperties.SetName(swatch, Of(role.Name));
            swatch.Click += (_, _) =>
            {
                var picker = new ColorPicker(Shown(), Of(role.Name), T);
                picker.Picked += hex => SetColors(c => role.Set(c, hex));
                FlyoutBase.SetAttachedFlyout(swatch, new Flyout { Content = picker, Placement = PlacementMode.BottomEdgeAlignedLeft });
                FlyoutBase.ShowAttachedFlyout(swatch);
            };
            _heads.Add(() => fill.Background = Brush.Parse(Shown()));
            grid.Children.Add(swatch);
        }
        colors.Children.Add(grid);
        var fix = Ui.Link(T("Fix it", "Beheben"), "FixText");
        fix.Click += (_, _) => SetColors(c => c.WithReadableText());
        Grid.SetColumn(fix, 1);
        var hard = new Grid { Name = "HardToRead", ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, -4, -8, -6), Children = { new TextBlock { Text = T("The text is hard to read.", "Der Text ist schwer zu lesen."), FontSize = 13, Foreground = Ui.Error, VerticalAlignment = VerticalAlignment.Center }, fix } };
        colors.Children.Add(hard);

        var font = Section(null);
        font.Children.Add(Strong(T("Font", "Schrift")));
        AddFonts(font, T("Usual font of the look", "Übliche Schrift des Stils"), _session.Theme.Font, chosen => _session.EditTheme(t => t with { Font = chosen }));

        var look = Section(null);
        look.Children.Add(Strong(T("Look", "Stil")));
        look.Children.Add(Choice(T("Look", "Stil"), [(KeyStyle.Modern, T("Modern", "Modern")), (KeyStyle.Glass, T("Glass", "Glas")), (KeyStyle.Cartoon, T("Cartoon", "Cartoon"))], _session.Theme.Look ?? KeyStyle.Modern,
            v => _session.EditTheme(t => t with { Look = v, NightLook = null })));

        var more = Folded("theme", T("More", "Mehr"));
        var name = new TextBox { Name = "ThemeRename", Text = _session.ThemeName, MaxLength = Themes.MaxName };
        var taken = new TextBlock { Text = T("Another theme has this name.", "Ein anderes Design hat diesen Namen."), Foreground = MainWindow.Warn, FontSize = 12, IsVisible = false };
        name.TextChanged += (_, _) =>
        {
            if (!_building)
                taken.IsVisible = !_session.RenameTheme(name.Text ?? "") && !string.IsNullOrWhiteSpace(name.Text);
        };
        var rename = (StackPanel)Field(T("Name", "Name"), name, null);
        rename.Children.Add(taken);
        more.Children.Add(rename);
        more.Children.Add(Field(T("Icon colors", "Symbolfarben"), Choice(T("Icons", "Symbole"), [(DeckTheme.One, T("One", "Eine")), (DeckTheme.Two, T("Two", "Zwei")), (DeckTheme.Varied, T("Varied", "Bunt"))], _session.Theme.Icons ?? DeckTheme.Varied,
            v => _session.EditTheme(t => t with { Icons = v == DeckTheme.Varied ? null : v })), T("One: Accent. Two: both accents in turn. Varied: by what the key does.", "Eine: die Akzentfarbe. Zwei: beide Akzentfarben abwechselnd. Bunt: je nachdem, was die Taste tut.")));
        var two = new ToggleSwitch { Name = "OwnNight", IsChecked = _session.Theme.Night is not null, OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
        two.IsCheckedChanged += (_, _) =>
        {
            if (_building)
                return;
            var on = two.IsChecked == true;
            _session.EditTheme(t => t with { Night = on ? t.Day.ForNight() : null, NightLook = null });
            Dispatcher.UIThread.Post(() =>
            {
                _session.ShowNight(on);
                Reload();
            });
        };
        more.Children.Add(Field(T("Different colors at night", "Andere Farben bei Nacht"), two, null));
        var share = Step("ShareTheme", "download", T("Share", "Teilen"));
        ToolTip.SetTip(share, T("Saves a file with the colors, font and look, and nothing else", "Speichert eine Datei mit Farben, Schrift und Stil, sonst nichts"));
        share.Click += async (_, _) => await ShareAsync();
        var delete = Step("DeleteTheme", "trash-2", T("Delete", "Löschen"));
        delete.Click += (_, _) => _session.DeleteTheme();
        more.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { share, delete } });

        _heads.Add(() =>
        {
            title.Text = _session.ThemeTitle;
            hard.IsVisible = !Now().Reads;
            rename.IsVisible = delete.IsVisible = !Themes.IsBuiltIn(_session.ThemeName);
            if (!name.IsFocused && name.Text != _session.ThemeName)
                name.Text = _session.ThemeName;
        });
        foreach (var refresh in _heads)
            refresh();
    }

    /// <summary>A list of the installed fonts, each in itself.</summary>
    private void AddFonts(StackPanel card, string usual, string? current, Action<string?> pick)
    {
        var fonts = KeyCanvas.InstalledFonts().Prepend(usual).ToList();
        var missing = current is not null && !fonts.Contains(current, StringComparer.OrdinalIgnoreCase);
        if (missing)
            fonts.Insert(1, current!);
        var list = new ComboBox
        {
            Name = "ThemeFont", ItemsSource = fonts, HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedItem = current is not null ? fonts.First(f => f.Equals(current, StringComparison.OrdinalIgnoreCase)) : usual,
            ItemTemplate = new FuncDataTemplate<string>((name, _) => new TextBlock { Text = name, FontFamily = name is null || name == usual ? FontFamily.Default : new FontFamily(name) }),
        };
        list.SelectionChanged += (_, _) =>
        {
            if (!_building && list.SelectedItem is string chosen)
                pick(chosen == usual ? null : chosen);
        };
        card.Children.Add(list);
        if (missing)
            card.Children.Add(Note(T($"{current} isn't installed on this PC, so the keys show the usual font.", $"{current} ist auf diesem PC nicht installiert, deshalb zeigen die Tasten die übliche Schrift.")));
    }

    private async Task ShareAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
            return;
        var (name, theme) = (_session.ThemeName, _session.Theme);
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T($"Share {name}", $"{name} teilen"), SuggestedFileName = string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ThemeFiles.Extension,
            FileTypeChoices = [new FilePickerFileType(T("Dockhand theme", "Dockhand-Design")) { Patterns = ["*" + ThemeFiles.Extension] }],
        });
        if (file is null)
            return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(ThemeFiles.Write(name, theme));
            _session.Say(T($"{name} saved", $"{name} gespeichert"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _session.Say(T("Not saved: ", "Nicht gespeichert: ") + ex.Message);
        }
    }

    // ---- adding ----

    private void BuildAddTheme()
    {
        void Take(TextBlock problem, Func<(string Name, DeckTheme Theme)> read)
        {
            problem.IsVisible = false;
            try
            {
                var (name, theme) = read();
                _session.AddTheme(name, theme);
            }
            catch (ThemeFileException ex)
            {
                (problem.Text, problem.IsVisible) = (ex.Message, true);
            }
        }
        static TextBlock Problem(string name) => new() { Name = name, Foreground = Ui.Error, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        async Task<string?> PickAsync(string title, params FilePickerFileType[] types) =>
            TopLevel.GetTopLevel(this)?.StorageProvider is { } storage
                ? (await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = types })).FirstOrDefault()?.TryGetLocalPath() : null;

        var picture = Section(null);
        picture.Children.Add(Strong(T("From a picture", "Aus einem Bild")));
        picture.Children.Add(Note(T("Takes the main colors of a cover or photo and keeps the text readable.", "Nimmt die Hauptfarben eines Covers oder Fotos und hält den Text lesbar.")));
        var pictureProblem = Problem("PictureProblem");
        var choosePicture = Step("ThemePicture", "image", T("Choose a picture", "Bild wählen"));
        choosePicture.Click += async (_, _) =>
        {
            if (await PickAsync(T("Choose a picture", "Bild wählen"), FilePickerFileTypes.ImageAll) is { } path)
                Take(pictureProblem, () => ThemeFiles.FromPicture(path));
        };
        picture.Children.Add(choosePicture);
        picture.Children.Add(pictureProblem);

        var files = Section(null);
        files.Children.Add(Strong(T("From a file", "Aus einer Datei")));
        files.Children.Add(Note(T("A Dockhand theme, a Base16 scheme or a classic Winamp skin.", "Ein Dockhand-Design, ein Base16-Schema oder ein klassischer Winamp-Skin.")));
        var fileProblem = Problem("FileProblem");
        var chooseFile = Step("ThemeFile", "upload", T("Choose a file", "Datei wählen"));
        chooseFile.Click += async (_, _) =>
        {
            if (await PickAsync(T("Choose a theme", "Design wählen"), new FilePickerFileType(T("Themes", "Designs")) { Patterns = ["*.json", "*.yaml", "*.yml", "*.wsz", "*.zip"] }, FilePickerFileTypes.All) is { } path)
                Take(fileProblem, () => ThemeFiles.Read(path));
        };
        files.Children.Add(chooseFile);
        files.Children.Add(fileProblem);
        var links = new StackPanel { Margin = new Thickness(-8, 0, 0, 0) };
        foreach (var (text, url) in new[] { (T("See Base16 schemes", "Base16-Schemas ansehen"), ThemeFiles.GalleryUrl), (T("Download Base16 schemes", "Base16-Schemas herunterladen"), ThemeFiles.SchemesUrl), (T("Winamp Skin Museum", "Winamp Skin Museum"), ThemeFiles.SkinsUrl) })
        {
            var link = Ui.Link(text, "Link", url);
            link.Name = null;
            link.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
                    await launcher.LaunchUriAsync(new Uri(url));
            };
            links.Children.Add(link);
        }
        files.Children.Add(links);

        var ready = Section(null);
        ready.Children.Add(Strong(T("Ready-made", "Fertige Designs")));
        var cards = new UniformGrid { Columns = 2, ColumnSpacing = 10, RowSpacing = 10 };
        foreach (var (name, theme) in ThemeFiles.ReadyMade)
            cards.Children.Add(ThemeCard("Ready_" + name, name, theme, false, () => _session.AddTheme(name, theme)));
        ready.Children.Add(cards);

        var paste = Folded("paste", T("Paste a Base16 scheme", "Base16-Schema einfügen"));
        var text16 = new TextBox { Name = "SchemeText", AcceptsReturn = true, MinHeight = 96, MaxHeight = 200, PlaceholderText = "base00: \"002b36\"", FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace") };
        var pasteProblem = Problem("PasteProblem");
        var use = Step("AddScheme", "plus", T("Add it", "Hinzufügen"));
        use.Click += (_, _) => Take(pasteProblem, () => ThemeFiles.FromText(text16.Text ?? ""));
        paste.Children.Add(text16);
        paste.Children.Add(pasteProblem);
        paste.Children.Add(use);
    }
}
