using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

internal enum TurnOffChoice { Cancel, Keep, Remove }

/// <summary>Asks what happens to the keys of an integration that is about to be turned off.</summary>
internal sealed class TurnOffDialog : Window
{
    private const int MaxPages = 6;

    public TurnOffDialog(string name, IReadOnlyList<(string Page, string Control)> uses)
    {
        Title = T($"Turn {name} off?", $"{name} ausschalten?");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        Background = Ui.Bg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var places = new StackPanel { Name = "TurnOffUses", Spacing = 6 };
        var pages = uses.GroupBy(u => u.Page).ToList();
        foreach (var page in pages.Take(MaxPages))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*") };
            var where = new TextBlock { Text = string.Join(", ", page.Select(u => u.Control)), Foreground = Ui.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(where, 1);
            row.Children.Add(new TextBlock { Text = page.Key, Foreground = Ui.Dim, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) });
            row.Children.Add(where);
            places.Children.Add(row);
        }
        if (pages.Count > MaxPages)
            places.Children.Add(new TextBlock { Text = T($"and {pages.Count - MaxPages} more pages", $"und {pages.Count - MaxPages} weitere Seiten"), Foreground = Ui.Dim, FontSize = 13 });

        Button Choice(string id, string kind, string text, string about, TurnOffChoice choice)
        {
            var button = Ui.Button("", kind);
            button.Name = id;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(14, 10);
            button.Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 14 },
                    new TextBlock { Text = about, FontSize = 12, FontWeight = FontWeight.Normal, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 },
                },
            };
            Avalonia.Automation.AutomationProperties.SetName(button, text);
            button.Click += (_, _) => Close(choice);
            return button;
        }
        var cancel = Ui.Button(T("Cancel", "Abbrechen"), "ghost");
        cancel.Name = "CancelOff";
        cancel.IsCancel = true;
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        cancel.Click += (_, _) => Close(TurnOffChoice.Cancel);
        Content = new StackPanel
        {
            Margin = new Thickness(22, 20), Spacing = 14,
            Children =
            {
                new TextBlock { Text = T($"Turn {name} off?", $"{name} ausschalten?"), FontSize = 20, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont, Foreground = Ui.Text },
                new TextBlock { Text = uses.Count == 1 ? T("It is used in one place:", "Es wird an einer Stelle verwendet:") : T($"It is used in {uses.Count} places:", $"Es wird an {uses.Count} Stellen verwendet:"), Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap },
                new ScrollViewer { MaxHeight = 170, Content = places },
                Choice("KeepDimmed", "primary", T("Keep them, dimmed", "Behalten, abgedunkelt"), T($"They do nothing until you turn {name} on again.", $"Sie tun nichts, bis du {name} wieder einschaltest."), TurnOffChoice.Keep),
                Choice("RemoveUses", "quiet", T("Remove them", "Entfernen"), T("Takes it off your keys, buttons and knobs. Undo brings everything back.", "Nimmt es von deinen Tasten, Knöpfen und Reglern. Rückgängig holt alles zurück."), TurnOffChoice.Remove),
                cancel,
            },
        };
    }
}
