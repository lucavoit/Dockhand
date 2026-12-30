using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Connect;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>What Dockhand shares with Feierabend. The same three switches are in Feierabend, and there is only one of each.</summary>
internal sealed partial class SettingsPanel
{
    private const string FeierabendPage = "https://github.com/otterwerk/feierabend/releases";

    private DispatcherTimer? _togetherTimer;

    private void AddTogether()
    {
        var card = Section(T("Dockmar and Helpmut", "Dockmar und Helpmut"));
        _ = FillTogetherAsync(card);
        // Feierabend can be started or closed while this is open.
        _togetherTimer?.Stop();
        var timer = _togetherTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => _ = FillTogetherAsync(card);
        card.AttachedToVisualTree += (_, _) => timer.Start();
        card.DetachedFromVisualTree += (_, _) => timer.Stop();
    }

    private async Task FillTogetherAsync(StackPanel card)
    {
        var info = await _session.TogetherAsync();
        Dispatcher.UIThread.Post(() =>
        {
            if (_session.IsClosed || Equals(card.Tag, (info, true)))
                return;
            card.Tag = (info, true);
            card.Children.RemoveRange(1, card.Children.Count - 1); // the heading stays
            var on = info?.Online == true;
            var pair = new OtterPair(Otter.Dockmar, Otter.Helpmut) { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, -26, 0, 0), Opacity = on ? 1 : 0.45 };
            Grid.SetColumn(pair, 1);
            var state = new TextBlock
            {
                Name = "TogetherState", Text = on ? T("● Connected", "● Verbunden") : T("Not running", "Läuft nicht"), FontSize = 12.5, FontWeight = FontWeight.SemiBold, Foreground = on ? Ui.Ok : Ui.Dim,
            };
            var what = new TextBlock
            {
                Text = T("Dockhand and Feierabend help each other: their otters go on visits.", "Dockhand und Feierabend helfen einander: Ihre Otter besuchen sich."),
                Foreground = Ui.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
            };
            card.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { new StackPanel { Spacing = 4, Children = { state, what } }, pair } });
            if (!on)
            {
                card.Children.Add(new TextBlock
                {
                    Name = "TogetherWhy", TextWrapping = TextWrapping.Wrap, Foreground = Ui.Text, FontSize = 13,
                    Text = T("Feierabend isn't running. It is a small work time tracker, and Helpmut's home. He can tell Dockmar when your day ends.", "Feierabend läuft nicht. Das ist eine kleine Zeiterfassung und Helpmuts Zuhause. Er kann Dockmar sagen, wann dein Tag endet."),
                });
                var get = Ui.Button(T("Get Feierabend", "Feierabend holen"), "ghost", FeierabendPage);
                get.Name = "GetFeierabend";
                get.HorizontalAlignment = HorizontalAlignment.Left;
                get.Click += (_, _) => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(FeierabendPage));
                card.Children.Add(get);
            }
            var links = info?.Links ?? new TogetherLinks();
            card.Children.Add(Row(TogetherLinks.EndName, T("Helpmut tells when your day ends", "Helpmut sagt, wann dein Tag endet"), T("The “Way home” and “Right now” keys plan with it.", "Die Tasten „Heimweg“ und „Gerade jetzt“ planen damit."), links.End, on));
            card.Children.Add(Row(TogetherLinks.RideName, T("Dockmar brings your ride home", "Dockmar bringt deine Fahrt nach Hause"), T("Feierabend shows it under your day.", "Feierabend zeigt sie unter deinem Tag."), links.Ride, on));
            card.Children.Add(Row(TogetherLinks.HeliName, T("The otters visit each other", "Die Otter besuchen einander"), T("Off: each stays at home.", "Aus: Jeder bleibt zu Hause."), links.Heli, on));
        });
    }

    private Grid Row(string name, string title, string about, bool isOn, bool enabled)
    {
        var toggle = new ToggleSwitch { Name = "Link_" + name, IsChecked = isOn, IsEnabled = enabled, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, -6, -8, -6) };
        AutomationProperties.SetName(toggle, title);
        toggle.IsCheckedChanged += (_, _) => _ = _session.SetLinkAsync(name, toggle.IsChecked == true);
        var text = new StackPanel
        {
            Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = title, Foreground = Ui.Text, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = about, Foreground = Ui.Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap },
            },
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Opacity = enabled ? 1 : 0.45, Margin = new Thickness(0, 2), Children = { text, toggle } };
        Grid.SetColumn(toggle, 1);
        return row;
    }
}
