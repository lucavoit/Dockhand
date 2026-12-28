using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Actions;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The field for settings with a search, e.g. a stop among all of a country.</summary>
internal abstract partial class FormPanel
{
    /// <summary>Wait for the end of a word before asking the service.</summary>
    internal static TimeSpan SearchDelay { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// A text box with its results below. Only a click on a result, or Enter for the first one, changes the
    /// setting; leaving the box puts the picked name back. An empty box clears the setting.
    /// </summary>
    private StackPanel SearchInput(SettingsEditor editor, SettingField field, ISettingSearch search, Action<System.Text.Json.JsonElement?> commit)
    {
        string Picked() => editor.Get(field.Key)?["name"]?.ToString() ?? "";
        var box = new TextBox { Name = "Search_" + field.Key, Text = Picked(), PlaceholderText = search.Hint };
        var results = new StackPanel { Name = "Results_" + field.Key, Spacing = 1, IsVisible = false };
        var status = new TextBlock { FontSize = 12, Foreground = Ui.Faint, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        IReadOnlyList<SearchResult> found = [];
        CancellationTokenSource? running = null;

        void Say(string? text, bool problem = false)
        {
            status.Text = text;
            status.IsVisible = text is not null;
            status.Foreground = problem ? MainWindow.Warn : Ui.Faint;
        }
        void Finish()
        {
            running?.Cancel();
            running = null;
            found = [];
            results.Children.Clear();
            results.IsVisible = false;
            Say(null);
            box.Text = Picked();
        }
        void Pick(SearchResult result)
        {
            editor.Set(field.Key, result.Value);
            Finish();
            commit(editor.ToElement());
        }
        async Task FindAsync(string text)
        {
            running?.Cancel();
            var mine = running = new CancellationTokenSource();
            try
            {
                await Task.Delay(SearchDelay, mine.Token);
                Say(T("Searching\u2026", "Sucht…"));
                var answer = await search.FindAsync(text, key => editor.Get(key)?.ToString(), mine.Token);
                if (mine.IsCancellationRequested)
                    return;
                found = answer;
                Say(found.Count == 0 ? T("Nothing found.", "Nichts gefunden.") : null);
                results.Children.Clear();
                foreach (var result in found)
                {
                    var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                    line.Children.Add(new TextBlock { Text = result.Name, Foreground = Ui.Text });
                    if (result.Detail is { Length: > 0 } detail && !result.Name.Contains(detail, StringComparison.OrdinalIgnoreCase))
                        line.Children.Add(new TextBlock { Text = detail, Foreground = Ui.Faint });
                    var button = Ui.Button("", "ghost");
                    button.Content = line;
                    button.HorizontalAlignment = HorizontalAlignment.Stretch;
                    button.HorizontalContentAlignment = HorizontalAlignment.Left;
                    button.Padding = new Avalonia.Thickness(8, 5);
                    button.Click += (_, _) => Pick(result);
                    results.Children.Add(button);
                }
                results.IsVisible = found.Count > 0;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!mine.IsCancellationRequested)
                    Say(ex.GetBaseException().Message, problem: true);
            }
        }
        box.TextChanged += (_, _) =>
        {
            var text = (box.Text ?? "").Trim();
            if (_building || text == Picked())
                return;
            if (text.Length == 0)
            {
                editor.Set(field.Key, null);
                Finish();
                commit(editor.ToElement());
            }
            else if (text.Length >= 3)
                _ = FindAsync(text);
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && found.Count > 0)
                Pick(found[0]);
            else if (e.Key == Key.Escape)
                Finish();
            else
                return;
            e.Handled = true;
        };
        // A service that needs a key asks for it here first; which one depends on the picked source.
        var account = new ContentControl { Name = "Account_" + field.Key, IsVisible = false };
        ISettingAccount? shown = null;
        void ShowAccount()
        {
            var needed = search.Account(key => editor.Get(key)?.ToString());
            if (needed != shown)
            {
                shown = needed;
                account.Content = needed is null ? null : AccountView(needed);
            }
            account.IsVisible = needed is not null;
            box.IsEnabled = needed is not { Connected: false };
        }
        StackPanel AccountView(ISettingAccount needed)
        {
            var change = Ui.Button(T("Change key", "Schlüssel ändern"), "ghost");
            change.Name = "ChangeKey";
            StackPanel form = null!;
            form = TokenForm(needed, Say, () =>
            {
                Say(null);
                (form.IsVisible, change.IsVisible, box.IsEnabled) = (false, true, true);
                return Task.CompletedTask;
            });
            (form.IsVisible, change.IsVisible) = (!needed.Connected, needed.Connected);
            change.Click += (_, _) => form.IsVisible = !form.IsVisible;
            return new StackPanel { Spacing = 5, Children = { form, change } };
        }
        ShowAccount();
        editor.Changed += ShowAccount;
        // Not at once: the focus leaves the box before a result gets its click.
        var stack = new StackPanel { Spacing = 5, Children = { box, results, status, account } };
        stack.LostFocus += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (!stack.IsKeyboardFocusWithin && !results.IsPointerOver)
                Finish();
        }, DispatcherPriority.Background);
        return stack;
    }
}
