using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;

namespace Dockhand.Editor;

/// <summary>What opens a menu: controls of the deck, shortcuts, mouse buttons, and the program in front.</summary>
internal sealed partial class Inspector
{
    /// <summary>The ways to add a program are shown, although the menu has none yet.</summary>
    private bool _addingApps;

    /// <summary>The shortcut or mouse button whose details are shown, or -1.</summary>
    private int _openOpener = -1;

    /// <summary>All ways to open a menu in one list, each with a cross, and one place to add another.</summary>
    private void BuildOpening(string name, DeckMenu menu, bool ring)
    {
        var card = Section("How it opens");
        var everywhere = menu.Preset == ReadyMadeMenus.Everywhere;
        var openers = _session.Document.OpenersOf(name);
        var triggers = menu.OpenWith ?? [];
        var hasApps = menu.Apps is { Count: > 0 };
        if (openers.Count == 0 && triggers.Count == 0 && !hasApps)
            card.Children.Add(new TextBlock { Text = "Nothing opens this menu yet.", Foreground = Ui.AmberInk, FontSize = 12, TextWrapping = TextWrapping.Wrap });

        var list = new StackPanel { Spacing = 6, Name = "MenuOpeners" };
        for (var i = 0; i < triggers.Count; i++)
        {
            if (RingInput.TryParse(triggers[i].Input, out var input))
                list.Children.Add(OpenerRow(name, i, triggers[i], input.Value, ring));
        }
        for (var i = 0; i < openers.Count; i++)
        {
            var (page, control) = openers[i];
            var slot = _session.Document.Get(page, control);
            bool Opens(string? other) => string.Equals(other, name, StringComparison.OrdinalIgnoreCase);
            var press = Opens(slot?.Menu) ? "" : Opens(slot?.Double?.Menu) ? ", double press" : ", long press";
            var link = Ui.Button($"{Heading(control)} on {page}{press}", "ghost", "Go there");
            link.Name = $"OpenedBy_{i}";
            link.HorizontalAlignment = HorizontalAlignment.Stretch;
            link.HorizontalContentAlignment = HorizontalAlignment.Left;
            link.Padding = new Thickness(8, 6);
            link.Click += (_, _) =>
            {
                _session.SelectPage(page);
                _session.Select(control);
            };
            list.Children.Add(WayRow("grid-2x2", link, null, $"RemoveOpenedBy_{i}", () =>
            {
                _session.RemoveOpener(name, page, control);
                Rebuild();
            }));
        }
        if (hasApps || _addingApps)
            list.Children.Add(AppsRow(name, menu.Apps ?? []));
        card.Children.Add(list);

        var ways = new List<Button>();
        var shortcut = Way("AddOpener", "keyboard", "Shortcut or mouse button");
        ways.Add(shortcut);
        var target = _session.Selected;
        if (!string.Equals(_session.SlotOf(target)?.Menu, name, StringComparison.OrdinalIgnoreCase))
        {
            var open = Way("OpenWithSelected", "grid-2x2", $"{Heading(target)} on {_session.Page}", "The control you selected last. Or drag the menu from below onto any other.");
            open.Click += (_, _) =>
            {
                _session.SetMenu(target, name);
                Rebuild();
            };
            ways.Add(open);
        }
        if (!everywhere && !hasApps && !_addingApps)
        {
            var some = Way("AddMenuApps", "app-window", $"In certain programs, instead of \u201C{_session.EverywhereMenu}\u201D");
            some.Click += (_, _) =>
            {
                _addingApps = true;
                Rebuild();
            };
            ways.Add(some);
        }
        var add = Offer("Add a way to open it", "AddOpening", ways);
        shortcut.Click += (_, _) => card.Children[card.Children.IndexOf(add)] = OpenerRecorder(name, -1);
        card.Children.Add(add);

        if (!everywhere)
            return;
        var own = _session.Document.Profile.Menus.Where(m => m.Value.Apps is { Count: > 0 }).Select(m => m.Key).ToList();
        if (own.Count == 0)
            return;
        card.Children.Add(Note("In some programs another menu opens in its place, with the same shortcuts, mouse buttons and keys:"));
        var links = new WrapPanel { Name = "MenusInPlace" };
        foreach (var other in own)
        {
            var link = Ui.Button(other, "ghost", string.Join(", ", _session.MenuOf(other)!.Apps!));
            link.Click += (_, _) => _session.EditMenu(other);
            links.Children.Add(link);
        }
        card.Children.Add(links);
    }

    /// <summary>One way to open a menu: a picture of its kind, what it is, how it is used, and a cross.</summary>
    private static Grid WayRow(string icon, Avalonia.Controls.Control what, Avalonia.Controls.Control? how, string removeName, Action remove)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,*,Auto,Auto") };
        var picture = IconView(icon, 17, Ui.Dim)!;
        picture.HorizontalAlignment = HorizontalAlignment.Left;
        picture.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(picture);
        Grid.SetColumn(what, 1);
        row.Children.Add(what);
        if (how is not null)
        {
            Grid.SetColumn(how, 2);
            row.Children.Add(how);
        }
        var cross = Ui.Button("", "ghost", "Remove");
        cross.Name = removeName;
        cross.Content = IconView("x", 14);
        cross.Padding = new Thickness(7);
        cross.VerticalAlignment = VerticalAlignment.Center;
        cross.Click += (_, _) => remove();
        Grid.SetColumn(cross, 3);
        row.Children.Add(cross);
        return row;
    }

    /// <summary>The programs in which a menu takes the place of the one for everywhere.</summary>
    private StackPanel AppsRow(string name, IReadOnlyList<string> apps)
    {
        var shared = (_session.MenuOf(_session.EverywhereMenu)?.OpenWith ?? []).Select(t => RingInput.TryParse(t.Input, out var input) ? Way(t.How, input.Value) : null).OfType<string>().ToList();
        var row = WayRow("app-window", new TextBlock { Text = "In these programs", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 6) }, null, "RemoveMenuApps", () =>
        {
            _addingApps = false;
            _session.SetMenuApps(name, []);
            Rebuild();
        });
        var change = Ui.Link($"Change that in \u201C{_session.EverywhereMenu}\u201D", "EditEverywhere");
        change.Margin = new Thickness(-8, -4, 0, 0);
        change.Click += (_, _) => _session.EditMenu(_session.EverywhereMenu);
        return new StackPanel
        {
            Spacing = 6,
            Children =
            {
                row,
                new StackPanel
                {
                    Spacing = 6, Margin = new Thickness(26, 0, 0, 0),
                    Children = { MenuApps(name, apps), Note($"It opens in place of \u201C{_session.EverywhereMenu}\u201D" + (shared.Count == 0 ? "." : $": {string.Join(", or ", shared)}.")), change },
                },
            },
        };
    }

    /// <summary>"hold the middle mouse button", "press Ctrl + Alt + Space".</summary>
    private static string Way(string how, RingInput input)
    {
        var name = input.IsMouse ? input.Describe().Replace("Middle", "middle").Replace("Right", "right").Replace("Left", "left").Replace("Back", "back").Replace("Forward", "forward") : input.Describe();
        name = input is { IsMouse: true, Modifiers: RingModifiers.None } ? "the " + name : name;
        return how switch { MenuTrigger.Hold => "hold ", MenuTrigger.Double => input.IsMouse ? "double-click " : "press ", _ => input.IsMouse ? "click " : "press " } + name
            + (how == MenuTrigger.Double && !input.IsMouse ? " twice" : "");
    }

    /// <summary>The programs of a menu, as chips, and ways to add one.</summary>
    private StackPanel MenuApps(string name, IReadOnlyList<string> apps)
    {
        var chips = new WrapPanel { Name = "MenuApps" };
        foreach (var app in apps)
        {
            var chip = Ui.Button(app + "  \u2715", "ghost", "Remove");
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) => _session.SetMenuApps(name, apps.Where(a => a != app));
            chips.Children.Add(chip);
        }
        chips.IsVisible = apps.Count > 0;
        var pick = new ComboBox
        {
            Name = "MenuAppPicker", PlaceholderText = "Add an open app\u2026", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = EditorSession.OpenPrograms().Except(apps, StringComparer.OrdinalIgnoreCase).ToList(),
        };
        // Afterwards: adding one replaces this form, while the list still closes.
        pick.SelectionChanged += (_, _) =>
        {
            if (!_building && pick.SelectedItem is string app)
                Dispatcher.UIThread.Post(() => _session.SetMenuApps(name, apps.Append(app)));
        };
        var typed = new TextBox { Name = "MenuAppName", PlaceholderText = "or type it and press Enter: Code.exe" };
        typed.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(typed.Text))
                _session.SetMenuApps(name, apps.Append(typed.Text));
        };
        return new StackPanel { Spacing = 6, Children = { chips, pick, typed } };
    }

    /// <summary>A shortcut or mouse button and how it is used. A click on it shows what that means, and more to set.</summary>
    private StackPanel OpenerRow(string menu, int index, MenuTrigger opener, RingInput input, bool ring)
    {
        var open = _openOpener == index;
        var caps = Ui.Button("", "ghost", open ? "Hide the details" : "Details");
        caps.Name = $"Opener_{index}";
        caps.HorizontalAlignment = HorizontalAlignment.Stretch;
        caps.HorizontalContentAlignment = HorizontalAlignment.Left;
        caps.Padding = new Thickness(6, 5);
        // The picture beside it says that it is the mouse.
        caps.Content = KeyCaps(input.IsMouse ? input.Describe().Replace("mouse button", "button") : input.Describe());
        Avalonia.Automation.AutomationProperties.SetName(caps, input.Describe());
        caps.Click += (_, _) =>
        {
            _openOpener = open ? -1 : index;
            Rebuild();
        };
        var hows = input.IsMouse
            ? new[] { (MenuTrigger.Hold, "Hold"), (MenuTrigger.Press, "Click"), (MenuTrigger.Double, "Double-click") }
            : [(MenuTrigger.Hold, "Hold"), (MenuTrigger.Press, "Press"), (MenuTrigger.Double, "Press twice")];
        var how = new ComboBox
        {
            Name = $"OpenerHow_{index}", ItemsSource = hows.Select(h => h.Item2).ToList(), Width = 118, VerticalAlignment = VerticalAlignment.Center,
            SelectedIndex = Math.Max(0, Array.FindIndex(hows, h => h.Item1 == opener.How)),
        };
        Avalonia.Automation.AutomationProperties.SetName(how, $"How {input.Describe()} opens it");
        how.SelectionChanged += (_, _) =>
        {
            if (!_building && how.SelectedIndex >= 0)
                Dispatcher.UIThread.Post(() => _session.ChangeOpeners(menu, l => l[index] = l[index] with { How = hows[how.SelectedIndex].Item1 }));
        };
        var row = WayRow(input.IsMouse ? "mouse" : "keyboard", caps, how, $"RemoveOpener_{index}", () =>
        {
            _openOpener = -1;
            _session.ChangeOpeners(menu, l => l.RemoveAt(index));
        });
        var stack = new StackPanel { Spacing = 5, Children = { row } };
        if (!open)
            return stack;
        var details = new StackPanel { Spacing = 5, Margin = new Thickness(26, 0, 0, 6), Children = { Note(AboutOpener(opener.How, input, ring)) } };
        if (input.IsMouse)
        {
            var full = new CheckBox { Name = $"OpenerFull_{index}", IsChecked = opener.InFullScreen, Content = new TextBlock { Text = "Also in full-screen programs, such as games", FontSize = 12, Foreground = Ui.Dim } };
            full.IsCheckedChanged += (_, _) =>
            {
                if (!_building)
                    Dispatcher.UIThread.Post(() => _session.ChangeOpeners(menu, l => l[index] = l[index] with { InFullScreen = full.IsChecked == true }));
            };
            details.Children.Add(full);
        }
        var change = Ui.Link(input.IsMouse ? "Use another button or shortcut" : "Use another shortcut or button", $"ChangeOpener_{index}");
        change.Margin = new Thickness(-8, 0, 0, 0);
        change.Click += (_, _) => stack.Children[0] = OpenerRecorder(menu, index);
        details.Children.Add(change);
        stack.Children.Add(details);
        return stack;
    }

    /// <summary>What becomes of the button's or shortcut's normal job, and how to choose.</summary>
    private static string AboutOpener(string how, RingInput input, bool ring)
    {
        if (input.IsMouse && OperatingSystem.IsLinux()) // no desktop there lets a program take them from the others
            return "Mouse buttons can't open menus on Linux. Use a shortcut instead.";
        var choose = how == MenuTrigger.Hold
            ? ring ? " Let go to choose." : " Turn the mouse wheel meanwhile, and let go to choose."
            : ring ? " It stays open until you click or press Esc." : " Choose with the arrow keys and Enter, or the mouse wheel and a click.";
        return (how, input) switch
        {
            (MenuTrigger.Hold, { IsMouse: true, Button: RingButton.Middle, Modifiers: RingModifiers.None }) => "A quick click still does its normal job. Dragging with this button won't work any more, for example in 3D programs.",
            (MenuTrigger.Hold, { IsMouse: true }) => "A quick click still does its normal job.",
            (MenuTrigger.Double, { IsMouse: true }) => "A single click still works, but a moment later.",
            (_, { IsMouse: true }) => "This click no longer does its normal job.",
            _ => "Other programs no longer get this shortcut.",
        } + choose;
    }

    /// <summary>Waits for a shortcut, or a mouse click into it.</summary>
    private Border OpenerRecorder(string menu, int index)
    {
        var title = new TextBlock { Name = "OpenerText", Text = "Press a shortcut, or click here with a mouse button", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var box = new Border
        {
            Name = "OpenerRecorder", Focusable = true, Background = Ui.AmberSoft, BorderBrush = Ui.AmberLine, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 14),
            Child = new StackPanel { Spacing = 3, Children = { title, new TextBlock { Text = "Hold Ctrl, Alt or Shift with it if you like. Esc cancels.", Foreground = Ui.Dim, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap } } },
        };
        var done = false;
        void Take(string text)
        {
            if (done || !RingInput.TryParse(text, out var input))
                return;
            if (_session.WhyNotOpener(menu, input.Value, index) is { } no)
            {
                title.Text = no;
                return;
            }
            done = true;
            // Afterwards: this replaces the box that still handles the event.
            Dispatcher.UIThread.Post(() =>
            {
                _session.SetOpener(menu, index, input.Value);
                // A new one shows what it means for the button or shortcut.
                _openOpener = index >= 0 ? index : (_session.MenuOf(menu)?.OpenWith?.Count ?? 0) - 1;
                Rebuild();
            });
        }
        void Cancel()
        {
            if (done)
                return;
            done = true;
            Dispatcher.UIThread.Post(Rebuild);
        }
        // Tunnelled: every key belongs to the shortcut, also Ctrl+Z, Tab and Enter.
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            e.Handled = true;
            if (e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None })
                Cancel();
            else if (ChordCapture.Format(e.Key, e.KeyModifiers) is { } chord)
                Take(chord);
            else if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System)
                title.Text = "\u2026 and now a key or a mouse button";
            else
                title.Text = "This key can't be used in a shortcut";
        }, RoutingStrategies.Tunnel);
        box.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            box.Focus();
            RingButton? button = e.GetCurrentPoint(box).Properties.PointerUpdateKind switch
            {
                PointerUpdateKind.LeftButtonPressed => RingButton.Left,
                PointerUpdateKind.RightButtonPressed => RingButton.Right,
                PointerUpdateKind.MiddleButtonPressed => RingButton.Middle,
                PointerUpdateKind.XButton1Pressed => RingButton.Back,
                PointerUpdateKind.XButton2Pressed => RingButton.Forward,
                _ => null,
            };
            var keys = e.KeyModifiers;
            var modifiers = (keys.HasFlag(KeyModifiers.Control) ? RingModifiers.Ctrl : 0) | (keys.HasFlag(KeyModifiers.Alt) ? RingModifiers.Alt : 0)
                | (keys.HasFlag(KeyModifiers.Shift) ? RingModifiers.Shift : 0) | (keys.HasFlag(KeyModifiers.Meta) ? RingModifiers.Win : 0);
            if (button is { } pressed)
                Take(new RingInput(modifiers, pressed, null).ToString());
        };
        box.LostFocus += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (box.IsLoaded && !box.IsKeyboardFocusWithin)
                Cancel(); // clicked elsewhere
        });
        Dispatcher.UIThread.Post(() => box.Focus());
        return box;
    }
}
