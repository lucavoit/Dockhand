using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Dockhand.Device;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>
/// The "Group" section of a key: merge it with neighbours into one display, and set what the group shows.
/// Self-contained: it only needs <see cref="Inspector.BuildGroup"/> called for a display key.
/// </summary>
internal sealed partial class Inspector
{
    private static (string Mode, string Label)[] IndicatorModes =>
        [(GroupLayouts.Off, T("No", "Nein")), (GroupLayouts.IconOnly, T("Icon", "Symbol")), (GroupLayouts.TextOnly, T("Text", "Text")), (GroupLayouts.Both, T("Both", "Beides"))];

    private void BuildGroup(DeckControl control)
    {
        if (control.Type != ControlType.Key || _session.OnPad)
            return;
        if (_session.GroupOf(control.Index) is not { } group)
        {
            BuildNewGroup(control);
            return;
        }

        var (columns, rows) = (group.Columns, group.Rows);
        var card = Section(T($"Group of {group.Count} keys ({columns} \u00D7 {rows})", $"Gruppe aus {group.Count} Tasten ({columns} × {rows})"),
            group.TakesPart ? T("These keys show one picture together. You choose what a press does.", "Diese Tasten zeigen zusammen ein Bild. Du bestimmst, was ein Druck tut.") : T("These keys show one picture together. Each key still does its own action.", "Diese Tasten zeigen zusammen ein Bild. Jede Taste behält ihre eigene Aktion."));
        var (pictures, open) = (group.Pictures, _session.PictureAt(group));
        if (pictures.Count > 1)
        {
            card.Children.Add(PictureRows(group, pictures, open));
            BuildAddPicture(card, group, pictures.Count);
        }
        var fields = SettingsSchema.ForSettings(typeof(GroupOptions));
        var editor = new SettingsEditor(fields, JsonSerializer.SerializeToElement<GroupOptions>(group.Showing(open), ProfileJson.Options));
        foreach (var field in fields)
        {
            if (field.Key == "text" && pictures[open].Show != GroupOptions.TextKind || field.Key == "image" && pictures[open].Show != GroupOptions.ImageKind)
                continue;
            if (field.Key == "gap") // the first one about the whole group
                AddFitting();
            if (field.Key == "layout")
            {
                // Only the layouts made for this picture and size; with one there is nothing to choose.
                var fitting = GroupLayouts.For(pictures[open].Show, columns, rows).ToList();
                if (fitting.Count > 1)
                    card.Children.Add(FieldEditor(editor, field with { Choices = [.. fitting.Select(l => l.Id)], Names = fitting.ToDictionary(l => l.Id, l => l.Label).Append(new("", T("The usual one", "Die übliche"))).ToDictionary() }, Save));
                continue;
            }
            if (field.Key is "gap" or "plain")
                continue; // below, with what few people change
            if (field.Key == "indicator")
            {
                card.Children.Add(Field(field.Label, Choice(T("Signs", "Zeichen"), IndicatorModes, group.Indicator, mode => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    editor.Set("indicator", mode);
                    Save(editor.ToElement());
                    Rebuild(); // what depends on it comes or goes
                })), null));
                continue;
            }
            card.Children.Add(FieldEditor(editor, field, Save));
        }
        void Save(JsonElement? v) => _session.SetPictureOptions(group, open, v);

        void AddFitting()
        {
            BuildGroupPress(card, control, group, open);
            if (pictures.Count > 1)
                BuildGroupTurning(card, control, group, pictures);
            else
                BuildAddPicture(card, group, pictures.Count);
        }

        var more = Folded("group", T("More about this group", "Mehr zu dieser Gruppe"));
        if (_session.SelectedSlot is { } slot && (slot.Action.Length > 0 || slot.Menu is not null))
        {
            var items = new List<string> { T($"As the group ({Label(group.Indicator)})", $"Wie die Gruppe ({Label(group.Indicator)})") };
            items.AddRange(IndicatorModes.Select(m => m.Label));
            var combo = new ComboBox
            {
                Name = "KeySign", ItemsSource = items,
                SelectedIndex = slot.Indicator is null ? 0 : 1 + Array.FindIndex(IndicatorModes, m => m.Mode == slot.Indicator),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            combo.SelectionChanged += (_, _) =>
            {
                if (!_building)
                    _session.SetIndicator(control, combo.SelectedIndex <= 0 ? null : IndicatorModes[combo.SelectedIndex - 1].Mode);
            };
            more.Children.Add(Field(T($"What {Heading(control).ToLowerInvariant()} shows", $"Was {Heading(control)} zeigt"), combo, T("Only for this key.", "Nur für diese Taste.")));
        }
        foreach (var field in fields.Where(f => f.Key is "plain" or "gap"))
            more.Children.Add(FieldEditor(editor, field, Save));

        var ungroup = Ui.Button(T("Ungroup", "Gruppe auflösen"), "ghost", T("Show the keys on their own again. Their actions stay.", "Zeigt die Tasten wieder einzeln. Ihre Aktionen bleiben."));
        ungroup.Click += (_, _) => _session.RemoveGroup(group);
        card.Children.Add(ungroup);

        static string Label(string mode) => IndicatorModes.First(m => m.Mode == mode).Label is var label && German ? label : label.ToLowerInvariant();
    }

    private void BuildNewGroup(DeckControl control)
    {
        var card = Folded("group-keys", T("Merge with neighbours", "Mit Nachbarn verbinden"), T("One bigger display over several keys. Each key keeps its own action.", "Eine größere Anzeige über mehrere Tasten. Jede Taste behält ihre eigene Aktion."));
        var sizes = new (int Columns, int Rows, string Label)[] { (2, 1, T("2 wide", "2 breit")), (3, 1, T("3 wide", "3 breit")), (1, 2, T("2 tall", "2 hoch")), (2, 2, "2 \u00D7 2"), (3, 2, T("All six", "Alle sechs")) };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (columns, rows, label) in sizes)
        {
            if (!_session.CanGroup(control.Index, columns, rows))
                continue;
            var button = Ui.Button(label, "quiet", T("This key and those to the right and below", "Diese Taste und die rechts und darunter"));
            button.Margin = new Thickness(0, 0, 8, 8);
            button.Name = $"Group_{columns}x{rows}";
            button.Click += (_, _) => _session.CreateGroup(control.Index, columns, rows);
            row.Children.Add(button);
        }
        if (row.Children.Count > 0)
            card.Children.Add(row);
        if (row.Children.Count < sizes.Length)
            card.Children.Add(Note(row.Children.Count == 0 ? T("Nothing fits from this key. Select the key at the top left of where the display should be.", "Von dieser Taste aus passt nichts. Wähl die Taste links oben, wo die Anzeige beginnen soll.") : T("For more sizes, select the key at the top left of where the display should be.", "Für andere Größen wähl die Taste links oben, wo die Anzeige beginnen soll.")));
    }
}
