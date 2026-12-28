using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Dockhand.Actions.Glance;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The cards of a Glance menu: the grips sort, a click opens a card's name and settings, the eye hides it.</summary>
internal sealed partial class Inspector
{
    private void BuildCards(string name)
    {
        var kinds = _session.Catalog.CardKinds;
        var offered = kinds.Where(k => !_session.Integrations.IsCardOff(k.Id)).ToList();
        var card = Section(T("Cards", "Karten"), T("This menu only shows things. A kind of card can be there more than once, e.g. for two routes.", "Dieses Menü zeigt nur etwas an. Eine Kartenart kann mehrmals vorkommen, etwa für zwei Strecken."));
        var rows = new StackPanel { Spacing = 4, Name = "GlanceCards" };
        var hint = SortHint(T("Drag the grips to sort. Click a card to name it and set it up, or its eye to hide it.", "Zieh an den Griffen, um zu sortieren. Klick auf eine Karte, um sie zu benennen und einzurichten, oder auf ihr Auge, um sie auszublenden."));
        var add = new ComboBox { Name = "AddCard", PlaceholderText = T("Add a card\u2026", "Karte hinzufügen…"), HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = offered.Select(k => k.Name).ToList() };
        ToolTip.SetTip(add, string.Join('\n', offered.Select(k => $"{k.Name}: {k.Description}")));

        List<MenuCard> Cards() => [.. _session.MenuOf(name)?.Cards ?? GlanceMenu.Starters];
        void Save(List<MenuCard> cards, string? field = null) => _session.ChangeMenu(name, m => m with { Cards = cards }, field);
        void Change(Action<List<MenuCard>> edit)
        {
            var cards = Cards();
            var open = cards.ElementAtOrDefault(_openEntry?.Index ?? -1);
            edit(cards);
            _openEntry = open is not null && cards.FindIndex(c => ReferenceEquals(c, open)) is >= 0 and var at ? new EntryPlace(at) : null; // it stays open when it moves
            Save(cards);
            Show();
        }
        void Show()
        {
            var building = _building;
            _building = true;
            rows.Children.Clear();
            var cards = Cards();
            for (var i = 0; i < cards.Count; i++)
            {
                var (index, item) = (i, cards[i]);
                var kind = kinds.FirstOrDefault(k => k.Id == item.Show);
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
                var head = Ui.Button("", "ghost", T("Change this card's name and settings", "Name und Einstellungen dieser Karte ändern"));
                head.Name = $"Card_{index}";
                head.HorizontalAlignment = HorizontalAlignment.Stretch;
                head.HorizontalContentAlignment = HorizontalAlignment.Left;
                head.Padding = new Thickness(6, 5);
                head.Content = CardView(item, kind);
                head.Click += (_, _) =>
                {
                    _openEntry = _openEntry?.Index == index ? null : new EntryPlace(index);
                    Show();
                };
                var hide = Ui.Button("", "ghost", item.Hidden ? T("Show in the menu", "Im Menü zeigen") : T("Hide from the menu", "Im Menü ausblenden"));
                hide.Name = $"HideCard_{index}";
                hide.Content = IconView(item.Hidden ? "eye-off" : "eye", 16);
                hide.Padding = new Thickness(8, 6);
                hide.VerticalAlignment = VerticalAlignment.Center;
                hide.Click += (_, _) =>
                {
                    var now = Cards();
                    now[index] = now[index] with { Hidden = !now[index].Hidden };
                    Save(now);
                    Show();
                };
                var remove = Ui.Button("\u2715", "ghost", T("Remove", "Entfernen"));
                remove.Name = $"RemoveCard_{index}";
                remove.Padding = new Thickness(9, 4);
                remove.VerticalAlignment = VerticalAlignment.Center;
                remove.Click += (_, _) => Change(l => l.RemoveAt(index));
                row.Children.Add(Grip(name, index, rows, step =>
                {
                    var to = index + step;
                    if (to < 0 || to >= Cards().Count)
                        return null;
                    Change(l => (l[index], l[to]) = (l[to], l[index]));
                    return to;
                }));
                Grid.SetColumn(head, 1);
                Grid.SetColumn(hide, 2);
                Grid.SetColumn(remove, 3);
                row.Children.Add(head);
                row.Children.Add(hide);
                row.Children.Add(remove);
                rows.Children.Add(row);
                if (index == _openEntry?.Index && kind is not null)
                    rows.Children.Add(CardForm(index, item, kind, head));
            }
            _building = building;
        }
        Border CardForm(int index, MenuCard item, GlanceCardKind kind, Button head)
        {
            var form = new StackPanel { Spacing = 14, Name = "CardForm" };
            void Set(Func<MenuCard, MenuCard> edit)
            {
                var now = Cards();
                if (index >= now.Count)
                    return;
                now[index] = edit(now[index]);
                Save(now, $"card {index}");
                head.Content = CardView(now[index], kind);
            }
            var label = new TextBox { Name = "CardName", Text = item.Name ?? "", PlaceholderText = kind.Name };
            label.TextChanged += (_, _) =>
            {
                var value = string.IsNullOrWhiteSpace(label.Text) ? null : label.Text;
                if (!_building && value != Cards().ElementAtOrDefault(index)?.Name)
                    Set(c => c with { Name = value });
            };
            form.Children.Add(Field(T("Name", "Name"), label, null));
            var fields = SettingsSchema.ForSettings(kind.SettingsType);
            var editor = new SettingsEditor(fields, item.Settings);
            foreach (var field in fields.OrderBy(f => f.Advanced ? 1 : 0))
                form.Children.Add(FieldEditor(editor, field, v => Set(c => c with { Settings = v })));
            return new Border { Child = form, Padding = new Thickness(8, 12), Margin = new Thickness(0, 0, 0, 8), CornerRadius = new CornerRadius(10), Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
        }
        add.SelectionChanged += (_, _) =>
        {
            if (_building || add.SelectedIndex < 0)
                return;
            var kind = offered[add.SelectedIndex];
            // Not from inside the selection event.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                add.SelectedIndex = -1;
                var cards = Cards();
                cards.Add(new MenuCard(kind.Id));
                _openEntry = new EntryPlace(cards.Count - 1);
                Save(cards);
                Show();
            });
        };
        (_entryRows, _entryHint, _showEntries) = (rows, hint, Show);
        _moveEntry = (from, to) => Change(l => Move(l, from, to));
        Show();
        card.Children.Add(rows);
        card.Children.Add(hint);
        card.Children.Add(add);
    }

    private StackPanel CardView(MenuCard card, GlanceCardKind? kind)
    {
        var off = _session.Integrations.OfCard(card.Show) is { } id && _session.Integrations.IsOff(id) ? _session.IntegrationName(id) : null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Opacity = card.Hidden || off is not null ? 0.45 : 1 };
        if (kind is not null)
            row.Children.Add(Ui.EntryPicture(_session.Catalog.EntryIcon(new ActionFace(kind.Name, kind.Color, ActionFaces.IconOf(kind.Icon, kind.Color)))));
        var text = new StackPanel();
        var type = kind?.Name ?? card.Show;
        text.Children.Add(new TextBlock { Text = card.Name ?? type, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190 });
        if (off is not null)
            text.Children.Add(new TextBlock { Text = T($"Left out, {off} is off", $"Ausgelassen, {off} ist aus"), Foreground = Ui.Faint, FontSize = 11.5 });
        else if (kind is null || card.Name is not null && card.Name != type)
            text.Children.Add(new TextBlock { Text = kind is null ? T("Not available now", "Gerade nicht verfügbar") : type, Foreground = Ui.Faint, FontSize = 11.5 });
        row.Children.Add(text);
        return row;
    }
}
