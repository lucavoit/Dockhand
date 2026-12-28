using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Text.Json.Nodes;
using Dockhand.Core.Actions;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>A list of choices to sort with arrows and switch on or off. The topmost comes first.</summary>
internal static class OrderInput
{
    public static Control For(SettingField field, JsonNode? value, Action<JsonNode> change)
    {
        // Choices that the profile doesn't know yet come last.
        var saved = (value ?? (field.Default is { } d ? JsonNode.Parse(d.GetRawText()) : null)) is JsonArray list ? list.Select(n => n?.ToString() ?? "").ToList() : [];
        var order = saved.Where(s => field.Choices.Contains(s.TrimStart('-'))).DistinctBy(s => s.TrimStart('-')).ToList();
        order.AddRange(field.Choices.Where(c => !order.Any(s => s.TrimStart('-') == c)));

        var rows = new StackPanel { Name = "Order_" + field.Key, Spacing = 4 };
        void Save() => change(new JsonArray([.. order.Select(s => (JsonNode)JsonValue.Create(s)!)]));
        void Fill(string? focus = null)
        {
            rows.Children.Clear();
            for (var i = 0; i < order.Count; i++)
                rows.Children.Add(Row(i));
            if (focus is not null)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => rows.Children.OfType<Border>().Select(b => b.Child).OfType<Grid>().SelectMany(g => g.Children).OfType<StackPanel>()
                    .SelectMany(p => p.Children).OfType<Button>().FirstOrDefault(b => b.Name == focus && b.IsEnabled)?.Focus());
        }

        Border Row(int index)
        {
            var (id, on) = (order[index].TrimStart('-'), !order[index].StartsWith('-'));
            var name = field.NameOf(id);
            Button Move(int by, string icon, string label)
            {
                var button = Ui.Button("", "ghost", label);
                button.Name = (by < 0 ? "Up_" : "Down_") + id;
                button.Content = FormPanel.IconView(icon, 15, Ui.Dim);
                button.Padding = new Thickness(5, 1);
                button.IsEnabled = index + by >= 0 && index + by < order.Count;
                button.Opacity = button.IsEnabled ? 1 : 0.3;
                AutomationProperties.SetName(button, label);
                button.Click += (_, _) =>
                {
                    (order[index], order[index + by]) = (order[index + by], order[index]);
                    Fill(button.Name);
                    Save();
                };
                return button;
            }
            var title = new TextBlock { Text = name, FontWeight = FontWeight.SemiBold, Foreground = Ui.Text };
            var note = new TextBlock { Text = field.Notes.GetValueOrDefault(id), FontSize = 12, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap };
            var text = new StackPanel { Spacing = 1, Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = on ? 1 : 0.5, Children = { title, note } };
            var toggle = new ToggleSwitch { Name = "Order_" + id, IsChecked = on, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, -6, -8, -6) };
            AutomationProperties.SetName(toggle, name);
            toggle.IsCheckedChanged += (_, _) =>
            {
                order[index] = (toggle.IsChecked == true ? "" : "-") + id;
                text.Opacity = toggle.IsChecked == true ? 1 : 0.5;
                Save();
            };
            var moves = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Move(-1, "chevron-up", T($"Move “{name}” up", $"„{name}“ hinauf")), Move(1, "chevron-down", T($"Move “{name}” down", $"„{name}“ hinunter")) } };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { moves, text, toggle } };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(toggle, 2);
            return new Border { Background = Ui.Raised, CornerRadius = new CornerRadius(9), Padding = new Thickness(4, 5, 10, 5), Child = grid };
        }
        Fill();
        return rows;
    }
}
