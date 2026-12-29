using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using IconPainter = Dockhand.Core.Rendering.KeyRenderer;
using KeyCanvas = Dockhand.Core.Rendering.KeyCanvas;
using PressMarks = Dockhand.Core.Rendering.PressMarks;
using Dockhand.Device;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>
/// A control as a list: its display (keys only), and what a press, a double press and a long press do. One row is
/// open at a time; the others say in a line what they are set to.
/// </summary>
internal sealed partial class Inspector
{
    private readonly List<(ControlRow Row, Border Card)> _rows = [];
    private readonly List<Action> _heads = [];

    /// <summary>Common choices for a double or long press, in the row itself; the shelf has all of them.</summary>
    private static readonly string[] CommonExtras = ["system.hotkey", "system.launch", "system.url", "media.key", "audio.mute", "deck.page", "system.screenshot", "system.text"];

    internal static string NameOf(DeckControl control) => Heading(control);

    private static string Noun(DeckControl control) => control.Type switch
    {
        ControlType.Key => T("key", "die Taste"),
        ControlType.Button => T("button", "den Knopf"),
        _ => T("knob", "den Regler"),
    };

    private static string Seconds(int ms) => (ms / 1000.0).ToString("0.##", Culture) + " s";

    private string ActionName(string id) => _session.Catalog.Registry.Get(id)?.DisplayName
        ?? (Dockhand.Core.Connect.ConnectCatalog.Split(id) is { App: var app } ? T($"Removed ({app})", $"Entfernt ({app})") : id);

    /// <summary>The row a dragged tile is over, with its area.</summary>
    public (ControlRow Row, Rect Area)? RowAt(Point at, Visual root)
    {
        foreach (var (row, card) in _rows)
        {
            if (card.TranslatePoint(default, root) is { } from && card.TranslatePoint(new Point(card.Bounds.Width, card.Bounds.Height), root) is { } to
                && new Rect(from, to) is var area && area.Contains(at))
                return (row, area);
        }
        return null;
    }

    private void BuildRows(DeckControl control, Slot? whole)
    {
        var slot = whole is { Action.Length: 0 } ? null : whole;
        var open = _session.Row;
        if (_session.HasScreen(control) && whole is not null)
        {
            var linked = _session.IsLinked(control);
            var shown = _session.Catalog.Registry.DisplayOf(whole);
            AddRow(ControlRow.Picture, T("Display", "Anzeige"), open, () => (_session.KeyImage(control.Index), _session.CarouselOf(control) is not null ? T("The entry on show", "Der Eintrag, der zu sehen ist") : linked ? T("From the press action", "Von der Aktion beim Drücken")
                : shown is not null ? ActionName(shown.Action) : slot is not null ? ActionName(slot.Action) : whole.Menu ?? T("Nothing", "Nichts"), null),
                () => BuildPictureRow(control, whole, linked));
        }
        AddRow(ControlRow.Press, T("Press", "Drücken"), open, () => PressHead(control), () => BuildPressRow(control, whole, slot));
        if (whole is null)
            return;
        foreach (var row in new[] { ControlRow.Double, ControlRow.Long })
        {
            var label = row == ControlRow.Double ? T("Double press", "Doppelt drücken") : T("Long press", "Lang drücken");
            var extra = _session.ExtraOf(control, row);
            var own = extra is not null ? null : row == ControlRow.Long && _session.TurnsByHolding(control) ? T("Next entry", "Nächster Eintrag") : _session.OwnExtraOf(control);
            if (extra is null && row == ControlRow.Long && _session.OnPad)
                continue; // a pad's shortcut doesn't say when you let go
            if (extra is null && own is null && open != row)
            {
                AddMissingRow(control, row, label);
                continue;
            }
            AddRow(row, label, open, () => ExtraHead(control, row, own), () => BuildExtraRow(control, row, _session.ExtraOf(control, row), own));
        }
    }

    private void AddRow(ControlRow row, string label, ControlRow open, Func<(byte[]? Picture, string Name, string? Detail)> head, Action body)
    {
        var isOpen = row == open;
        var image = new Image();
        var plus = IconView("plus", 20)!;
        var picture = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(10), ClipToBounds = true, Background = Ui.Bezel, Child = new Panel { Children = { plus, image } } };
        plus.HorizontalAlignment = HorizontalAlignment.Center;
        plus.VerticalAlignment = VerticalAlignment.Center;
        var name = new TextBlock { FontSize = 14.5, FontWeight = FontWeight.SemiBold, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, Name = $"RowName_{row}" };
        var detail = new TextBlock { FontSize = 12, Foreground = Ui.Faint, TextTrimming = TextTrimming.CharacterEllipsis, Name = $"RowDetail_{row}" };
        var header = Ui.Button("", "ghost");
        void Refresh()
        {
            var (png, text, more) = head();
            image.Source = png is null ? null : new Bitmap(new MemoryStream(png));
            plus.IsVisible = png is null;
            name.Text = text;
            detail.Text = more;
            detail.IsVisible = !string.IsNullOrEmpty(more);
            Avalonia.Automation.AutomationProperties.SetName(header, $"{label}: {text}");
        }
        Refresh();
        _heads.Add(Refresh);

        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0), Children = { new TextBlock { Text = label, FontSize = 12, Foreground = Ui.Dim }, name, detail } };
        var arrow = new ContentControl { Content = IconView(isOpen ? "chevron-up" : "chevron-down", 16), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(arrow, 2);
        line.Children.Add(picture);
        line.Children.Add(texts);
        line.Children.Add(arrow);
        header.Name = $"Row_{row}";
        header.Content = line;
        header.HorizontalAlignment = HorizontalAlignment.Stretch;
        header.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        header.Padding = new Thickness(10, 9, 14, 9);
        header.CornerRadius = new CornerRadius(13);
        header.Click += (_, _) => _session.OpenRow(isOpen ? ControlRow.None : row);

        var stack = new StackPanel { Children = { header } };
        if (isOpen)
        {
            var inside = new StackPanel { Spacing = 14, Margin = new Thickness(16, 6, 16, 16), Name = "OpenRow" };
            _into = inside;
            try
            {
                body();
            }
            finally
            {
                _into = null;
            }
            stack.Children.Add(inside);
        }
        AddRowCard(row, stack, isOpen);
    }

    private void AddRowCard(ControlRow row, Avalonia.Controls.Control content, bool open)
    {
        var card = Ui.CardOf(content);
        card.Padding = new Thickness(0);
        card.Margin = new Thickness(0, 0, 0, -6); // closer than the cards of other forms: they are one list
        card.BorderThickness = new Thickness(1.5);
        card.BorderBrush = open ? Ui.AmberLine : Ui.LineSoft;
        _rows.Add((row, card));
        _panel.Children.Add(card);
    }

    /// <summary>The place in the list where a double or long press can be added.</summary>
    private void AddMissingRow(DeckControl control, ControlRow row, string label)
    {
        var texts = new StackPanel
        {
            Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0),
            Children =
            {
                new TextBlock { Text = T($"Add {label.ToLowerInvariant()}", $"{label} hinzufügen"), FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Ui.AmberInk },
                new TextBlock { Text = row == ControlRow.Double ? T("Press twice quickly", "Zweimal schnell drücken") : T("Press and hold", "Drücken und halten"), FontSize = 12, Foreground = Ui.Faint },
            },
        };
        var plus = new ContentControl { Content = IconView("plus", 18), Width = 46, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var marks = Marks(row == ControlRow.Double, row == ControlRow.Long);
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(marks, 2);
        line.Children.Add(plus);
        line.Children.Add(texts);
        line.Children.Add(marks);
        var add = Ui.Button("", "ghost");
        add.Name = $"Add_{row}";
        add.Content = line;
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        add.Padding = new Thickness(10, 9, 14, 9);
        add.CornerRadius = new CornerRadius(13);
        Avalonia.Automation.AutomationProperties.SetName(add, T($"Add {label.ToLowerInvariant()}", $"{label} hinzufügen"));
        add.Click += (_, _) => _session.OpenRow(row);
        AddRowCard(row, new Panel
        {
            Children =
            {
                new Avalonia.Controls.Shapes.Rectangle { Stroke = Ui.Line, StrokeThickness = 1.5, StrokeDashArray = [4, 3], RadiusX = 13, RadiusY = 13, IsHitTestVisible = false },
                add,
            },
        }, open: false);
        var card = _rows[^1].Card;
        (card.Background, card.BorderBrush) = (Brushes.Transparent, Brushes.Transparent);
    }

    /// <summary>Two dots for a double press, a dash for a long one: the same marks as on the deck.</summary>
    internal static StackPanel Marks(bool twice, bool hold)
    {
        var marks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; twice && i < 2; i++)
            marks.Children.Add(new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(2.5), Background = Ui.AmberInk });
        if (hold)
            marks.Children.Add(new Border { Width = 11, Height = 5, CornerRadius = new CornerRadius(2.5), Background = Ui.AmberInk, Margin = new Thickness(twice ? 2 : 0, 0, 0, 0) });
        return marks;
    }

    // ---- what a closed row says ----

    private (byte[]? Picture, string Name, string? Detail) PressHead(DeckControl control)
    {
        var slot = _session.SlotOf(control);
        if (slot is { Menu: { } menu } && (slot.Action.Length == 0 || control.Type != ControlType.Knob))
            return (Icon(new ExtraPress { Menu = menu }), T($"Opens {menu}", $"Öffnet {menu}"), null);
        if (slot is not { Action.Length: > 0 })
            return (null, slot is null || _session.OnPad ? T("Choose an action", "Wähl eine Aktion") : T("Nothing", "Nichts"), null);
        var name = ActionName(slot.Action);
        if (_session.CarouselOf(control) is { } carousel)
            return (_session.Catalog.Preview(new Slot { Action = slot.Action }, _session.DeckStyle, _session.Document.Profile, control.Index), name,
                carousel.Items.Count switch { 0 => T("Empty", "Leer"), 1 => T("1 entry", "1 Eintrag"), var n => T($"{n} entries", $"{n} Einträge") });
        var detail = Detail(slot.Action, slot.Settings) ?? (string.IsNullOrEmpty(slot.Title) ? null : slot.Title);
        return (_session.Catalog.Preview(new Slot { Action = slot.Action, Settings = slot.Settings, Title = slot.Title, Display = new SlotDisplay { Action = "" } }, _session.DeckStyle, _session.Document.Profile, control.Type == ControlType.Key ? control.Index : 0),
            name, slot.Menu is { } opens ? T($"A press opens {opens}", $"Ein Druck öffnet {opens}") : detail == name ? null : detail);
    }

    private (byte[]? Picture, string Name, string? Detail) ExtraHead(DeckControl control, ControlRow row, string? own)
    {
        if (_session.ExtraOf(control, row) is not { } press)
            return own is null ? (null, T("Choose an action", "Wähl eine Aktion"), null)
                : (IconPainter.RenderPreviewPng(c => { c.Surface(); c.Icon("rotate-ccw", KeyCanvas.Center, KeyCanvas.Center, 72, Dockhand.Core.Actions.Theme.Accent); }), own, T($"Comes with {ActionName(_session.SlotOf(control)!.Action)}", $"Gehört zu {ActionName(_session.SlotOf(control)!.Action)}"));
        var (face, kind) = _session.Catalog.FaceOf(press, _session.Document.Profile);
        var detail = press.Menu is null ? Detail(press.Action, press.Settings) : kind;
        if (string.IsNullOrEmpty(press.Label))
            return (Icon(press), press.Menu is { } menu ? T($"Opens {menu}", $"Öffnet {menu}") : kind, press.Menu is not null || detail == kind ? null : detail);
        return (Icon(press), face.Label, press.Menu is null ? kind : T($"Opens {press.Menu}", $"Öffnet {press.Menu}"));
    }

    private byte[] Icon(ExtraPress press)
    {
        var (face, _) = _session.Catalog.FaceOf(press, _session.Document.Profile);
        return IconPainter.RenderPreviewPng(c =>
        {
            c.Surface();
            if (face.Icon is { } icon)
                icon(c, KeyCanvas.Center, KeyCanvas.Center, 76);
            else
                c.Circle(KeyCanvas.Center, KeyCanvas.Center, 18, face.Color);
        });
    }

    /// <summary>The setting that tells two uses of an action apart, e.g. the shortcut or the page.</summary>
    private string? Detail(string action, System.Text.Json.JsonElement? settings)
    {
        if (settings is not { ValueKind: System.Text.Json.JsonValueKind.Object } s || action == "system.password")
            return null;
        if (s.TryGetProperty("keys", out var keys) && keys.ValueKind == System.Text.Json.JsonValueKind.Array)
            return string.Join(", ", keys.EnumerateArray().Select(k => k.ToString()));
        var fields = _session.Catalog.Fields(action);
        return new[] { "label", "page", "path", "key" }
            .Select(k => s.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String && v.GetString() is { } value
                ? fields.FirstOrDefault(f => f.Key == k)?.NameOf(value) ?? value : null)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }

    // ---- what an open row holds ----

    private void BuildPictureRow(DeckControl control, Slot whole, bool linked)
    {
        AddOffNote(_session.OffOf(whole.Display?.Action, null), T("it shows only the name, dimmed", "zeigt sie nur den Namen, abgedunkelt"));
        if (_session.CarouselOf(control) is null) // there each entry shows what it does
            BuildLink(control, whole, linked);
        if (whole.Extras.Any())
        {
            var marks = new ToggleSwitch { Name = "ShowMarks", IsChecked = PressMarks.Shows(whole, _session.Presses, _session.GroupCell(control.Index) is not null), OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
            marks.IsCheckedChanged += (_, _) =>
            {
                if (!_building)
                    _session.SetMarks(control, marks.IsChecked == true);
            };
            Section(null).Children.Add(Field(T("Show press marks", "Markierungen zeigen"), marks, T("Two dots for a double press, a dash for a long press.", "Zwei Punkte fürs doppelte Drücken, ein Strich fürs lange.")));
        }
        var appearance = Folded("look", T("Look of this key", "Aussehen dieser Taste"), T("What you leave empty follows the theme.", "Was du leer lässt, folgt dem Design."));
        var style = new SettingsEditor(_session.Catalog.StyleFields, EditorSession.StyleValues(whole.Style));
        foreach (var field in _session.Catalog.StyleFields)
            appearance.Children.Add(FieldEditor(style, field, v => _session.SetStyle(control, v)));
        if (whole.Style is { IsEmpty: false })
        {
            var back = Ui.Link(T("Back to the theme", "Zurück zum Design"), "ResetLook");
            back.Click += (_, _) => _session.ResetLooks(control);
            appearance.Children.Add(back);
        }
        BuildLive(control, whole);
    }

    private void BuildLink(DeckControl control, Slot whole, bool linked)
    {
        var card = Section(null);
        var same = new ToggleSwitch { Name = "Link", IsChecked = linked, OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
        same.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
                _session.SetLinked(control, same.IsChecked == true);
        };
        card.Children.Add(Field(T("Same as the press action", "Wie die Aktion beim Drücken"), same, linked
            ? T("Switch it off, or click a tile below, to show something else. The press stays the same.", "Schalt es aus oder klick unten auf eine Kachel, um etwas anderes zu zeigen. Das Drücken bleibt gleich.")
            : T("Tiles you click below change only the display.", "Kacheln, die du unten anklickst, ändern nur die Anzeige.")));
        BuildPictureSettings(control, whole);
    }

    private void BuildPressRow(DeckControl control, Slot? whole, Slot? slot)
    {
        var action = slot is null ? null : _session.Catalog.Registry.Get(slot.Action);
        var card = Section(null);
        if (whole is null)
        {
            card.Children.Add(Note(T("Drag a tile here, or click one below.", "Zieh eine Kachel hierher, oder klick unten auf eine.")));
            return;
        }
        AddOffNote(_session.OffOf(whole.Action, whole.Menu), T($"this {Noun(control)} does nothing when you press it", "tut es nichts, wenn du es drückst"));
        if (slot is not null)
        {
            var about = action is null ? T("The app that added this was removed. It works again once you allow the app.", "Die App dazu wurde entfernt. Es geht wieder, sobald du die App zulässt.")
                : control.Type == ControlType.Knob && whole.Menu is not null && !action.CanTurn ? T("This does nothing here: it can't be turned, and the press opens the menu.", "Das tut hier nichts: Man kann es nicht drehen, und das Drücken öffnet das Menü.")
                : action.Description;
            if (!string.IsNullOrEmpty(about))
                card.Children.Add(Note(about));
        }
        else if (whole.Menu is null)
            card.Children.Add(Note(T("Drag a tile here, or click one below, for what a press does.", "Zieh für das, was ein Druck tut, eine Kachel hierher, oder klick unten auf eine.")));
        BuildMenuPart(card, control, whole.Menu, slot is not null, action);

        if (whole.Extras.Any())
        {
            var atOnce = new ToggleSwitch { Name = "PressAtOnce", IsChecked = whole.PressAtOnce, OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
            atOnce.IsCheckedChanged += (_, _) =>
            {
                if (!_building)
                    _session.SetPressAtOnce(control, atOnce.IsChecked == true);
            };
            var twice = whole.Double is not null || _session.OwnExtraOf(control) is not null;
            card.Children.Add(Field(T("Run without waiting", "Ohne Warten ausführen"), atOnce, whole.PressAtOnce ? T("Runs at once. A double or long press runs it too.", "Läuft sofort. Doppelt oder lang drücken führt es auch aus.")
                : twice ? T($"Runs after {Seconds(_session.Presses.DoubleWindow)}, in case a second press follows.", $"Läuft nach {Seconds(_session.Presses.DoubleWindow)}, falls noch ein zweiter Druck kommt.") : T("Runs when you let go, in case you hold.", "Läuft beim Loslassen, falls du hältst.")));
        }

        var carousel = _session.CarouselOf(control);
        if (carousel is not null)
            BuildCarousel(control, carousel);

        // What the action needs comes first, then its look, then what few people change.
        var fields = slot is null ? [] : _session.Catalog.Fields(slot.Action);
        var editor = new SettingsEditor(fields, slot?.Settings);
        void AddFields(StackPanel to, IEnumerable<SettingField> some)
        {
            foreach (var field in some)
                to.Children.Add(FieldEditor(editor, field, v => _session.SetSettings(control, v)));
        }
        var main = fields.Where(f => !f.IsLook && !f.Advanced).ToList();
        if (main.Count > 0)
            AddFields(Section(null), main);

        // Actions with their own "label" setting use that instead of a title, unless the profile already has one.
        // Without a screen only the name counts: it stands under the control in the editor.
        var look = fields.Where(f => f.IsLook && !f.Advanced && (f.Key == "label" || _session.HasScreen(control)))
            .Select(f => _session.HasScreen(control) ? f : f with { Description = T("Only shown here, under the control.", "Nur hier zu sehen, unter dem Regler oder Knopf.") }).ToList();
        var hasLabel = fields.Any(f => f.Key == "label");
        if (carousel is null && (look.Count > 0 || !hasLabel || whole.Title is not null))
        {
            // A Multi action is about its steps; how it looks comes from the usual face.
            var naming = slot?.Action != "deck.multi" ? Section(null) : Folded("multi-look", T("Label, color and icon", "Beschriftung, Farbe und Symbol"), null,
                look.Select(f => editor.Get(f.Key)?.ToString()).FirstOrDefault(v => v is { Length: > 0 }) is null ? T("As usual", "Wie üblich") : T("Your own", "Eigene"));
            // A key that draws live values has no use for a name.
            if (whole.Title is not null || (!hasLabel && (slot is null || !_session.HasScreen(control))))
            {
                var title = new TextBox { Text = whole.Title ?? "", PlaceholderText = slot is null ? whole.Menu : T("Optional", "Optional"), Name = "SlotTitle" };
                title.TextChanged += (_, _) => { if (!_building) _session.SetTitle(control, title.Text); };
                naming.Children.Add(Field(T("Name", "Name"), title, slot is null ? T("Without one, the key shows the name of its menu.", "Ohne Namen zeigt die Taste den Namen ihres Menüs.")
                    : hasLabel ? T("The key shows this when it has no label.", "Das zeigt die Taste, wenn sie keine Beschriftung hat.") : _session.HasScreen(control) ? T("Shown until the key has something to show.", "Zu sehen, bis die Taste etwas zu zeigen hat.") : T("Only shown here, under the control.", "Nur hier zu sehen, unter dem Regler oder Knopf.")));
            }
            AddFields(naming, look);
        }
        if (fields.Any(f => f.Advanced))
            AddFields(Folded("more", T("More options", "Weitere Optionen")), fields.Where(f => f.Advanced));

        if (slot is not null && _session.Stats is { } stats)
        {
            var entry = _session.StatsFor(control, slot.Action);
            Section(null).Children.Add(Note(entry is { Count: > 0 } e
                ? T($"Pressed {e.Count} time{(e.Count == 1 ? "" : "s")}, last {e.Last:d MMM HH:mm}", $"{e.Count}-mal gedrückt, zuletzt {e.Last?.ToString("d. MMM HH:mm", Culture)}")
                : T($"Not pressed since {stats.Since:d MMM}", $"Seit {stats.Since.ToString("d. MMM", Culture)} nicht gedrückt")));
        }
        if ((slot is not null || whole.Menu is not null) && _session.HasScreen(control) && !_session.IsLinked(control))
        {
            var button = Ui.Button(T("Do nothing when pressed", "Beim Drücken nichts tun"), "ghost", T("Keeps the display", "Behält die Anzeige"));
            button.Name = "RemovePress";
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(-10, 0, 0, 0);
            button.Click += (_, _) => _session.RemovePress(control);
            Section(null).Children.Add(button);
        }
    }

    private void BuildMenuPart(StackPanel card, DeckControl control, string? menu, bool acts, DeckActionRegistration? action)
    {
        if (control.Type == ControlType.Knob && action?.Menu is { } kind)
        {
            var from = _session.Document.Profile.Menus.FirstOrDefault(m => string.Equals(m.Value.Show, kind, StringComparison.OrdinalIgnoreCase)).Key;
            card.Children.Add(Note((menu is null ? T("Turning or pressing the knob opens a popup on the screen.", "Den Regler zu drehen oder zu drücken öffnet ein Fenster am Bildschirm.") : T("Turning the knob opens a popup on the screen.", "Den Regler zu drehen öffnet ein Fenster am Bildschirm."))
                + (from is null ? T(" To choose what it lists, add a menu of this kind in the shelf below.", " Um zu wählen, was es auflistet, füg unten in der Leiste ein Menü dieser Art hinzu.") : T($" It lists what the menu \u201C{from}\u201D says.", $" Es listet auf, was das Menü „{from}“ vorgibt."))));
        }
        if (menu is null)
            return;
        var exists = _session.MenuOf(menu) is not null;
        card.Children.Add(Note(!exists ? T($"The menu \u201C{menu}\u201D was deleted.", $"Das Menü „{menu}“ wurde gelöscht.") : acts ? T($"A press opens the menu \u201C{menu}\u201D.", $"Ein Druck öffnet das Menü „{menu}“.") : T("A press opens this menu.", "Ein Druck öffnet dieses Menü.")));
        var opened = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(-10, -6, 0, 0) };
        if (exists)
        {
            var edit = Ui.Button(T("Edit menu", "Menü bearbeiten"), "ghost");
            edit.Name = "EditMenu";
            edit.Click += (_, _) => _session.EditMenu(menu);
            opened.Children.Add(edit);
        }
        var stop = Ui.Button(T("Don't open it", "Nicht öffnen"), "ghost", acts ? T("The press does what the action does again", "Das Drücken tut wieder, was die Aktion tut") : T("Leaves the press empty", "Lässt das Drücken leer"));
        stop.Name = "StopMenu";
        stop.Click += (_, _) => _session.SetMenu(control, null);
        opened.Children.Add(stop);
        card.Children.Add(opened);
    }

    private void BuildExtraRow(DeckControl control, ControlRow row, ExtraPress? press, string? own)
    {
        Section(null).Children.Add(Explain(control, row));
        var name = row == ControlRow.Double ? T("double press", "Doppelt drücken") : T("long press", "Lang drücken");
        if (press is null || _session.ChoosingExtra)
        {
            if (press is null && own is not null)
                Section(null).Children.Add(Note(T($"{ActionName(_session.SlotOf(control)!.Action)} does this by itself. Pick an action to use that instead.", $"{ActionName(_session.SlotOf(control)!.Action)} macht das von selbst. Wähl eine Aktion, um sie stattdessen zu nehmen.")));
            BuildPicker(control, row);
            if (press is not null)
                AddFooter((T($"Keep {_session.Catalog.FaceOf(press, _session.Document.Profile).Kind}", $"{_session.Catalog.FaceOf(press, _session.Document.Profile).Kind} behalten"), "KeepExtra", () => _session.OpenRow(row)));
            else if (own is null)
                AddFooter((T($"Remove {name}", $"{name} entfernen"), "RemoveExtra", () => _session.OpenRow(ControlRow.Press)));
            return;
        }

        AddOffNote(_session.OffOf(press.Action, press.Menu), T($"a {name} does nothing", $"tut {name.ToLowerInvariant()} nichts"));
        if (press.Menu is { } menu)
        {
            var exists = _session.MenuOf(menu) is not null;
            var card = Section(null);
            card.Children.Add(Note(exists ? T($"Opens the menu \u201C{menu}\u201D.", $"Öffnet das Menü „{menu}“.") : T($"The menu \u201C{menu}\u201D was deleted.", $"Das Menü „{menu}“ wurde gelöscht.")));
            if (exists)
            {
                var edit = Ui.Button(T("Edit menu", "Menü bearbeiten"), "ghost");
                edit.Name = "EditMenu";
                edit.Margin = new Thickness(-10, -6, 0, 0);
                edit.Click += (_, _) => _session.EditMenu(menu);
                card.Children.Add(edit);
            }
        }
        else
        {
            var fields = _session.Catalog.Fields(press.Action);
            var editor = new SettingsEditor(fields, press.Settings);
            void AddFields(StackPanel to, IEnumerable<SettingField> some)
            {
                foreach (var field in some)
                    to.Children.Add(FieldEditor(editor, field, v => _session.SetExtraSettings(control, row, v)));
            }
            // Its look comes from "Name and icon" below; it has no key of its own to draw.
            var main = fields.Where(f => !f.IsLook && !f.Advanced).ToList();
            if (_session.Catalog.Registry.Get(press.Action) is null)
                Section(null).Children.Add(Note(T("The app that added this was removed. It works again once you allow the app.", "Die App dazu wurde entfernt. Es geht wieder, sobald du die App zulässt.")));
            if (main.Count > 0)
                AddFields(Section(null), main);
            if (fields.Any(f => f.Advanced && !f.IsLook))
                AddFields(Folded("more", T("More options", "Weitere Optionen")), fields.Where(f => f.Advanced && !f.IsLook));

            var face = Folded("extra", T("Name and icon", "Name und Symbol"), _session.HasScreen(control) ? T("The key shows them for a second when this runs.", "Die Taste zeigt sie eine Sekunde lang, wenn es läuft.") : T("A note on your screen shows them when this runs.", "Ein Hinweis am Bildschirm zeigt sie, wenn es läuft."));
            var look = new SettingsEditor(_session.Catalog.ExtraFields, System.Text.Json.JsonSerializer.SerializeToElement(new { label = press.Label, color = press.Color, icon = press.Icon }));
            foreach (var field in _session.Catalog.ExtraFields)
                face.Children.Add(FieldEditor(look, field, v => _session.SetExtraFace(control, row, v)));
        }
        AddFooter((T("Change action", "Aktion ändern"), "ChangeExtra", () => _session.OpenRow(row, choose: true)), (T($"Remove {name}", $"{name} entfernen"), "RemoveExtra", () => _session.RemoveExtra(control, row)));
    }

    /// <summary>Says that an integration is off and what that means here, with a way to turn it on. Nothing if <paramref name="id"/> is null.</summary>
    private void AddOffNote(string? id, string means)
    {
        if (id is null)
            return;
        var name = _session.IntegrationName(id);
        var on = Ui.Link(T($"Turn {name} on", $"{name} einschalten"), "TurnOn");
        on.Margin = new Thickness(-8, 0, 0, -4);
        on.Click += (_, _) => _session.TurnOn(id);
        Section(null).Children.Add(new Border
        {
            Name = "OffNote", Background = Ui.AmberSoft, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10),
            Child = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = T($"{name} is turned off, so {means}. All settings are kept.", $"{name} ist ausgeschaltet, deshalb {means}. Alle Einstellungen bleiben erhalten."), FontSize = 12.5, LineHeight = 18, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap }, on } },
        });
    }

    private void AddFooter(params (string Text, string Name, Action Run)[] links)
    {
        var line = new WrapPanel { Margin = new Thickness(-10, 0, 0, -6) };
        foreach (var (text, name, run) in links)
        {
            var button = Ui.Button(text, "ghost");
            button.Name = name;
            button.Padding = new Thickness(10, 5);
            button.Click += (_, _) => run();
            line.Children.Add(button);
        }
        Section(null).Children.Add(line);
    }

    /// <summary>How the press works and what it costs, in the row itself.</summary>
    private Border Explain(DeckControl control, ControlRow row)
    {
        var (noun, slot, presses) = (Noun(control), _session.SlotOf(control), _session.Presses);
        var atOnce = slot?.PressAtOnce == true || slot?.Extras.Any() != true && _session.OwnExtraOf(control) is not null;
        var hasDouble = slot?.Double is not null || _session.OwnExtraOf(control) is not null;
        var text = row == ControlRow.Double
            ? T($"Press the {noun} twice within {Seconds(presses.DoubleWindow)}. ", $"Drück {noun} zweimal innerhalb von {Seconds(presses.DoubleWindow)}. ") + (atOnce ? T("A double press runs the normal press too.", "Doppelt drücken führt auch das normale Drücken aus.")
                : T($"The normal press then runs {Seconds(presses.DoubleWindow)} later, because Dockhand waits for a second one.", $"Das normale Drücken läuft dann {Seconds(presses.DoubleWindow)} später, weil Dockhand auf ein zweites wartet."))
            : _session.OnPad ? T("A pad's shortcut doesn't say when you let go, so a long press can't work here. A double press can.", "Das Tastenkürzel eines Pads verrät nicht, wann du loslässt, deshalb geht lang drücken hier nicht. Doppelt drücken geht.")
            : T($"Hold the {noun} for {Seconds(presses.LongHold)}. ", $"Halte {noun} für {Seconds(presses.LongHold)}. ") + (atOnce ? T("A long press runs the normal press too.", "Lang drücken führt auch das normale Drücken aus.") : hasDouble ? T("Let go sooner for a normal press.", "Lass früher los für ein normales Drücken.") : T("The normal press then runs when you let go.", "Das normale Drücken läuft dann beim Loslassen."))
                + T(" Doesn't work on extra macro pads.", " Geht nicht auf zusätzlichen Makro-Pads.");
        var timing = Ui.Link(T("Change timing", "Zeiten ändern"), "ChangeTiming");
        timing.Margin = new Thickness(-8, 0, 0, -4);
        timing.Click += (_, _) => _session.EditDeckStyle(DeckScreen.Presses);
        return new Border
        {
            Name = "HowItWorks", Background = Ui.Hint, CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10),
            Child = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = text, FontSize = 12.5, LineHeight = 18, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap }, timing } },
        };
    }

    /// <summary>The usual actions and the menus, right in the row. A click uses one.</summary>
    private void BuildPicker(DeckControl control, ControlRow row)
    {
        var card = Section(null);
        var tiles = new WrapPanel { Name = "ExtraPicker", ItemWidth = 78 };
        void Tile(string id, string text, byte[] png, string? tip, Action pick)
        {
            var tile = Ui.Button("", "ghost", tip);
            tile.Name = "Pick_" + id;
            tile.Padding = new Thickness(2, 6);
            tile.HorizontalAlignment = HorizontalAlignment.Stretch;
            tile.HorizontalContentAlignment = HorizontalAlignment.Center;
            tile.VerticalAlignment = VerticalAlignment.Top;
            tile.Content = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(10), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center, Child = new Image { Source = new Bitmap(new MemoryStream(png)) } },
                    new TextBlock { Text = text, FontSize = 11.5, Foreground = Ui.Text, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis },
                },
            };
            Avalonia.Automation.AutomationProperties.SetName(tile, text);
            tile.Click += (_, _) => pick();
            tiles.Children.Add(tile);
        }
        foreach (var action in CommonExtras.Select(_session.Catalog.Registry.Get).OfType<DeckActionRegistration>().Where(a => _session.WhyNotExtra(a.Id) is null))
            Tile(action.Id, action.DisplayName, Icon(new ExtraPress { Action = action.Id }), action.Description, () => _session.AssignExtra(control, row, action.Id));
        var actions = new StackPanel { Spacing = 12, Children = { tiles, Note(T("The tiles under the deck have all actions. Click one there, or drag it here.", "Die Kacheln unter dem Deck enthalten alle Aktionen. Klick dort auf eine oder zieh sie hierher.")) } };
        var menus = new StackPanel { Name = "MenuPicker", Spacing = 2, IsVisible = false, Children = { new TextBlock { Text = T("Open which menu?", "Welches Menü öffnen?"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) } } };
        void ShowMenus(bool show) => (actions.IsVisible, menus.IsVisible) = (!show, show);
        // One tile for all menus: otherwise they outnumber the actions.
        if (_session.OfferedMenus.Count > 0)
            Tile("menu", T("Open a menu\u2026", "Menü öffnen…"), IconPainter.RenderPreviewPng(c =>
            {
                c.Surface();
                c.Icon("list", KeyCanvas.Center, KeyCanvas.Center, 76, SkiaSharp.SKColor.Parse("#f59e0b"));
            }), T("Pick one of your menus", "Wähl eines deiner Menüs"), () => ShowMenus(true));
        foreach (var menu in _session.OfferedMenus)
        {
            var pick = Ui.Button("", "ghost", T("A press opens this menu", "Ein Druck öffnet dieses Menü"));
            pick.Name = "Pick_menu_" + menu;
            pick.HorizontalAlignment = HorizontalAlignment.Stretch;
            pick.HorizontalContentAlignment = HorizontalAlignment.Left;
            pick.Padding = new Thickness(6, 5);
            pick.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children =
                {
                    new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(7), ClipToBounds = true, Child = new Image { Source = new Bitmap(new MemoryStream(Icon(new ExtraPress { Menu = menu }))) } },
                    new TextBlock { Text = menu, VerticalAlignment = VerticalAlignment.Center },
                },
            };
            Avalonia.Automation.AutomationProperties.SetName(pick, menu);
            pick.Click += (_, _) => _session.SetExtraMenu(control, row, menu);
            menus.Children.Add(pick);
        }
        var back = Ui.Button(T("Back to the actions", "Zurück zu den Aktionen"), "ghost");
        back.Name = "BackToActions";
        back.Margin = new Thickness(-4, 4, 0, 0);
        back.Click += (_, _) => ShowMenus(false);
        menus.Children.Add(back);
        card.Children.Add(actions);
        card.Children.Add(menus);
    }

    /// <summary>Timing of double and long presses, and what the deck shows of them.</summary>
    private void BuildPressTiming()
    {
        var card = Section(null, T("You add them on a key, button or knob.", "Du fügst sie bei einer Taste, einem Knopf oder einem Regler hinzu."));
        void Slide(string label, string name, int min, int max, Func<PressSettings, int> get, Func<PressSettings, int, PressSettings> set)
        {
            var value = new TextBlock { Text = Seconds(get(_session.Presses)), Foreground = Ui.Dim, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right };
            var slider = new Slider { Name = name, Minimum = min, Maximum = max, Value = get(_session.Presses), TickFrequency = 50, IsSnapToTickEnabled = true, Margin = new Thickness(0, -6) };
            slider.ValueChanged += (_, e) =>
            {
                var ms = (int)Math.Round(e.NewValue / 50) * 50;
                value.Text = Seconds(ms);
                if (!_building)
                    _session.SetPresses(set(_session.Presses, ms));
            };
            card.Children.Add(new Panel { Children = { new TextBlock { Text = label, FontWeight = FontWeight.Medium, FontSize = 13 }, value } });
            card.Children.Add(slider);
        }
        Slide(T("Time for the second press", "Zeit für den zweiten Druck"), "DoubleMs", PressSettings.MinDoubleMs, PressSettings.MaxDoubleMs, p => p.DoubleWindow, (p, ms) => p with { DoubleMs = ms });
        Slide(T("Hold for a long press", "Haltezeit für langes Drücken"), "LongMs", PressSettings.MinLongMs, PressSettings.MaxLongMs, p => p.LongHold, (p, ms) => p with { LongMs = ms });
        void Switch(string label, string name, Func<PressSettings, bool> get, Func<PressSettings, bool, PressSettings> set)
        {
            var toggle = new ToggleSwitch { Name = name, IsChecked = get(_session.Presses) };
            toggle.IsCheckedChanged += (_, _) =>
            {
                if (!_building)
                    _session.SetPresses(set(_session.Presses, toggle.IsChecked == true));
            };
            card.Children.Add(Field(label, toggle, null));
        }
        Switch(T("Mark keys that have more presses", "Tasten markieren, die mehr können"), "PressMarks", p => p.Marks, (p, on) => p with { Marks = on });
        Switch(T("Fill a frame while you hold a key", "Beim Halten einer Taste einen Rahmen füllen"), "PressProgress", p => p.Progress, (p, on) => p with { Progress = on });
        Switch(T("Show what a double or long press ran", "Zeigen, was doppelt oder lang drücken ausgeführt hat"), "PressRan", p => p.ShowRan, (p, on) => p with { ShowRan = on });
    }
}
