using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Rings;

namespace Dockhand.Editor;

/// <summary>The ring at the mouse pointer: a program's slices, and what opens the ring.</summary>
internal sealed partial class Inspector
{
    private string? RingKey => _session.OnRing
        ? $"{_session.RingOpening}|{_session.RingIndex}|{_session.Ring.Rings.Count}|{_session.RingFan}|{_session.RingItem}|{_session.AppRing.Page}|{string.Join(',', _session.AppRing.Apps ?? [])}|{string.Join(',', _session.Ring.Open!.Select(o => o.Input + o.How))}|{_session.RingItems.Count}"
        : null;

    private void BuildRing()
    {
        (_entryRows, _entryHint, _showEntries, _moveEntry, _refreshPreview) = (null, null, null, null, null);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        void Tab(string name, string text, bool opening)
        {
            var tab = Ui.Button(text, "tab");
            tab.Name = name;
            tab.Classes.Set("selected", _session.RingOpening == opening);
            tab.Click += (_, _) => _session.ShowRingOpening(opening);
            tabs.Children.Add(tab);
        }
        Tab("RingSlicesTab", "On the ring", false);
        Tab("RingOpeningTab", "How it opens", true);
        _panel.Children.Add(tabs);
        if (_session.RingOpening)
            BuildRingOpening();
        else if (_session.RingFan >= 0)
            BuildRingFan();
        else
            BuildAppRing();
    }

    // ---- one program's ring ----

    private void BuildAppRing()
    {
        var ring = _session.AppRing;
        var everywhere = ring.Kind == AppRing.Everywhere;
        var slices = Section("Slices", ring.Page is null ? "Clockwise from the top. A slice with a fan opens more actions outside it." : null);
        slices.Children.Add(Dropdown("Shows", "RingPage",
            _session.Document.Profile.Pages.Where(p => p.Value.Pad is null).Select(p => (p.Key, $"The keys of \u201C{p.Key}\u201D")).Prepend(("", "Its own slices")), ring.Page ?? "",
            page => _session.ChangeAppRing(r => r.Page = page.Length == 0 ? null : page),
            ring.Page is null ? null : "The ring follows the page. Its own slices are kept for when you switch back."));
        if (ring.Page is null)
            BuildRingItems(slices);

        var card = Section("This ring", everywhere ? "Opens in every program that has no ring of its own." : null);
        var name = new TextBox { Text = ring.Name, Name = "RingName" };
        name.TextChanged += (_, _) =>
        {
            var value = (name.Text ?? "").Trim();
            if (!_building && value.Length > 0 && value != _session.AppRing.Name)
                _session.ChangeAppRing(r => r.Name = value, "name");
        };
        card.Children.Add(Field("Name", name, "Shows in the middle of the ring."));
        if (!everywhere)
            card.Children.Add(Field("Opens in", RingApps(), ring.Apps is { Count: > 0 } ? null : "Without a program this ring never opens."));
        var look = new SettingsEditor(_session.Catalog.RingFields, System.Text.Json.JsonSerializer.SerializeToElement(new { color = ring.Color }));
        foreach (var field in _session.Catalog.RingFields)
            card.Children.Add(FieldEditor(look, field, _ => _session.ChangeAppRing(r => r.Color = Text(look, "color"), "color")));
        if (ring.Kind is null)
        {
            var delete = Ui.Button("Delete this ring", "ghost", "Undo brings it back");
            delete.Name = "DeleteRing";
            delete.Foreground = Ui.Error;
            delete.HorizontalAlignment = HorizontalAlignment.Left;
            delete.Click += (_, _) => _session.DeleteAppRing();
            card.Children.Add(delete);
        }
    }

    private static string? Text(SettingsEditor editor, string key) => editor.Get(key)?.ToString() is { Length: > 0 } v ? v : null;

    /// <summary>The programs of the ring, as chips, and ways to add one.</summary>
    private StackPanel RingApps()
    {
        var chips = new WrapPanel { Name = "RingApps" };
        IReadOnlyList<string> apps = _session.AppRing.Apps ?? [];
        foreach (var app in apps)
        {
            var chip = Ui.Button(app + "  \u2715", "ghost", "Remove");
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.Click += (_, _) => _session.SetRingApps(apps.Where(a => a != app));
            chips.Children.Add(chip);
        }
        chips.IsVisible = apps.Count > 0;
        var pick = new ComboBox
        {
            Name = "RingAppPicker", PlaceholderText = "Add an open app\u2026", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = EditorSession.OpenPrograms().Except(apps, StringComparer.OrdinalIgnoreCase).ToList(),
        };
        // Afterwards: adding one replaces this form, while the list still closes.
        pick.SelectionChanged += (_, _) =>
        {
            if (!_building && pick.SelectedItem is string app)
                Dispatcher.UIThread.Post(() => _session.SetRingApps(apps.Append(app)));
        };
        var typed = new TextBox { Name = "RingAppName", PlaceholderText = "or type it and press Enter: Code.exe" };
        typed.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(typed.Text))
                _session.SetRingApps(apps.Append(typed.Text));
        };
        return new StackPanel { Spacing = 6, Children = { chips, pick, typed } };
    }

    // ---- a fan ----

    private void BuildRingFan()
    {
        var slice = _session.AppRing.Slices[_session.RingFan];
        var back = Ui.Button("", "ghost", "Leave this fan");
        back.Name = "RingBack";
        back.HorizontalAlignment = HorizontalAlignment.Left;
        back.Margin = new Thickness(-10, -6, 0, -6);
        back.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { IconView("arrow-left", 15)!, new TextBlock { Text = $"All slices of {_session.AppRing.Name}" } } };
        back.Click += (_, _) => _session.OpenRingFan(-1);
        _panel.Children.Add(back);
        BuildRingItems(Section("Fan", "Opens outside its slice when the pointer is on it."));
        var fan = _session.RingFan;
        var card = Section("The slice it opens from");
        SliceLook(card, slice, change => _session.ChangeAppRing(r => change(r.Slices[fan]), "fan look"), "More");
    }

    // ---- the list both use ----

    /// <summary>The slices, or the entries of the fan: sorted by their grips, opened by a click, hidden or removed.</summary>
    private void BuildRingItems(StackPanel card)
    {
        var inFan = _session.RingFan >= 0;
        var rows = new StackPanel { Spacing = 4, Name = "RingItems" };
        var hint = SortHint(_session.RingIsFull is { } full ? full + "." : "Drag tiles from below into this list, or click one to add it at the end.");
        var items = _session.RingItems;
        for (var i = 0; i < items.Count; i++)
        {
            var (index, item) = (i, items[i]);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
            row.Children.Add(Grip(inFan ? "fan" : "ring", index, items.Count, rows, to =>
            {
                _session.ChangeRingItems(l => (l[index], l[to]) = (l[to], l[index]));
                Rebuild();
                // The new rows have the grip that is being moved.
                Dispatcher.UIThread.Post(() => _entryRows?.Children.OfType<Grid>().ElementAtOrDefault(to)?.Children[0].Focus());
            }));
            var head = Ui.Button("", "ghost", item.Fan is null ? "Change its name, look and settings" : "Open this fan");
            head.Name = $"RingItem_{index}";
            head.HorizontalAlignment = HorizontalAlignment.Stretch;
            head.HorizontalContentAlignment = HorizontalAlignment.Left;
            head.Padding = new Thickness(6, 5);
            head.Content = SliceView(item);
            head.Click += (_, _) =>
            {
                if (item.Fan is not null)
                    _session.OpenRingFan(index);
                else
                    _session.OpenRingItem(_session.RingItem == index ? -1 : index);
            };
            Grid.SetColumn(head, 1);
            row.Children.Add(head);

            var stays = !_session.CanTakeRingItem(index);
            var noRoom = item.Hidden && _session.RingIsFull is not null;
            var hide = Ui.Button("", "ghost", stays ? "A ring has at least three slices" : noRoom ? _session.RingIsFull : item.Hidden ? "Show on the ring" : "Hide from the ring");
            hide.Name = $"Hide_{index}";
            hide.Content = IconView(item.Hidden ? "eye-off" : "eye", 16);
            hide.Padding = new Thickness(8, 6);
            hide.VerticalAlignment = VerticalAlignment.Center;
            hide.IsEnabled = !stays && !noRoom;
            hide.Click += (_, _) =>
            {
                _session.ChangeRingItems(l => l[index].Hidden = !l[index].Hidden);
                Rebuild();
            };
            Grid.SetColumn(hide, 2);
            row.Children.Add(hide);
            var remove = Ui.Button("\u2715", "ghost", stays ? "A ring has at least three slices" : "Remove");
            remove.Name = $"Remove_{index}";
            remove.Padding = new Thickness(9, 4);
            remove.VerticalAlignment = VerticalAlignment.Center;
            remove.IsEnabled = !stays;
            remove.Click += (_, _) => _session.ChangeRingItems(l => l.RemoveAt(index));
            Grid.SetColumn(remove, 3);
            row.Children.Add(remove);
            rows.Children.Add(row);
            if (index == _session.RingItem && item.Fan is null)
                rows.Children.Add(SliceForm(index, item, () => head.Content = SliceView(_session.RingItems[index])));
        }
        (_entryRows, _entryHint) = (rows, hint);
        _moveEntry = (from, before) =>
        {
            _session.ChangeRingItems(l => Move(l, from, before));
            Rebuild();
        };
        card.Children.Add(rows);
        card.Children.Add(hint);
        if (inFan)
            return;
        var fan = Ui.Button("Add a fan", "ghost", "A slice that opens more actions outside it");
        fan.Name = "AddFan";
        fan.HorizontalAlignment = HorizontalAlignment.Left;
        fan.IsEnabled = _session.RingIsFull is null;
        fan.Click += (_, _) => _session.AddRingFan();
        card.Children.Add(fan);
    }

    private StackPanel SliceView(RingSlice slice)
    {
        var face = _session.Catalog.FaceOf(slice, _session.AppRing, _session.Document.Profile);
        var kind = _session.Catalog.KindOf(slice);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Opacity = slice.Hidden ? 0.45 : 1 };
        var icon = _session.Catalog.EntryIcon(new Dockhand.Core.Actions.ActionFace(face.Name, face.Color, face.Icon));
        row.Children.Add(new Image { Source = new Bitmap(new MemoryStream(icon)), Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = face.Name, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 });
        if (!string.Equals(kind, face.Name, StringComparison.OrdinalIgnoreCase))
            text.Children.Add(new TextBlock { Text = kind, Foreground = Ui.Faint, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 });
        row.Children.Add(text);
        return row;
    }

    /// <summary>Name, icon and color of a slice.</summary>
    private void SliceLook(StackPanel form, RingSlice slice, Action<Action<RingSlice>> set, string placeholder)
    {
        var name = new TextBox { Name = "SliceName", Text = slice.Name ?? "", PlaceholderText = placeholder };
        name.TextChanged += (_, _) =>
        {
            var value = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text;
            if (!_building && value != slice.Name)
                set(s => s.Name = value);
        };
        form.Children.Add(Field("Name", name, null));
        var fields = _session.Catalog.SliceFields;
        var look = new SettingsEditor(fields, System.Text.Json.JsonSerializer.SerializeToElement(new { icon = slice.Icon, color = slice.Color }));
        foreach (var field in fields)
            form.Children.Add(FieldEditor(look, field, _ => set(s => (s.Icon, s.Color) = (Text(look, "icon"), Text(look, "color")))));
    }

    private Border SliceForm(int index, RingSlice slice, Action changed)
    {
        var form = new StackPanel { Spacing = 14, Name = "SliceForm" };
        void Set(Action<RingSlice> edit)
        {
            _session.ChangeRingItems(l => edit(l[index]), $"item {index}");
            changed();
        }
        // The action's own name and look are the slice's: a second pair of fields would only confuse.
        SliceLook(form, slice, Set, _session.Catalog.KindOf(slice));
        if (slice.Menu is { } menu)
        {
            form.Children.Add(Note(_session.MenuOf(menu)?.Show == DeckMenu.Own ? "Opens this menu as a fan, with up to six of its entries." : "Opens this menu on the screen. A knob turns it, and the mouse isn't needed."));
            var edit = Ui.Link("Edit this menu", "EditSliceMenu");
            edit.HorizontalAlignment = HorizontalAlignment.Left;
            edit.Click += (_, _) => _session.EditMenu(menu);
            form.Children.Add(edit);
        }
        else
        {
            var fields = _session.Catalog.Fields(slice.Action);
            var editor = new SettingsEditor(fields, slice.Settings);
            foreach (var field in fields.Where(f => !f.IsLook).OrderBy(f => f.Advanced))
                form.Children.Add(FieldEditor(editor, field, v => Set(s => s.Settings = v)));
        }
        return new Border { Child = form, Padding = new Thickness(8, 12), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(10), Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
    }

    // ---- what opens it ----

    private void BuildRingOpening()
    {
        var card = Section("What opens it", "The same for all rings. You can have several.");
        var openers = _session.Ring.Open!;
        var list = new StackPanel { Spacing = 10, Name = "RingOpeners" };
        for (var i = 0; i < openers.Count; i++)
        {
            if (RingInput.TryParse(openers[i].Input, out var input))
                list.Children.Add(OpenerRow(i, openers[i], input.Value));
        }
        card.Children.Add(list);
        var add = Ui.Link("Add another way", "AddOpener");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) =>
        {
            card.Children[card.Children.IndexOf(add)] = OpenerRecorder(-1);
        };
        card.Children.Add(add);
        card.Children.Add(Note("A key or knob of the deck can open it too: give it the action \u201COpen the ring\u201D. Turn a knob to move around the ring and press it to choose."));

        var place = Section("Where and how big");
        place.Children.Add(Dropdown("Opens", "RingAt", [(RingSettings.AtPointer, "At the mouse pointer"), (RingSettings.AtCenter, "In the middle of the screen")], _session.Ring.At,
            at => _session.ChangeRing(r => r.At = at)));
        place.Children.Add(Dropdown("Size", "RingSize", new[] { 80, 100, 120 }.Append(_session.Ring.Size).Distinct().Order().Select(s => (s, s switch { 80 => "Small", 100 => "Normal", 120 => "Large", _ => $"{s} %" })), _session.Ring.Size,
            size => _session.ChangeRing(r => r.Size = size)));
        var full = new ToggleSwitch { Name = "RingFullScreen", IsChecked = _session.Ring.InFullScreen, OnContent = "On", OffContent = "Off" };
        full.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
                _session.ChangeRing(r => r.InFullScreen = full.IsChecked == true);
        };
        place.Children.Add(Field("Mouse buttons in full-screen programs", full, "Off, games keep all their mouse buttons. Shortcuts work either way."));
    }

    private StackPanel OpenerRow(int index, RingTrigger opener, RingInput input)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        row.Children.Add(new Border
        {
            Name = $"Opener_{index}", Background = Brush.Parse("#0E121B"), BorderBrush = Brush.Parse("#263044"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 6), Child = KeyCaps(input.Describe()),
        });
        var change = Ui.Link("Change", $"ChangeOpener_{index}");
        Grid.SetColumn(change, 1);
        row.Children.Add(change);
        var remove = Ui.Button("", "ghost", "Remove");
        remove.Name = $"RemoveOpener_{index}";
        remove.Content = IconView("x", 14);
        remove.Padding = new Thickness(7);
        remove.VerticalAlignment = VerticalAlignment.Center;
        remove.Click += (_, _) => _session.ChangeRing(r => r.Open!.RemoveAt(index));
        Grid.SetColumn(remove, 2);
        row.Children.Add(remove);

        var hows = input.IsMouse
            ? new[] { (RingTrigger.Hold, "Hold, and let go to choose"), (RingTrigger.Press, "Click"), (RingTrigger.Double, "Double-click") }
            : [(RingTrigger.Hold, "Hold, and let go to choose"), (RingTrigger.Press, "Press"), (RingTrigger.Double, "Press twice")];
        var how = new ComboBox
        {
            Name = $"OpenerHow_{index}", ItemsSource = hows.Select(h => h.Item2).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = Math.Max(0, Array.FindIndex(hows, h => h.Item1 == opener.How)),
        };
        how.SelectionChanged += (_, _) =>
        {
            if (!_building && how.SelectedIndex >= 0)
                Dispatcher.UIThread.Post(() => _session.ChangeRing(r => r.Open![index].How = hows[how.SelectedIndex].Item1));
        };
        var stack = new StackPanel { Spacing = 5, Children = { row, how, Note(AboutOpener(opener.How, input)) } };
        change.Click += (_, _) => stack.Children[0] = OpenerRecorder(index);
        return stack;
    }

    /// <summary>What becomes of the button's or shortcut's normal job, and how to choose.</summary>
    private static string AboutOpener(string how, RingInput input) => (how, input) switch
    {
        (RingTrigger.Hold, { IsMouse: true, Button: RingButton.Middle, Modifiers: RingModifiers.None }) => "A quick click still does its normal job. Dragging with this button won't work any more, for example in 3D programs.",
        (RingTrigger.Hold, { IsMouse: true }) => "A quick click still does its normal job.",
        (RingTrigger.Hold, _) => "Other programs no longer get this shortcut.",
        (RingTrigger.Double, { IsMouse: true }) => "A single click still works, but a moment later. The ring stays open until you click.",
        (_, { IsMouse: true }) => "This click no longer does its normal job. The ring stays open until you click.",
        _ => "The ring stays open until you click or press Esc. Other programs no longer get this shortcut.",
    };

    /// <summary>Waits for a shortcut, or a mouse click into it.</summary>
    private Border OpenerRecorder(int index)
    {
        var title = new TextBlock { Name = "OpenerText", Text = "Press a shortcut, or click here with a mouse button", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var box = new Border
        {
            Name = "OpenerRecorder", Focusable = true, Background = Ui.AmberSoft, BorderBrush = Ui.Amber, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 14),
            Child = new StackPanel { Spacing = 3, Children = { title, new TextBlock { Text = "Hold Ctrl, Alt or Shift with it if you like. Esc cancels.", Foreground = Ui.Dim, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap } } },
        };
        var done = false;
        void Take(string text)
        {
            if (done || !RingInput.TryParse(text, out var input))
                return;
            if (_session.WhyNotOpener(input.Value, index) is { } no)
            {
                title.Text = no;
                return;
            }
            done = true;
            // Afterwards: this replaces the box that still handles the event.
            Dispatcher.UIThread.Post(() =>
            {
                _session.SetOpener(index, input.Value);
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
