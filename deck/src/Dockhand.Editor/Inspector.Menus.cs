using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>Menus in the inspector: which one a press opens, and what is in them.</summary>
internal sealed partial class Inspector
{
    /// <summary>Entry whose settings are open.</summary>
    private EntryPlace? _openEntry;
    private string? _openEntryOf;

    /// <summary>Draws the menu's preview again; null while there is none.</summary>
    private Action? _refreshPreview;

    /// <summary>Without the lists: they update themselves, and a rebuild would scroll away from them.</summary>
    private string? MenuKey => _session.EditingMenu is { } name && _session.MenuOf(name) is { } m ? $"{name}|{m.Show}|{m.Look}|{m.Knob}|{m.Seconds}|{m.Source}|{m.At}|{string.Join(',', m.Apps ?? [])}|{string.Join(',', m.OpenWith ?? [])}|{_addingApps}|{_openOpener}" : string.Join('/', _session.Menus);

    private void BuildMenu(string name, DeckMenu menu)
    {
        if (_openEntryOf != name)
            (_openEntryOf, _openEntry, _addingApps, _openOpener) = (name, null, false, -1);
        var kinds = _session.Catalog.MenuKinds;
        var kind = kinds.FirstOrDefault(k => k.Id == menu.Show);
        var back = Ui.Button("", "ghost", T("Leave this menu", "Dieses Menü verlassen"));
        back.Name = "AllMenus";
        back.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { IconView("arrow-left", 15)!, new TextBlock { Text = T("All menus", "Alle Menüs") } } };
        back.Click += (_, _) => _session.CloseMenu();
        var delete = Ui.Button(T("Delete menu", "Menü löschen"), "ghost", T("Controls that open it get their normal press back", "Was es öffnet, bekommt seinen normalen Druck zurück"));
        delete.Foreground = Ui.Error;
        delete.HorizontalAlignment = HorizontalAlignment.Right;
        delete.Name = "DeleteMenu";
        var readyMade = _session.Document.Profile.IsReadyMade(name);
        delete.IsVisible = !readyMade;
        var armed = false;
        delete.Click += (_, _) =>
        {
            if (armed)
                _session.DeleteMenu(name); // Undo brings it back
            armed = true;
            delete.Content = T("Click again to delete", "Zum Löschen noch einmal klicken");
        };
        Grid.SetColumn(delete, 1);
        _panel.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(-10, -8, -8, -6), Children = { back, delete } });
        var box = new TextBox { Text = name, Name = "MenuName" };
        var error = new TextBlock { Foreground = MainWindow.Warn, FontSize = 12, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        void Rename()
        {
            if (_building || _session.EditingMenu != name || (box.Text ?? "").Trim() == name)
                return;
            try
            {
                _session.RenameMenu(name, box.Text ?? "");
            }
            catch (InvalidOperationException ex)
            {
                error.Text = ex.Message;
                error.IsVisible = true;
            }
        }
        box.LostFocus += (_, _) => Rename();
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Rename(); };
        box.VerticalAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(box, T("Menu name", "Name des Menüs"));
        var face = Ui.Button("", "ghost", T("Icon and color", "Symbol und Farbe"));
        face.Name = "MenuFace";
        face.Padding = new Thickness(4);
        Avalonia.Automation.AutomationProperties.SetName(face, T("Icon and color", "Symbol und Farbe"));
        void ShowFace() => face.Content = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = new Image { Source = new Bitmap(new MemoryStream(Icon(new ExtraPress { Menu = name }))) } };
        ShowFace();
        Grid.SetColumn(box, 2);
        _panel.Children.Add(new StackPanel
        {
            Spacing = 6,
            Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,8,*"), Margin = new Thickness(-4, 0, 0, 0), Children = { face, box } }, error },
        });

        _refreshPreview = null;
        AddOffNote(_session.OffOf(null, name), T("this menu doesn't open", "dieses Menü öffnet sich nicht"));
        if (menu.Show == DeckMenu.Own)
            BuildEntries(name);
        else if (menu.Show == DeckMenu.Keys)
            BuildKeysOf(name, menu);
        else if (menu.Show == DeckMenu.Glance)
            BuildCards(name);
        else if (menu.Show == "app")
        {
            var lists = _session.Catalog.AppLists.ToList();
            if (menu.Source is { Length: > 0 } now && lists.All(l => l.Source != now))
                lists.Add((now, T($"{now} (not offered now)", $"{now} (gerade nicht angeboten)")));
            lists.Insert(0, ("", T("None picked", "Nichts gewählt")));
            var listCard = Section(T("List", "Liste"), T("A list that a connected app serves. What you pick is sent to the app. Apps appear here once they have connected.", "Eine Liste, die eine verbundene App liefert. Was du wählst, geht an die App. Apps erscheinen hier, sobald sie sich verbunden haben."));
            listCard.Children.Add(Dropdown(T("Shows", "Zeigt"), "MenuSource", lists, menu.Source ?? "",
                id => _session.ChangeMenu(name, m => m with { Source = id.Length == 0 ? null : id })));
        }
        else if (kind is not null && _session.Catalog.Options(kind) is { } source)
            BuildProjects(name, source);
        else if (kind is not null && _session.Catalog.Entries(kind, _session.Document.Profile) is { } fixedEntries)
            BuildArranged(name, fixedEntries);
        else if (menu.Show == "media")
            Section(T("Entries", "Einträge"), T("This menu has no list. A turn to the right plays the next song, to the left the previous one.", "Dieses Menü hat keine Liste. Nach rechts drehen spielt den nächsten Song, nach links den vorherigen."));

        var looks = kind?.Looks.Count > 1;
        var ring = looks && menu.Look == DeckMenu.Ring;
        BuildOpening(name, menu, ring);

        // One place for how it looks and behaves. The line under the title says what is set.
        var shape = looks ? kind!.Looks.FirstOrDefault(l => l.Id == menu.Look) is { Name: { } own } ? own : kind.Looks[0].Name : null;
        var knobName = Heading(DeckControl.Knob(menu.Knob));
        var says = ring ? $"{shape}, {(menu.At == DeckMenu.AtCenter ? T("in the middle of the screen", "in der Mitte des Bildschirms") : T("at the mouse pointer", "beim Mauszeiger"))}"
            : T($"{(shape is null ? "Turned" : shape + ", turned")} with the {knobName.ToLowerInvariant()}, {(menu.Seconds == 0 ? "stays open" : $"closes after {menu.Seconds} s")}", $"{(shape is null ? "Gedreht" : shape + ", gedreht")} mit: {knobName}, {(menu.Seconds == 0 ? "bleibt offen" : $"schließt nach {menu.Seconds} s")}");
        var card = Folded("menu-look", T("Look", "Aussehen"), null, says);
        face.Click += (_, _) =>
        {
            Unfold("menu-look");
            Rebuild();
            Avalonia.Threading.Dispatcher.UIThread.Post(() => this.GetLogicalDescendants().OfType<StackPanel>().FirstOrDefault(p => p.Name == "MenuFaceFields")?.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
        };
        // Afterwards: a change fills the form again, while the button still handles its click.
        void Later(Action change) => Avalonia.Threading.Dispatcher.UIThread.Post(change);
        if (looks && kind!.Looks.Any(l => l.Name.Length > 14)) // too long to stand side by side
            card.Children.Add(Dropdown(T("Shape", "Form"), "MenuLook", kind.Looks.Select(l => (l.Id, l.Name)), menu.Look ?? kind.Looks[0].Id, id => _session.ChangeMenu(name, m => m with { Look = id })));
        else if (looks)
            card.Children.Add(Field(T("Shape", "Form"), Choice("MenuLook", [.. kind!.Looks.Select(l => (l.Id, l.Name))], menu.Look ?? kind.Looks[0].Id,
                id => Later(() => _session.ChangeMenu(name, m => m with { Look = id }))), null));
        if (ring)
            card.Children.Add(Field(T("Opens", "Öffnet sich"), Choice("MenuAt", [("", T("At the mouse", "Bei der Maus")), (DeckMenu.AtCenter, T("In the middle", "In der Mitte"))], menu.At ?? "",
                at => Later(() => _session.ChangeMenu(name, m => m with { At = at.Length == 0 ? null : at }))), T("Point at an entry, or turn any knob and press it.", "Zeig auf einen Eintrag, oder dreh einen Regler und drück ihn.")));
        else
        {
            var reads = menu.Show == DeckMenu.Glance; // nothing to choose
            card.Children.Add(Dropdown(T("Turned with", "Gedreht mit"), "MenuKnob", new[] { 1, 0, 2 }.Append(menu.Knob).Distinct().Select(k => (k, Heading(DeckControl.Knob(k)))), menu.Knob,
                knob => _session.ChangeMenu(name, m => m with { Knob = knob }), reads ? T("Pressing it closes the menu.", "Drücken schließt das Menü.") : T("Pressing it chooses.", "Drücken wählt aus.")));
            card.Children.Add(Dropdown(T("Closes after", "Schließt nach"), "MenuSeconds",
                new[] { 2, 3, 4, 6, 10 }.Append(menu.Seconds).Where(s => s > 0).Distinct().Order().Append(0).Select(s => (s, s == 0 ? T("Never by itself", "Nie von selbst") : s == 1 ? T("1 second", "1 Sekunde") : T($"{s} seconds", $"{s} Sekunden"))), menu.Seconds,
                seconds => _session.ChangeMenu(name, m => m with { Seconds = seconds }),
                reads ? menu.Seconds == 0 ? T("Only a press closes it.", "Nur ein Druck schließt es.") : T("Counted from the last turn.", "Gezählt ab dem letzten Drehen.")
                    : menu.Seconds == 0 ? T("Only a press of the knob chooses.", "Nur ein Druck auf den Regler wählt aus.")
                    : menu.Show == "media" ? T("Counted from the last turn.", "Gezählt ab dem letzten Drehen.")
                    : T("Counted from the last turn, and then it takes your choice. Without a turn it only closes.", "Gezählt ab dem letzten Drehen, dann gilt deine Auswahl. Ohne Drehen schließt es nur.")));
        }

        var faceFields = new StackPanel { Name = "MenuFaceFields", Spacing = 12 };
        var editor = new SettingsEditor(_session.Catalog.MenuFields, System.Text.Json.JsonSerializer.SerializeToElement(new { icon = menu.Icon, color = menu.Color }));
        foreach (var field in _session.Catalog.MenuFields.OrderBy(f => f.Kind != SettingKind.Color))
            faceFields.Children.Add(FieldEditor(editor, field, _ =>
            {
                _session.ChangeMenu(name, m => m with { Icon = Text(editor, "icon"), Color = Text(editor, "color") }, "face");
                ShowFace();
                _refreshPreview?.Invoke();
            }));
        card.Children.Add(faceFields);

        var fixedKind = readyMade && menu.Preset is null; // another kind would be as good as deleting it
        var (fold, more) = Fold("menu-more", T("More", "Mehr"), T("What you leave empty follows the key that opens the menu, and then the look of all keys.", "Was du leer lässt, folgt der Taste, die das Menü öffnet, und dann dem Aussehen aller Tasten."),
            fixedKind ? T("Font, text size and background", "Schrift, Textgröße und Hintergrund") : T("What it shows, font, text size and background", "Was es zeigt, Schrift, Textgröße und Hintergrund"));
        card.Children.Add(fold);
        if (!fixedKind)
            more.Children.Insert(0, Dropdown(T("Shows", "Zeigt"), "MenuShow", kinds.Select(k => (k.Id, k.Name)), menu.Show,
                id => _session.ChangeMenu(name, m => m with { Show = id, Source = null, Look = kinds.First(k => k.Id == id).Looks.Any(l => l.Id == m.Look) ? m.Look : null }), kind?.Description));
        var style = new SettingsEditor(_session.Catalog.MenuStyleFields, EditorSession.StyleValues(menu.Style));
        foreach (var field in _session.Catalog.MenuStyleFields)
            more.Children.Add(FieldEditor(style, field, v =>
            {
                _session.ChangeMenu(name, m => m with { Style = EditorSession.ToStyle(v) }, "style");
                _refreshPreview?.Invoke();
            }));
    }

    /// <summary>A link that offers a few ways to go on, below it.</summary>
    private static StackPanel Offer(string text, string name, IEnumerable<Button> ways)
    {
        var options = new StackPanel { Spacing = 2, IsVisible = false, Margin = new Thickness(0, 2, 0, 0) };
        foreach (var way in ways)
            options.Children.Add(way);
        var link = Ui.Link(text, name);
        var plus = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { IconView("plus", 15, Ui.AmberInk)!, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        link.Content = plus;
        Avalonia.Automation.AutomationProperties.SetName(link, text);
        link.Click += (_, _) => options.IsVisible = !options.IsVisible;
        return new StackPanel { Children = { link, options } };
    }

    private static Button Way(string name, string icon, string text, string? tip = null)
    {
        var way = Ui.Button("", "quiet", tip);
        way.Name = name;
        way.HorizontalAlignment = HorizontalAlignment.Stretch;
        way.HorizontalContentAlignment = HorizontalAlignment.Left;
        way.Padding = new Thickness(10, 8);
        way.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { IconView(icon, 16)!, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        Avalonia.Automation.AutomationProperties.SetName(way, text);
        return way;
    }

    private StackPanel? _entryRows;
    private Border? _entryHint;
    private Action<int, int>? _moveEntry;
    private Action? _showEntries;

    /// <summary>How far the entries of a fan are moved in.</summary>
    private const double FanIndent = 24;

    /// <summary>The place each row of the open list stands for; the row that ends a fan stands for the place after its last entry.</summary>
    private readonly List<EntryPlace> _places = [];

    /// <summary>
    /// The entries of a menu, with those of its fans below them. Tiles are dragged in from the shelf, the grips
    /// sort, also into a fan and out of it, and a click opens an entry's name and settings below it.
    /// </summary>
    /// <param name="name">The menu, or null for the selected key's carousel, which has neither fans nor hidden entries.</param>
    private void BuildEntries(string? name)
    {
        Button? reset = null;
        var key = name ?? $"{_session.Page} {_session.Selected}";
        if (_openEntryOf != key)
            (_openEntryOf, _openEntry) = (key, null);
        var card = Section(T("Entries", "Einträge"));
        var preview = new Image { MaxWidth = 290, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -8, 0, -14), Name = "MenuPreview" };
        var rows = new StackPanel { Spacing = 4, Name = "MenuEntries" };
        var hint = new Border
        {
            Name = "MenuEntryHint", Padding = new Thickness(12, 10), CornerRadius = new CornerRadius(10), BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = T("Drag tiles from below into this list, or click one to add it at the end.", "Zieh Kacheln von unten in diese Liste, oder klick auf eine, um sie ans Ende zu setzen."), Foreground = Ui.Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
        };
        var full = Note(T($"A ring has {Dockhand.Core.Rings.ActionRing.MaxSlices} places. The last one becomes \u201CMore\u201D and holds up to {Dockhand.Core.Rings.ActionRing.MaxFan} of the rest.", $"Ein Ring hat {Dockhand.Core.Rings.ActionRing.MaxSlices} Plätze. Der letzte wird zu „Mehr“ und fasst bis zu {Dockhand.Core.Rings.ActionRing.MaxFan} der übrigen."));
        full.Name = "MenuOverflow";
        DeckMenu? Menu() => name is null ? null : _session.MenuOf(name);
        IReadOnlyList<Slot> Entries() => _session.EntriesOf(name);

        void ShowPreview()
        {
            var menu = Menu();
            var png = name is null || menu is null ? null : _session.Catalog.Preview(name, menu, _session.StyleBehind(name), _session.Document.Profile, _openEntry);
            preview.IsVisible = png is not null;
            preview.Source = png is null ? null : new Bitmap(new MemoryStream(png));
            preview.Cursor = menu?.Look == DeckMenu.Ring ? new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) : null;
            full.IsVisible = menu?.Look == DeckMenu.Ring && Entries().Count(Dockhand.Actions.Popups.OwnMenu.IsShown) > Dockhand.Core.Rings.ActionRing.MaxSlices;
        }
        // On a ring, a click on the picture opens the entry there.
        preview.PointerPressed += (_, e) =>
        {
            var at = e.GetPosition(preview);
            if (name is null || Menu() is not { } menu || preview.Bounds.Width <= 0
                || _session.Catalog.EntryAt(name, menu, _session.Document.Profile, _openEntry, at.X / preview.Bounds.Width - 0.5, at.Y / preview.Bounds.Height - 0.5) is not { } place)
                return;
            _openEntry = place;
            if (place.Fan >= 0 || _session.EntryAt(name, place)?.Fan is not null)
                _session.ShowFan(place.Fan >= 0 ? place.Fan : place.Index);
            Show();
            var opened = rows.Children.OfType<Border>().FirstOrDefault(r => r.Child?.Name == "MenuEntryForm");
            // Only its beginning, so that the picture stays in sight.
            Avalonia.Threading.Dispatcher.UIThread.Post(() => opened?.BringIntoView(new Rect(0, 0, 1, 90)), Avalonia.Threading.DispatcherPriority.Loaded);
        };
        void Change(Action<List<Slot>> edit)
        {
            _openEntry = _session.ChangeEntries(name, edit, follow: _openEntry); // it stays open when it moves
            Show();
        }
        void Swap(EntryPlace place, int to) => Change(l =>
        {
            var list = place.Fan < 0 ? l : l[place.Fan].Fan!;
            (list[place.Index], list[to]) = (list[to], list[place.Index]);
        });
        void Show()
        {
            ShowPreview();
            var accent = Menu()?.Color;
            var building = _building;
            _building = true;
            rows.Children.Clear();
            _places.Clear();
            void AddRow(EntryPlace place, Slot entry, int count)
            {
                var inside = place.Fan >= 0;
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), Margin = new Thickness(inside ? FanIndent : 0, 0, 0, 0) };
                var flat = _places.Count;
                var grip = Grip(key, flat, rows, step =>
                {
                    if (place.Index + step < 0 || place.Index + step >= count)
                        return null;
                    Swap(place, place.Index + step);
                    return _places.IndexOf(place with { Index = place.Index + step });
                });
                var head = Ui.Button("", "ghost", T("Change this entry's name and settings", "Name und Einstellungen dieses Eintrags ändern"));
                head.Name = $"Entry_{flat}";
                head.HorizontalAlignment = HorizontalAlignment.Stretch;
                head.HorizontalContentAlignment = HorizontalAlignment.Left;
                head.Padding = new Thickness(6, 5);
                var room = inside ? 130 : 155;
                head.Content = EntryView(entry, accent, room);
                head.Click += (_, _) =>
                {
                    _openEntry = _openEntry == place ? null : place;
                    if (entry.Fan is not null && _openEntry is not null)
                        _session.ShowFan(place.Index);
                    Show();
                };
                var hide = Ui.Button("", "ghost", entry.Hidden ? T("Show in the menu", "Im Menü zeigen") : T("Hide from the menu", "Im Menü ausblenden"));
                hide.Name = $"Hide_{flat}";
                hide.Content = IconView(entry.Hidden ? "eye-off" : "eye", 16);
                hide.Padding = new Thickness(7, 6);
                hide.VerticalAlignment = VerticalAlignment.Center;
                hide.IsVisible = name is not null;
                hide.Click += (_, _) => Change(l => (place.Fan < 0 ? l : l[place.Fan].Fan!)[place.Index].Hidden = !entry.Hidden);
                var remove = Ui.Button("\u2715", "ghost", entry.Fan is null ? T("Remove", "Entfernen") : T("Remove this fan and what is in it", "Diesen Fächer samt Inhalt entfernen"));
                remove.Name = $"Remove_{flat}";
                remove.Padding = new Thickness(8, 4);
                remove.VerticalAlignment = VerticalAlignment.Center;
                remove.Click += (_, _) => Change(l => (place.Fan < 0 ? l : l[place.Fan].Fan!).RemoveAt(place.Index));
                Grid.SetColumn(head, 1);
                Grid.SetColumn(hide, 3);
                Grid.SetColumn(remove, 4);
                row.Children.Add(grip);
                row.Children.Add(head);
                if (_session.Catalog.Registry.Get(entry.Action)?.AppId is { } id && _session.Catalog.ConnectedApps.FirstOrDefault(a => a.Id == id) is { } app)
                {
                    var badge = Shelf.Badge(app, 18);
                    badge.VerticalAlignment = VerticalAlignment.Center;
                    ToolTip.SetTip(badge, app.Name);
                    Grid.SetColumn(badge, 2);
                    row.Children.Add(badge);
                }
                if (entry.Fan is not null)
                {
                    var open = _session.OpenFan == place.Index;
                    var fold = Ui.Button("", "ghost", open ? T("Hide the entries in this fan", "Einträge in diesem Fächer ausblenden") : T("Show the entries in this fan", "Einträge in diesem Fächer zeigen"));
                    fold.Name = $"Fan_{place.Index}";
                    fold.Content = IconView(open ? "chevron-up" : "chevron-down", 16);
                    fold.Padding = new Thickness(7, 6);
                    fold.VerticalAlignment = VerticalAlignment.Center;
                    fold.Click += (_, _) =>
                    {
                        if (open && _openEntry?.Fan == place.Index)
                            _openEntry = null;
                        _session.ShowFan(open ? -1 : place.Index);
                        Show();
                    };
                    Grid.SetColumn(fold, 2);
                    row.Children.Add(fold);
                }
                row.Children.Add(hide);
                row.Children.Add(remove);
                rows.Children.Add(row);
                _places.Add(place);
                if (place == _openEntry)
                {
                    void Changed()
                    {
                        RefreshReset();
                        if (_session.EntryAt(name, place) is { } now)
                            head.Content = EntryView(now, accent, room);
                        ShowPreview();
                    }
                    var form = name is null ? KeyForm(entry, (edit, field) => { _session.ChangeEntry(null, place, edit, $"entry {place.Index} {field}"); Changed(); }) : EntryForm(name, place, entry, Changed);
                    rows.Children.Add(form);
                }
            }
            var entries = Entries();
            for (var i = 0; i < entries.Count; i++)
            {
                AddRow(new EntryPlace(i), entries[i], entries.Count);
                if (entries[i].Fan is not { } fan || _session.OpenFan != i)
                    continue;
                for (var j = 0; j < fan.Count; j++)
                    AddRow(new EntryPlace(j, i), fan[j], fan.Count);
                rows.Children.Add(FanEnd(i, Show));
                _places.Add(new EntryPlace(fan.Count, i));
            }
            _building = building;
            RefreshReset();
        }
        // There is only something to bring back once the menu differs.
        void RefreshReset()
        {
            if (reset is not null && _session.MenuOf(name)?.Preset is { } preset && ReadyMadeMenus.Get(preset) is { Entries: { } original })
                reset.IsEnabled = !SameEntries(Entries(), original);
        }
        _refreshPreview = ShowPreview;
        (_entryRows, _entryHint, _showEntries) = (rows, hint, Show);
        _moveEntry = (from, before) =>
        {
            _openEntry = _session.MoveEntry(name, _places[from], PlaceAt(before), _openEntry);
            Show();
        };
        Show();
        // A ring's picture leads to its entries, so it comes first.
        var ring = Menu()?.Look == DeckMenu.Ring;
        if (ring)
        {
            preview.Margin = new Thickness(0, -24, 0, -20);
            card.Children.Add(preview);
            card.Children.Add(full);
        }
        card.Children.Add(rows);
        if (name is null)
        {
            card.Children.Add(hint);
            return;
        }
        // The tiles below work too; here it is enough to say so.
        (hint.Padding, hint.BorderThickness) = (new Thickness(0), new Thickness(0));
        hint.Child = Note(T("Or drag tiles from below the deck into this list. A click adds one at the end.", "Oder zieh Kacheln von unter dem Deck in diese Liste. Ein Klick setzt eine ans Ende."));

        var addAction = Way("AddAction", "zap", T("An action", "Eine Aktion"), T("Or click or drag a tile below the deck", "Oder klick oder zieh eine Kachel unter dem Deck"));
        var actions = new MenuFlyout();
        foreach (var action in _session.Catalog.ForMenus.Where(a => _session.CanBeEntry(a.Id)).OrderBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new MenuItem { Header = action.DisplayName };
            item.Click += (_, _) => AddNew(new Slot { Action = action.Id }, int.MaxValue);
            actions.Items.Add(item);
        }
        addAction.Flyout = actions;
        var addFan = Way("AddFan", "git-branch", T("A fan with more entries", "Ein Fächer mit weiteren Einträgen"));
        addFan.Click += (_, _) =>
        {
            _openEntry = _session.AddEntry(name, new EntryPlace(int.MaxValue), new Slot { Fan = [] });
            _session.FillFan(_openEntry.Value.Index);
            Show();
        };
        var addMenu = Way("AddMenuEntry", "list", T("Another menu", "Ein anderes Menü"));
        var list = new MenuFlyout();
        foreach (var other in _session.OfferedMenus.Where(m => !string.Equals(m, name, StringComparison.OrdinalIgnoreCase)))
        {
            var item = new MenuItem { Header = other };
            item.Click += (_, _) => AddNew(new Slot { Menu = other }, int.MaxValue);
            list.Items.Add(item);
        }
        addMenu.Flyout = list;
        var more = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Offer(T("Add an entry", "Eintrag hinzufügen"), "AddEntry", [addAction, addFan, addMenu]) } };
        if (_session.MenuOf(name)?.Preset is { } preset && ReadyMadeMenus.Get(preset) is { Entries: { } original })
        {
            reset = Ui.Button(T("Original entries", "Ursprüngliche Einträge"), "ghost", T("Brings back the entries this menu came with. Undo brings yours back.", "Holt die Einträge zurück, mit denen dieses Menü kam. Rückgängig holt deine zurück."));
            reset.Name = "ResetEntries";
            reset.Padding = new Thickness(8, 5);
            reset.HorizontalAlignment = HorizontalAlignment.Right;
            reset.VerticalAlignment = VerticalAlignment.Top;
            reset.Click += (_, _) =>
            {
                _openEntry = null;
                _session.ShowFan(-1);
                _session.ChangeMenu(name, m => m with { Entries = original });
                Show();
            };
            RefreshReset();
            // Beside the link, above what it offers.
            more = new Grid { Children = { more, reset } };
        }
        card.Children.Add(more);
        card.Children.Add(hint);
        if (!ring)
        {
            card.Children.Add(full);
            card.Children.Add(preview);
        }
    }

    private static bool SameEntries(IReadOnlyList<Slot> now, IReadOnlyList<Slot> original) =>
        System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.JsonSerializer.SerializeToNode(now, ProfileJson.Options), System.Text.Json.JsonSerializer.SerializeToNode(original, ProfileJson.Options));

    /// <summary>The last row of a fan: what is dropped on it goes in there, and after a click so do the tiles that are clicked.</summary>
    private Grid FanEnd(int fan, Action show)
    {
        var filling = _session.FillingFan == fan;
        var add = Ui.Button("", "ghost", filling ? T("Click again to add to the menu itself", "Klick noch einmal, um wieder im Menü selbst hinzuzufügen") : T("Click, then pick tiles below. Or drag them here.", "Klick hier und wähl dann Kacheln darunter. Oder zieh sie hierher."));
        add.Name = $"FillFan_{fan}";
        add.Content = new TextBlock { Text = filling ? T("Tiles you click go into this fan", "Kacheln, die du anklickst, kommen in diesen Fächer") : T("+ Add to this fan", "+ In diesen Fächer"), FontSize = 12, Foreground = filling ? Ui.AmberInk : Ui.Dim };
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.HorizontalContentAlignment = HorizontalAlignment.Left;
        add.Padding = new Thickness(8, 5);
        add.Click += (_, _) =>
        {
            _session.FillFan(filling ? -1 : fan);
            show();
        };
        return new Grid { Margin = new Thickness(FanIndent, 0, 0, 4), Children = { add } };
    }

    /// <summary>The place a row number stands for; after the last row, the end of the menu.</summary>
    private EntryPlace PlaceAt(int row) => row >= 0 && row < _places.Count ? _places[row] : new EntryPlace(int.MaxValue);

    /// <summary>Adds an entry to the open menu before a row, or at the end, and opens its settings. False for actions that need a key.</summary>
    public bool AddEntry(int row, string actionId)
    {
        if (_session.FillingMenu is null ? !_session.FillingCarousel || _session.WhyNotInCarousel(_session.Selected, actionId) is not null : !_session.CanBeEntry(actionId))
            return false;
        AddNew(new Slot { Action = actionId }, row);
        return true;
    }

    private void AddNew(Slot entry, int row)
    {
        var menu = _session.FillingMenu;
        if (menu is null && !_session.FillingCarousel)
            return;
        var place = row == int.MaxValue ? new EntryPlace(int.MaxValue, menu is null ? -1 : _session.FillingFan) : PlaceAt(row);
        _openEntry = _session.AddEntry(menu, place, entry);
        _showEntries?.Invoke();
        // Long menus: bring the new entry into view, once it is laid out.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _entryRows?.Children.OfType<Grid>().ElementAtOrDefault(_places.IndexOf(_openEntry.Value))?.BringIntoView(), Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>Moves a row of the open menu before the one at <paramref name="before"/>.</summary>
    public void MoveEntry(int from, int before)
    {
        if (before != from && (before != from + 1 || PlaceIsElsewhere(from, before)))
            _moveEntry?.Invoke(from, before);
    }

    /// <summary>Next to each other in the list, but in different fans: moving there changes something.</summary>
    private bool PlaceIsElsewhere(int from, int before) =>
        _session.FillingMenu is not null && _places.ElementAtOrDefault(from).Fan != PlaceAt(before).Fan;
    private static void Move<T>(List<T> list, int from, int before)
    {
        var moved = list[from];
        list.RemoveAt(from);
        list.Insert(Math.Clamp(before > from ? before - 1 : before, 0, list.Count), moved);
    }

    /// <summary>
    /// Where a tile held at <paramref name="at"/> would go into the list, and the line that shows it;
    /// null if it isn't over the sidebar. Anywhere in the sidebar counts.
    /// </summary>
    public (int Index, Rect? Line)? EntrySlotAt(Point at, Visual root)
    {
        Rect? AreaOf(Visual v) => v.TranslatePoint(default, root) is { } from && v.TranslatePoint(new Point(v.Bounds.Width, v.Bounds.Height), root) is { } to ? new Rect(from, to) : null;
        if (AreaOf(this) is not { } panel || !panel.Contains(at) || _entryRows is null || _entryHint is null)
            return null;
        var rows = _entryRows.Children.OfType<Grid>().Select(r => AreaOf(r)).OfType<Rect>().ToList();
        var index = rows.TakeWhile(r => r.Center.Y < at.Y).Count();
        // Inside a fan the line starts further right, so it shows where the entry will belong.
        var inside = _session.FillingMenu is not null && _places.ElementAtOrDefault(index) is { Fan: >= 0 } ? FanIndent : 0;
        var y = index < rows.Count ? rows[index].Y - 2 : (AreaOf(_entryHint)?.Y ?? 0) - 7;
        var list = AreaOf(_entryHint) ?? panel;
        return (index, y >= panel.Y && y <= panel.Bottom ? new Rect(list.X + inside, y, list.Width - inside, 0) : null);
    }

    /// <summary>Scrolls the form. Returns false at its end.</summary>
    public bool ScrollBy(double y)
    {
        var scroll = (ScrollViewer)Content!;
        var to = Math.Clamp(scroll.Offset.Y + y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
        if (to == scroll.Offset.Y)
            return false;
        scroll.Offset = scroll.Offset.WithY(to);
        return true;
    }

    private Avalonia.Controls.Control EntryView(Slot entry, string? accent, double room)
    {
        var (face, kind) = _session.Catalog.FaceOf(entry, accent, _session.Document.Profile);
        var off = entry.Fan is null ? _session.OffOf(entry.Action, entry.Menu) : null;
        if (off is not null)
            kind = T($"Left out, {_session.IntegrationName(off)} is off", $"Ausgelassen, {_session.IntegrationName(off)} ist aus");
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Opacity = entry.Hidden || off is not null ? 0.45 : 1 };
        row.Children.Add(Ui.EntryPicture(_session.Catalog.EntryIcon(face)));
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = face.Label, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = room });
        if (!string.Equals(kind, face.Label, StringComparison.OrdinalIgnoreCase))
            text.Children.Add(new TextBlock { Text = kind, Foreground = Ui.Faint, FontSize = 11.5 });
        row.Children.Add(text);
        return row;
    }

    private static string? Text(SettingsEditor editor, string key) => editor.Get(key)?.ToString() is { Length: > 0 } v ? v : null;

    /// <summary>The form an action has on a key, where its look is among its settings. <paramref name="set"/> gets the edit and the field's name.</summary>
    private Border KeyForm(Slot slot, Action<Action<Slot>, string> set)
    {
        var form = new StackPanel { Spacing = 14, Name = "MenuEntryForm" };
        var fields = _session.Catalog.Fields(slot.Action);
        if (fields.All(f => f.Key != "label"))
        {
            var title = new TextBox { Text = slot.Title ?? "", PlaceholderText = T("Optional", "Optional") };
            title.TextChanged += (_, _) =>
            {
                if (!_building)
                    set(s => s.Title = string.IsNullOrWhiteSpace(title.Text) ? null : title.Text, "title");
            };
            form.Children.Add(Field(T("Name", "Name"), title, null));
        }
        var editor = new SettingsEditor(fields, slot.Settings);
        Avalonia.Controls.Control Editor(SettingField field) => FieldEditor(editor, field, v => set(s => s.Settings = v, "settings"));
        foreach (var field in fields.Where(f => !f.Advanced).OrderBy(f => f.IsLook)) // the same order as on a key
            form.Children.Add(Editor(field));
        AddRare(form, "entry-more", [.. fields.Where(f => f.Advanced)], Editor);
        return new Border { Child = form, Padding = new Thickness(8, 12), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(10), Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
    }

    /// <summary>An entry's name, icon and color, and the settings of its action.</summary>
    private Border EntryForm(string name, EntryPlace place, Slot entry, Action changed)
    {
        var form = new StackPanel { Spacing = 14, Name = "MenuEntryForm" };
        void Set(Action<Slot> edit)
        {
            _session.ChangeEntry(name, place, edit, $"entry {place.Fan} {place.Index}");
            changed();
        }
        // Older entries keep their look among the action's settings. It moves to the entry with the first change.
        string? Old(string key) => entry.Settings is { ValueKind: System.Text.Json.JsonValueKind.Object } s && s.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
        var looks = _session.Catalog.ExtraFields;
        var look = new SettingsEditor(looks, System.Text.Json.JsonSerializer.SerializeToElement(new { label = entry.Title ?? Old("label"), icon = entry.Icon ?? Old("icon"), color = entry.Color ?? Old("color") }));
        var fields = _session.Catalog.Fields(entry.Action);
        var editor = new SettingsEditor(fields, entry.Settings);
        void AddLook(Func<SettingField, bool> which)
        {
            foreach (var field in looks.Where(which))
                form.Children.Add(FieldEditor(look, field, _ => Set(e =>
                {
                    (e.Title, e.Icon, e.Color) = (Text(look, "label"), Text(look, "icon"), Text(look, "color"));
                    if (e.Settings is { ValueKind: System.Text.Json.JsonValueKind.Object } settings && looks.Any(l => settings.EnumerateObject().Any(p => p.Name == l.Key)))
                    {
                        var left = System.Text.Json.Nodes.JsonNode.Parse(settings.GetRawText())!.AsObject();
                        foreach (var l in looks)
                            left.Remove(l.Key);
                        e.Settings = left.Count == 0 ? null : System.Text.Json.JsonSerializer.SerializeToElement(left);
                    }
                })));
        }
        Avalonia.Controls.Control Editor(SettingField field) => FieldEditor(editor, field, v => Set(e =>
        {
            // The form still has the look it began with, and that may have moved since.
            var had = e.Settings;
            e.Settings = WithoutLook(v, looks, had);
        }));
        AddLook(f => f.Key == "label");
        if (entry.Fan is not null)
            form.Children.Add(Note(T("Opens the entries below it: on a ring outside its slice, in a list or on a dial with a press.", "Öffnet die Einträge darunter: im Ring außerhalb seines Stücks, in einer Liste oder auf der Drehscheibe mit einem Druck.")));
        else if (entry.Menu is { } menu)
        {
            form.Children.Add(Note(_session.MenuOf(menu)?.Show == DeckMenu.Own ? T("Opens the entries of this menu like a fan.", "Öffnet die Einträge dieses Menüs wie einen Fächer.") : T("Opens this menu.", "Öffnet dieses Menü.")));
            var edit = Ui.Link(T("Edit this menu", "Dieses Menü bearbeiten"), "EditEntryMenu");
            edit.Click += (_, _) => _session.EditMenu(menu);
            form.Children.Add(edit);
        }
        else
            foreach (var field in fields.Where(f => !f.IsLook && !f.Advanced))
                form.Children.Add(Editor(field));
        AddLook(f => f.Key != "label");
        if (entry.Fan is null && entry.Menu is null)
            AddRare(form, "entry-more", [.. fields.Where(f => !f.IsLook && f.Advanced)], Editor);
        return new Border { Child = form, Padding = new Thickness(8, 12), Margin = new Thickness(place.Fan >= 0 ? FanIndent : 0, 0, 0, 8), CornerRadius = new CornerRadius(10), Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
    }

    /// <summary>Settings without the look fields that <paramref name="now"/> no longer has.</summary>
    private static System.Text.Json.JsonElement? WithoutLook(System.Text.Json.JsonElement? values, IReadOnlyList<SettingField> looks, System.Text.Json.JsonElement? now)
    {
        if (values is not { ValueKind: System.Text.Json.JsonValueKind.Object } v)
            return values;
        var left = System.Text.Json.Nodes.JsonNode.Parse(v.GetRawText())!.AsObject();
        foreach (var look in looks)
            if (now is not { ValueKind: System.Text.Json.JsonValueKind.Object } || !now.Value.TryGetProperty(look.Key, out _))
                left.Remove(look.Key);
        return left.Count == 0 ? null : System.Text.Json.JsonSerializer.SerializeToElement(left);
    }

    /// <summary>The page whose keys a menu offers.</summary>
    private void BuildKeysOf(string name, DeckMenu menu)
    {
        var card = Section(T("Entries", "Einträge"), T("The keys of this page, in their order. Change them on the page.", "Die Tasten dieser Seite in ihrer Reihenfolge. Ändere sie auf der Seite."));
        card.Children.Add(Dropdown(T("Page", "Seite"), "MenuSource", _session.Document.Profile.Pages.Where(p => p.Value.Pad is null).Select(p => (p.Key, p.Key)).Prepend(("", T("None picked", "Nichts gewählt"))), menu.Source ?? "",
            page => _session.ChangeMenu(name, m => m with { Source = page.Length == 0 ? null : page })));
        var preview = new Image { MaxWidth = 290, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, -8, 0, -14), Name = "MenuPreview" };
        void ShowPreview()
        {
            var png = _session.MenuOf(name) is { } now ? _session.Catalog.Preview(name, now, _session.StyleBehind(name), _session.Document.Profile) : null;
            preview.IsVisible = png is not null;
            preview.Source = png is null ? null : new Bitmap(new MemoryStream(png));
        }
        ShowPreview();
        _refreshPreview = ShowPreview;
        card.Children.Add(preview);
    }
    private Avalonia.Controls.Control Dropdown<T>(string label, string id, IEnumerable<(T Value, string Name)> choices, T current, Action<T> set, string? help = null)
    {
        var list = choices.ToList();
        var box = new ComboBox
        {
            Name = id,
            ItemsSource = list.Select(c => c.Name).ToList(),
            SelectedIndex = list.FindIndex(c => EqualityComparer<T>.Default.Equals(c.Value, current)),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        box.SelectionChanged += (_, _) =>
        {
            if (!_building && box.SelectedIndex >= 0)
                set(list[box.SelectedIndex].Value);
        };
        return Field(label, box, help);
    }

    /// <summary>
    /// The handle in front of a row: drag it, or move the row with the arrow keys. <paramref name="move"/> moves it by
    /// so many places and returns the number of its row then, or null if it can't.
    /// </summary>
    private Button Grip(string menu, int index, StackPanel rows, Func<int, int?> move)
    {
        var grip = Ui.Button("", "ghost", T("Drag to sort. Or use the up and down arrow keys.", "Zieh, um zu sortieren. Oder nimm die Pfeiltasten hinauf und hinunter."));
        grip.Name = $"Grip_{index}";
        grip.Content = IconView("grip-vertical", 15);
        grip.Padding = new Thickness(4, 8);
        grip.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.SizeNorthSouth);
        grip.KeyDown += (_, e) =>
        {
            var step = e.Key switch { Avalonia.Input.Key.Up => -1, Avalonia.Input.Key.Down => 1, _ => 0 };
            if (step == 0 || move(step) is not { } now)
                return;
            e.Handled = true;
            rows.Children.OfType<Grid>().ElementAt(now).Children[0].Focus();
        };
        _draggable(grip, new DragItem(DragKind.Entry, menu, index));
        return grip;
    }

    /// <summary>A row of a ready-made menu. <paramref name="Icon"/> makes its picture; only what isn't a fixed part of the menu can be removed.</summary>
    private sealed record PickRow(MenuPick Pick, Func<Avalonia.Controls.Control?> Icon, bool CanRemove, string? Note = null)
    {
        public string Original => Pick.Name;
        public string Shown => string.IsNullOrWhiteSpace(Pick.Label) ? Pick.Name : Pick.Label;
    }

    /// <summary>The rows of a ready-made menu: a grip sorts, a click on the name edits it in place, the eye hides. Returns what draws them again.</summary>
    private Action PickRows(string name, StackPanel rows, Border hint, Func<List<PickRow>> read, Action<List<MenuPick>, string?> save)
    {
        void Change(Action<List<MenuPick>> edit, string? field = null)
        {
            List<MenuPick> picks = [.. read().Select(r => r.Pick)];
            edit(picks);
            save(picks, field);
            if (field is null) // while typing, the row stays
                Show();
        }
        // The name becomes a text box where it stands. Leaving it only puts the name back: a rebuild
        // would take away the button that is being clicked.
        void Rename(Grid row, Button head, int index)
        {
            if (read().ElementAtOrDefault(index) is not { } item)
                return;
            var box = new TextBox { Name = "PickLabel", Text = item.Shown, PlaceholderText = item.Original, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
            ToolTip.SetTip(box, T("Enter to keep it, Esc to go back. Empty means the original name.", "Enter übernimmt, Esc geht zurück. Leer heißt: der ursprüngliche Name."));
            Grid.SetColumn(box, 1);
            void Set(string? label)
            {
                label = string.IsNullOrWhiteSpace(label) || label.Trim() == item.Original ? null : label.Trim();
                if (label != read().ElementAtOrDefault(index)?.Pick.Label)
                    Change(l => l[index] = l[index] with { Label = label }, $"pick {index}");
            }
            void Close()
            {
                if (!row.Children.Remove(box))
                    return;
                head.IsVisible = true;
                if (read().ElementAtOrDefault(index) is { } now)
                    head.Content = PickView(now);
            }
            box.TextChanged += (_, _) =>
            {
                if (row.Children.Contains(box))
                    Set(box.Text);
            };
            box.LostFocus += (_, _) => Close();
            box.KeyDown += (_, e) =>
            {
                if (e.Key is not (Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape))
                    return;
                e.Handled = true;
                Set(e.Key == Avalonia.Input.Key.Escape ? item.Pick.Label : box.Text);
                Close();
                head.Focus();
            };
            head.IsVisible = false;
            row.Children.Add(box);
            box.Focus();
            box.SelectAll();
        }
        void Show()
        {
            var building = _building;
            _building = true;
            rows.Children.Clear();
            var items = read();
            for (var i = 0; i < items.Count; i++)
            {
                var (index, item) = (i, items[i]);
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
                var head = Ui.Button("", "ghost", T("Give it a name of your own", "Gib ihm einen eigenen Namen"));
                head.Name = $"Pick_{index}";
                head.HorizontalAlignment = HorizontalAlignment.Stretch;
                head.HorizontalContentAlignment = HorizontalAlignment.Left;
                head.Padding = new Thickness(6, 5);
                head.Content = PickView(item);
                head.Click += (_, _) => Rename(row, head, index);
                var hide = Ui.Button("", "ghost", item.Pick.Hidden ? T("Show in the menu", "Im Menü zeigen") : T("Hide from the menu", "Im Menü ausblenden"));
                hide.Name = $"Hide_{index}";
                hide.Content = IconView(item.Pick.Hidden ? "eye-off" : "eye", 16);
                hide.Padding = new Thickness(8, 6);
                hide.VerticalAlignment = VerticalAlignment.Center;
                hide.Click += (_, _) => Change(l => l[index] = l[index] with { Hidden = !l[index].Hidden });
                row.Children.Add(Grip(name, index, rows, step =>
                {
                    var to = index + step;
                    if (to < 0 || to >= items.Count)
                        return null;
                    Change(l => (l[index], l[to]) = (l[to], l[index]));
                    return to;
                }));
                Grid.SetColumn(head, 1);
                row.Children.Add(head);
                Grid.SetColumn(hide, 2);
                row.Children.Add(hide);
                if (item.CanRemove)
                {
                    var remove = Ui.Button("\u2715", "ghost", T("Remove", "Entfernen"));
                    remove.Name = $"Remove_{index}";
                    remove.Padding = new Thickness(9, 4);
                    remove.VerticalAlignment = VerticalAlignment.Center;
                    remove.Click += (_, _) => Change(l => l.RemoveAt(index));
                    Grid.SetColumn(remove, 3);
                    row.Children.Add(remove);
                }
                rows.Children.Add(row);
            }
            _building = building;
        }
        (_entryRows, _entryHint, _showEntries) = (rows, hint, Show);
        _moveEntry = (from, to) => Change(l => Move(l, from, to));
        return Show;
    }

    private static StackPanel PickView(PickRow item)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Opacity = item.Pick.Hidden ? 0.45 : 1 };
        if (item.Icon() is { } icon)
        {
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon);
        }
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = item.Shown, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190 });
        if ((item.Note ?? (item.Shown == item.Original ? null : item.Original)) is { } note)
            text.Children.Add(new TextBlock { Text = note, Foreground = Ui.Faint, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190 });
        row.Children.Add(text);
        return row;
    }

    private static Border SortHint(string text) => new()
    {
        Name = "MenuEntryHint", Child = new TextBlock { Text = text, Foreground = Ui.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap },
    };

    /// <summary>The fixed entries of a ready-made menu.</summary>
    private void BuildArranged(string name, IReadOnlyList<MenuEntry> all)
    {
        var card = Section(T("Entries", "Einträge"));
        var rows = new StackPanel { Spacing = 4, Name = "MenuPicks" };
        var hint = SortHint(T("Drag the grips to sort. Click a name to change it, or its eye to hide it.", "Zieh an den Griffen, um zu sortieren. Klick auf einen Namen, um ihn zu ändern, oder auf sein Auge, um ihn auszublenden."));
        var reset = Ui.Button(T("Back to the original list", "Zurück zur ursprünglichen Liste"), "ghost", T("Original order and names, nothing hidden", "Ursprüngliche Reihenfolge und Namen, nichts ausgeblendet"));
        reset.Name = "ResetPicks";
        reset.HorizontalAlignment = HorizontalAlignment.Left;

        List<PickRow> Read()
        {
            var picks = _session.MenuOf(name)?.Items ?? [];
            // A workflow deleted in ShareNot stays in the list until it is removed here: it may come back.
            var rest = all.Where(e => picks.All(p => p.Id != e.Id)).Select(e => new MenuPick(e.Id, e.Name));
            return [.. picks.DistinctBy(p => p.Id).Concat(rest).Select(p => all.FirstOrDefault(e => e.Id == p.Id) is { } entry
                ? new PickRow(p with { Name = entry.Name }, () => Image(entry), false)
                : new PickRow(p, () => null, true, T("Not available now", "Gerade nicht verfügbar")))];
        }
        Avalonia.Controls.Control Image(MenuEntry entry) => Ui.EntryPicture(_session.Catalog.EntryIcon(new ActionFace(entry.Name, entry.Color, entry.Icon.Length == 0 ? null : ActionFaces.IconOf(entry.Icon, entry.Color))));
        void Save(List<MenuPick> picks, string? field)
        {
            var original = picks.Count == all.Count && picks.Zip(all).All(p => p.First.Id == p.Second.Id && p.First is { Hidden: false, Label: null });
            _session.ChangeMenu(name, m => m with { Items = original ? null : picks }, field);
            reset.IsVisible = _session.MenuOf(name)?.Items is not null;
        }
        var show = PickRows(name, rows, hint, Read, Save);
        reset.IsVisible = _session.MenuOf(name)?.Items is not null;
        reset.Click += (_, _) =>
        {
            _session.ChangeMenu(name, m => m with { Items = null });
            reset.IsVisible = false;
            show();
        };
        show();
        card.Children.Add(rows);
        card.Children.Add(hint);
        card.Children.Add(reset);
    }

    /// <summary>Picked projects of an account, with a dropdown to add more.</summary>
    private void BuildProjects(string name, ISettingOptions source)
    {
        var card = Section(T("Projects", "Projekte"), T("Without any here, the menu shows all, the ones used today first.", "Ohne Auswahl zeigt das Menü alle, die heute verwendeten zuerst."));
        var rows = new StackPanel { Spacing = 4, Name = "MenuPicks" };
        var hint = SortHint(T("Drag the grips to sort. Click a name to change it, or its eye to hide it.", "Zieh an den Griffen, um zu sortieren. Klick auf einen Namen, um ihn zu ändern, oder auf sein Auge, um ihn auszublenden."));
        var others = new ToggleSwitch { Name = "PickOthers", OnContent = T("Then all other projects", "Danach alle anderen Projekte"), OffContent = T("Only the projects above", "Nur die Projekte oben") };
        var add = new ComboBox
        {
            Name = "MenuPickAdd",
            PlaceholderText = T("Add\u2026", "Hinzufügen…"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<SettingOption>((option, _) => OptionView(option)),
        };
        IReadOnlyList<SettingOption> all = [];
        var filling = false;
        string Id(SettingOption option) => option.Values.GetValueOrDefault(source.Keys[0])?.ToString() ?? "";
        IReadOnlyList<MenuPick> Items() => _session.MenuOf(name)?.Items ?? [];

        // The account's current name and colour win over the saved ones.
        List<PickRow> Read() => [.. Items().Select(p =>
        {
            var pick = all.FirstOrDefault(o => Id(o) == p.Id) is { } known ? p with { Name = known.Name, Color = known.Color } : p;
            return new PickRow(pick, () => Color.TryParse(pick.Color, out var color) ? new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(color) } : null, true);
        })];
        void Save(List<MenuPick> picks, string? field)
        {
            _session.ChangeMenu(name, m => m with { Items = picks.Count == 0 ? null : picks, Others = picks.Count > 0 && m.Others }, field);
            Update();
        }
        void Update()
        {
            var items = Items();
            filling = true;
            rows.IsVisible = hint.IsVisible = others.IsVisible = items.Count > 0;
            others.IsChecked = _session.MenuOf(name)?.Others;
            add.ItemsSource = all.Where(o => items.All(i => i.Id != Id(o))).ToList();
            add.SelectedItem = null;
            filling = false;
        }
        var show = PickRows(name, rows, hint, Read, Save);
        add.SelectionChanged += (_, _) =>
        {
            if (_building || filling || add.SelectedItem is not SettingOption option)
                return;
            // Not from inside the selection event: it replaces the list that is being used.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                Save([.. Items(), new MenuPick(Id(option), option.Name, option.Color)], null);
                show();
            });
        };
        others.IsCheckedChanged += (_, _) =>
        {
            if (!_building && !filling)
                _session.ChangeMenu(name, m => m with { Others = others.IsChecked == true });
        };
        show();
        Update();
        var account = AccountChoices(source, add, options => { all = options; show(); Update(); });
        account.Children.Insert(0, rows);
        account.Children.Insert(1, hint);
        account.Children.Insert(2, others);
        card.Children.Add(account);
    }
}
