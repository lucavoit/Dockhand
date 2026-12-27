using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using Dockhand.Core.Connect;
using Dockhand.Device;

namespace Dockhand.Editor;

/// <summary>The Integrations page: a switch for each built-in one and for each connected app.</summary>
internal sealed partial class SettingsPanel
{
    private void BuildIntegrations(Profile profile)
    {
        var builtIn = Section("Built in", "Turn off what you don't use. Its actions, menus and Glance cards disappear, and it stops connecting. Turn it on again and everything is back.");
        foreach (var integration in _session.Integrations.BuiltIn)
            builtIn.Children.Add(SwitchRow(integration.Id, integration.Name, integration.About, IconBadge(integration), null));

        var list = Section("Apps on this PC", "Other programs can offer keys for your deck too. An app that is off keeps its permission, and its keys do nothing. The keys of an app you remove stay where they are.");
        list.Children.Add(new TextBlock { Text = "Asking Dockhand\u2026", Foreground = Ui.Dim });
        _ = FillAppsAsync(list);
        SectionCard<ConnectSettings>("Let apps connect",
            "You find their keys under the app's own name, next to the other actions.",
            profile.Connect, (p, v) => p.Connect = v, v => v.IsDefault);
    }

    private static Border IconBadge(Integration integration)
    {
        var color = new Color(255, integration.Color.Red, integration.Color.Green, integration.Color.Blue);
        var icon = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(Dockhand.Core.Rendering.KeyRenderer.RenderPreviewPng(c =>
        {
            c.Canvas.Clear(SkiaSharp.SKColors.Transparent);
            c.Icon(integration.Icon, 72, 72, 130, integration.Color);
        })));
        return new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(color, 0.14),
            Child = new Image { Source = icon, Width = 19, Height = 19 },
        };
    }

    /// <summary>An integration with its switch. <paramref name="extra"/> stands before the switch.</summary>
    private Grid SwitchRow(string id, string name, string about, Avalonia.Controls.Control badge, Avalonia.Controls.Control? extra)
    {
        var title = new TextBlock { Text = name, Foreground = Ui.Text, FontWeight = FontWeight.SemiBold };
        var status = new TextBlock { Name = "Status_" + id, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var toggle = new ToggleSwitch { Name = "Switch_" + id, OnContent = "", OffContent = "", MinWidth = 0, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, -6, -8, -6) };
        Avalonia.Automation.AutomationProperties.SetName(toggle, name);
        void Refresh()
        {
            var off = _session.Integrations.IsOff(id);
            var uses = _session.UsesOf(id).Count;
            var before = _building;
            _building = true;
            toggle.IsChecked = !off;
            _building = before;
            badge.Opacity = title.Opacity = off ? 0.45 : 1;
            status.Foreground = off ? Ui.Amber : Ui.Dim;
            status.Text = off ? uses == 0 ? "Off" : $"Off. {Places(uses)} {(uses == 1 ? "does" : "do")} nothing until you turn it on."
                : uses == 0 ? about : $"{about} Used in {Places(uses)}.";
        }
        Refresh();
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_building)
                return;
            var on = toggle.IsChecked == true;
            // Not from inside the switch's own event.
            Dispatcher.UIThread.Post(async () =>
            {
                if (on)
                    _session.TurnOn(id);
                else
                    await AskTurnOffAsync(id, name);
                Refresh();
            });
        };
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0), Children = { title, status } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(0, 2) };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(toggle, 3);
        row.Children.Add(badge);
        row.Children.Add(text);
        row.Children.Add(toggle);
        if (extra is not null)
        {
            Grid.SetColumn(extra, 2);
            extra.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(extra);
        }
        return row;
    }

    private static string Places(int count) => count == 1 ? "1 place" : $"{count} places";

    /// <summary>Turns it off; asks first what happens to the controls that use it, if any do.</summary>
    private async Task AskTurnOffAsync(string id, string name)
    {
        var uses = _session.UsesOf(id);
        var choice = TurnOffChoice.Keep;
        if (uses.Count > 0 && TopLevel.GetTopLevel(_panel) is Window window)
        {
            var pages = _session.Document.Profile.Pages;
            choice = await new TurnOffDialog(name, [.. uses.Select(u => (u.Page, pages[u.Page].Pad is null ? Heading(u.Control) : EditorSession.PadName(u.Control)))])
                .ShowDialog<TurnOffChoice>(window);
        }
        if (choice != TurnOffChoice.Cancel)
            _session.TurnOff(id, remove: choice == TurnOffChoice.Remove);
    }

    private async Task FillAppsAsync(StackPanel list)
    {
        var apps = await _session.ConnectedAppsAsync();
        Dispatcher.UIThread.Post(() =>
        {
            if (_session.IsClosed)
                return;
            list.Children.RemoveRange(1, list.Children.Count - 1); // the heading stays
            var files = _session.Catalog.ConnectedApps;
            if (apps is null)
            {
                foreach (var file in files)
                    list.Children.Add(SwitchRow(Integrations.OfApp(file.Id), file.Name, $"{file.Actions.Count} action{(file.Actions.Count == 1 ? "" : "s")}.", Shelf.Badge(file, 34), null));
                list.Children.Add(new TextBlock
                {
                    Text = files.Count == 0 ? "Dockhand is not running, so its allowed apps can't be shown. Start it and open this page again."
                        : "Dockhand is not running, so apps can't be removed now. Start it and open this page again.",
                    Foreground = Ui.Amber, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                });
                return;
            }
            if (apps.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = "No app is allowed to connect yet. When one asks, a window shows what it wants.", Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap });
                return;
            }
            foreach (var app in apps)
                list.Children.Add(AppRow(app, files.FirstOrDefault(f => string.Equals(f.Id, app.App, StringComparison.OrdinalIgnoreCase)), list));
        });
    }

    private Grid AppRow(ConnectAppInfo app, ConnectAppFile? file, StackPanel list)
    {
        var remove = Ui.Button("Remove", "ghost", "Take away this app's permission");
        remove.Name = "Remove_" + app.App;
        var armed = false;
        remove.Click += async (_, _) =>
        {
            if (!armed)
            {
                armed = true; // a second click confirms
                remove.Content = "Click again to remove";
                return;
            }
            remove.IsEnabled = false;
            var revoked = await _session.RevokeAppAsync(app.App);
            if (_session.IsClosed)
                return;
            if (revoked)
                _session.TurnOn(Integrations.OfApp(app.App)); // allowed again later, it starts afresh
            list.Children.RemoveRange(1, list.Children.Count - 1);
            list.Children.Add(new TextBlock { Text = "Asking Dockhand\u2026", Foreground = Ui.Dim });
            await FillAppsAsync(list);
        };
        return SwitchRow(Integrations.OfApp(app.App), app.Name, $"{(app.Online ? "Connected" : "Not running")}, {app.Actions} action{(app.Actions == 1 ? "" : "s")}.",
            file is null ? new Border { Width = 34 } : Shelf.Badge(file, 34), remove);
    }
}
