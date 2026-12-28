using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>A key group's pictures: which ones take turns, how, and what a press does while each one shows.</summary>
internal sealed partial class Inspector
{
    private static (string Show, string Name, string Icon)[] GroupKinds =>
    [
        (GroupOptions.ClockKind, T("Clock", "Uhr"), "clock"), (GroupOptions.MediaKind, T("Current song", "Aktueller Song"), "music"), (GroupOptions.StatsKind, T("PC stats", "PC-Werte"), "cpu"),
        (GroupOptions.TextKind, T("Text", "Text"), "type"), (GroupOptions.ImageKind, T("Picture", "Bild"), "image"), (GroupOptions.AppKind, T("Connected app", "Verbundene App"), "app-window"),
    ];

    private StackPanel PictureRows(KeyGroup group, IReadOnlyList<GroupPicture> pictures, int open)
    {
        var rows = new StackPanel { Spacing = 4, Name = "GroupPictures" };
        for (var i = 0; i < pictures.Count; i++)
        {
            var (at, picture) = (i, pictures[i]);
            var kind = GroupKinds.FirstOrDefault(k => k.Show == picture.Show, (Show: picture.Show, Name: picture.Show, Icon: "image"));
            var texts = new StackPanel
            {
                Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Children = { new TextBlock { Text = kind.Name, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Ui.Text }, Note(PressSummary(picture, group.Count)) },
            };
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            line.Children.Add(new ContentControl { Content = IconView(kind.Icon, 18), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(texts, 1);
            line.Children.Add(texts);
            var name = Ui.Button("", "ghost", T("Shows this picture here, with its settings below", "Zeigt dieses Bild hier, mit seinen Einstellungen darunter"));
            (name.Name, name.Content, name.HorizontalAlignment, name.HorizontalContentAlignment) = ($"Picture_{i}", line, HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
            Avalonia.Automation.AutomationProperties.SetName(name, kind.Name);
            name.Click += (_, _) => _session.OpenPicture(group, at);

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
            row.Children.Add(name);
            Tool("chevron-up", $"PictureUp_{i}", T($"Move {kind.Name} up", $"{kind.Name} nach oben"), at > 0, () => _session.MovePicture(group, at, at - 1), 1);
            Tool("chevron-down", $"PictureDown_{i}", T($"Move {kind.Name} down", $"{kind.Name} nach unten"), at < pictures.Count - 1, () => _session.MovePicture(group, at, at + 1), 2);
            Tool("x", $"PictureRemove_{i}", T($"Remove {kind.Name}", $"{kind.Name} entfernen"), true, () => _session.RemovePicture(group, at), 3);
            rows.Children.Add(new Border { Child = row, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5), BorderBrush = at == open ? Ui.AmberLine : Ui.LineSoft, Background = Ui.Surface });

            void Tool(string icon, string id, string tip, bool enabled, Action click, int column)
            {
                var button = Ui.Button("", "ghost", tip);
                (button.Name, button.Content, button.IsEnabled, button.Padding) = (id, IconView(icon, 15), enabled, new Thickness(7, 8));
                Avalonia.Automation.AutomationProperties.SetName(button, tip);
                button.Click += (_, _) => click();
                Grid.SetColumn(button, column);
                row.Children.Add(button);
            }
        }
        return rows;
    }

    private string PressSummary(GroupPicture picture, int keys) => picture.Press switch
    {
        GroupPicture.One when picture.ActionOf(0) is { } action => string.IsNullOrEmpty(action.Title) ? ActionName(action.Action) : action.Title,
        GroupPicture.Each when Enumerable.Range(0, keys).Any(i => picture.ActionOf(i) is not null) => T("One action per key", "Eine Aktion pro Taste"),
        _ => T("The keys' own actions", "Die eigenen Aktionen der Tasten"),
    };

    private void BuildAddPicture(StackPanel card, KeyGroup group, int count)
    {
        if (count >= KeyCarousel.MaxItems)
        {
            card.Children.Add(Note(T($"A group holds {KeyCarousel.MaxItems} pictures at most.", $"Eine Gruppe fasst höchstens {KeyCarousel.MaxItems} Bilder.")));
            return;
        }
        var add = new ComboBox { Name = "AddPicture", PlaceholderText = T("Add a picture\u2026", "Bild hinzufügen…"), ItemsSource = GroupKinds.Select(k => k.Name).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch };
        add.SelectionChanged += (_, _) =>
        {
            if (_building || add.SelectedIndex < 0)
                return;
            var show = GroupKinds[add.SelectedIndex].Show;
            Dispatcher.UIThread.Post(() => _session.AddPicture(group, show)); // not from inside the event: it replaces this list
        };
        card.Children.Add(count > 1 ? add : Field(T("Take turns", "Abwechseln"), add, T("With a second picture, the group takes turns showing them.", "Mit einem zweiten Bild zeigt die Gruppe sie abwechselnd.")));
    }

    // ---- presses ----

    /// <summary>Something a press can do, as the lists here offer it: an action, sometimes with settings already made.</summary>
    private sealed record PressChoice(string Name, Slot? Slot, string? MediaKey = null);

    private List<PressChoice> PressChoices(bool own)
    {
        static Slot Media(string key) => new() { Action = "media.key", Settings = JsonSerializer.SerializeToElement(new { key }) };
        return
        [
            .. own ? [new PressChoice(T("The key's own action", "Die eigene Aktion der Taste"), null)] : Array.Empty<PressChoice>(),
            new(T("Play or pause", "Wiedergabe oder Pause"), Media("playPause"), "playPause"), new(T("Next song", "Nächster Song"), Media("next"), "next"), new(T("Previous song", "Vorheriger Song"), Media("previous"), "previous"),
            new(T("Task Manager", "Task-Manager"), EditorSession.TaskManager()),
            .. _session.Catalog.ForMenus.Where(a => _session.WhyNotExtra(a.Id) is null).Select(a => new PressChoice(a.DisplayName, new Slot { Action = a.Id })),
        ];
    }

    private static int IndexOf(List<PressChoice> choices, Slot? slot)
    {
        if (slot is null)
            return choices.FindIndex(c => c.Slot is null);
        var key = slot.Settings is { ValueKind: JsonValueKind.Object } s && s.TryGetProperty("key", out var k) ? k.ToString() : null;
        var ready = choices.FindIndex(c => slot.Action == "media.key" ? c.MediaKey == key && key is not null : slot.Title is { Length: > 0 } && c.Slot?.Title == slot.Title && c.Slot.Action == slot.Action);
        return ready >= 0 ? ready : choices.FindIndex(c => c.Slot is { Title: null, Settings: null } other && other.Action == slot.Action);
    }

    private void BuildGroupPress(StackPanel card, DeckControl control, KeyGroup group, int at)
    {
        var picture = group.Pictures[at];
        card.Children.Add(Dropdown(T("A press does", "Beim Drücken"), "GroupPress",
            [("", T("The keys' own actions", "Die eigenen Aktionen der Tasten")), (GroupPicture.One, T("One action, on every key", "Eine Aktion, auf jeder Taste")), (GroupPicture.Each, T("One action per key", "Eine Aktion pro Taste"))], picture.Press ?? "",
            press => _session.ChangePicture(group, at, p => p.Press = press.Length == 0 ? null : press),
            group.More is { Count: > 0 } ? T("While this picture shows. Double and long presses stay as they are.", "Solange dieses Bild zu sehen ist. Doppelt und lang drücken bleiben, wie sie sind.") : null));
        if (picture.Press is not (GroupPicture.One or GroupPicture.Each))
            return;
        var each = picture.Press == GroupPicture.Each;
        var choices = PressChoices(own: each);
        var settings = false;
        for (var i = 0; i < (each ? group.Count : 1); i++)
        {
            var cell = i;
            var slot = picture.ActionOf(cell);
            var key = DeckControl.Key(group.KeyAt(cell % group.Columns, cell / group.Columns, EditorSession.DeckColumns));
            var chosenAt = IndexOf(choices, slot);
            card.Children.Add(Dropdown(each ? Heading(key) : T("Action", "Aktion"), $"GroupAction_{cell}", choices.Select((c, n) => (n, c.Name)), chosenAt, n => Set(cell, choices[n].Slot is { } chosen ? EditorSession.Clone(chosen) : null)));
            if (slot is null || (chosenAt >= 0 && choices[chosenAt].Slot?.Settings is not null))
                continue; // nothing left to set
            settings = true;
            if (!each || key == control)
                card.Children.Add(KeyForm(slot, (edit, field) =>
                {
                    if (_session.GroupOf(control.Index)?.Pictures.ElementAtOrDefault(at)?.ActionOf(cell) is not { } now)
                        return;
                    var copy = EditorSession.Clone(now);
                    edit(copy);
                    Set(cell, copy, $"{field} {cell}");
                }));
        }
        if (each && settings)
            card.Children.Add(Note(T("Select a key on the left to change the settings of its action.", "Wähl links eine Taste, um die Einstellungen ihrer Aktion zu ändern.")));

        void Set(int cell, Slot? slot, string? field = null) => _session.ChangePicture(group, at, p =>
        {
            List<Slot?> actions = [.. p.Actions ?? []];
            while (actions.Count <= cell)
                actions.Add(null);
            actions[cell] = slot;
            p.Actions = actions.Any(a => a is not null) ? actions : null;
        }, field);
    }

    private void BuildGroupTurning(StackPanel card, DeckControl control, KeyGroup group, IReadOnlyList<GroupPicture> pictures)
    {
        var turning = group.Carousel ?? new GroupCarousel();
        card.Children.Add(Dropdown(T("Next one after", "Nächstes nach"), "GroupSeconds",
            new[] { 3, 6, 10, 15, 30, 60 }.Append(turning.Seconds).Where(s => s > 0).Distinct().Order().Append(0).Select(s => (s, s == 0 ? T("Only by hand", "Nur von Hand") : s == 1 ? T("1 second", "1 Sekunde") : T($"{s} seconds", $"{s} Sekunden"))), Math.Max(0, turning.Seconds),
            seconds => _session.ChangeTurning(group, c => c.Seconds = seconds), T("After a press it stays for at least 10 seconds.", "Nach einem Druck bleibt es mindestens 10 Sekunden.")));
        var other = turning.Turn == KeyCarousel.ByKnob && _session.TurnedByKnob is { } first && _session.GroupOf(first.Index) != group ? first : (DeckControl?)null;
        card.Children.Add(Dropdown(T("By hand with", "Von Hand mit"), "GroupTurn",
            [(KeyCarousel.ByKnob, T("The big knob", "Dem großen Regler")), (KeyCarousel.ByHolding, T("A long press", "Langem Drücken")), (KeyCarousel.ByNothing, T("Nothing", "Nichts"))], turning.Turn,
            turn => _session.ChangeTurning(group, c => c.Turn = turn),
            other is { } taken ? T($"On this page the big knob already turns the carousel on {Heading(taken).ToLowerInvariant()}.", $"Auf dieser Seite schaltet der große Regler schon das Karussell auf {Heading(taken)} weiter.")
                : turning.Turn == KeyCarousel.ByKnob ? T("On this page, turning the big knob then does nothing else. Pressing it works as usual.", "Auf dieser Seite tut der große Regler beim Drehen dann nichts anderes. Drücken geht wie gewohnt.")
                : turning.Turn == KeyCarousel.ByHolding ? T("Hold any key of the group to see the next one. A normal press then runs when you let go.", "Halte eine Taste der Gruppe, um das nächste zu sehen. Ein normaler Druck läuft dann beim Loslassen.") : null));
        if (pictures.All(p => p.Show != GroupOptions.MediaKind))
            return;
        var songs = new ToggleSwitch { Name = "GroupSongs", IsChecked = turning.Songs, OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
        songs.IsCheckedChanged += (_, _) =>
        {
            if (!_building)
                _session.ChangeTurning(group, c => c.Songs = songs.IsChecked == true);
        };
        card.Children.Add(Field(T("Show a new song when it starts", "Neuen Song zeigen, wenn er beginnt"), songs, T("For 10 seconds, whatever shows at the moment.", "Für 10 Sekunden, egal was gerade zu sehen ist.")));
    }
}
