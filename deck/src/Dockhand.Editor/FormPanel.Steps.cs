using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Dockhand.Core.Actions;
using Dockhand.Core.Configuration;
using Control = Avalonia.Controls.Control;

namespace Dockhand.Editor;

/// <summary>Inputs that spare you codes: a color to click, a program that is open, a password to save, actions to line up.</summary>
internal abstract partial class FormPanel
{
    /// <summary>The usual colors to click, any other one from a picker, and a way back to none.</summary>
    private static WrapPanel ColorInput(SettingField field, string current, Action<string?> apply)
    {
        var row = new WrapPanel { ItemSpacing = 5, LineSpacing = 5 };
        var any = Ui.Button("", "bare", "Pick any color");
        any.Name = "PickColor_" + field.Key;
        any.Padding = new Thickness(0);
        var presets = new List<(string Hex, Border Dot)>();
        var clear = Ui.Button("", "ghost", "Back to the usual color");
        clear.Name = "ClearColor_" + field.Key;
        clear.Content = IconView("x", 13);
        clear.Padding = new Thickness(5);
        clear.VerticalAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(clear, field.Label + ": back to the usual one");
        void Show()
        {
            var set = Color.TryParse(current, out var color);
            any.Content = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(8), BorderBrush = Brush.Parse("#334059"), BorderThickness = new Thickness(1),
                Background = set ? new SolidColorBrush(color) : Ui.Raised, Child = set ? null : IconView("palette", 15, Ui.Dim),
            };
            Avalonia.Automation.AutomationProperties.SetName(any, set ? $"{field.Label}: {current}" : $"{field.Label}: the usual one");
            foreach (var (hex, dot) in presets)
                dot.BorderBrush = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Brush.Parse("#33FFFFFF");
            clear.IsVisible = set;
        }
        void Pick(string color)
        {
            current = color;
            apply(color);
            Show();
        }
        var flyout = new Flyout { Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft };
        flyout.Opening += (_, _) =>
        {
            var picker = new ColorPicker(current.Length > 0 ? current : Swatches[0].Hex, field.Label);
            picker.Picked += Pick;
            flyout.Content = picker;
        };
        any.Flyout = flyout;
        row.Children.Add(any);
        foreach (var (hex, name) in Swatches)
        {
            var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Brush.Parse(hex), BorderThickness = new Thickness(2) };
            var preset = Ui.Button("", "bare", name);
            preset.Name = $"Color_{field.Key}_{name}";
            preset.Content = dot;
            preset.Padding = new Thickness(3);
            preset.VerticalAlignment = VerticalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(preset, $"{field.Label}: {name}");
            preset.Click += (_, _) => Pick(hex);
            presets.Add((hex, dot));
            row.Children.Add(preset);
        }
        clear.Click += (_, _) => Pick("");
        row.Children.Add(clear);
        Show();
        return row;
    }

    /// <summary>A program's name, typed or picked from the programs that are open.</summary>
    private static Grid ProgramInput(SettingField field, string current, Action<string?> apply)
    {
        var box = new TextBox { Name = "Field_" + field.Key, Text = current, PlaceholderText = field.Example };
        box.TextChanged += (_, _) => apply(box.Text);
        Avalonia.Automation.AutomationProperties.SetName(box, field.Label);
        var choose = Ui.Button("Choose\u2026", "ghost", "One of the programs that are open now");
        choose.Name = "Choose_" + field.Key;
        choose.Foreground = Ui.Amber;
        var list = new MenuFlyout { Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedRight };
        list.Opening += (_, _) =>
        {
            list.Items.Clear();
            foreach (var program in EditorSession.OpenPrograms())
            {
                var item = new MenuItem { Header = program };
                item.Click += (_, _) => box.Text = program;
                list.Items.Add(item);
            }
            if (list.Items.Count == 0)
                list.Items.Add(new MenuItem { Header = "No programs are open", IsEnabled = false });
        };
        choose.Flyout = list;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,4,Auto"), Name = "Program_" + field.Key };
        Grid.SetColumn(choose, 2);
        row.Children.Add(box);
        row.Children.Add(choose);
        return row;
    }

    /// <summary>The name of a password, and a field that keeps the password itself in the PC's own store, never in the profile.</summary>
    private StackPanel SecretInput(SettingField field, string current, Action<string?> apply)
    {
        var store = _session.Catalog.Secrets;
        var name = new TextBox { Name = "Field_" + field.Key, Text = current, PlaceholderText = field.Example };
        Avalonia.Automation.AutomationProperties.SetName(name, field.Label);
        var password = new TextBox { Name = "Password_" + field.Key, PasswordChar = '\u2022' };
        Avalonia.Automation.AutomationProperties.SetName(password, "Password");
        var save = Ui.Button("Save", "primary");
        save.Name = "SavePassword";
        var status = new TextBlock { Name = "PasswordStatus", FontSize = 12, TextWrapping = TextWrapping.Wrap };
        string Name() => (name.Text ?? "").Trim();
        void Say(string text, IBrush color) => (status.Text, status.Foreground) = (text, color);
        bool IsOwn() => ActionCatalogView.OwnSecrets.Contains(Name(), StringComparer.OrdinalIgnoreCase);
        void Show()
        {
            var saved = false;
            try
            {
                saved = Name().Length > 0 && !IsOwn() && store.Get(Name()) is { Length: > 0 };
            }
            catch (Exception ex)
            {
                Say($"Couldn't look it up: {ex.Message}", Ui.Error);
                return;
            }
            password.PlaceholderText = saved ? "Type a new one to replace it" : "The password";
            if (IsOwn())
                Say("Dockhand uses this name itself. Pick another one.", Ui.Error);
            else if (saved)
                Say("\u2713 Saved on this PC by Windows, not in your Dockhand profile.", Ui.Ok);
            else
                Say(Name().Length == 0 ? "Give it a name and save the password. Windows keeps it on this PC, never in your Dockhand profile." : "Not saved on this PC yet. Until then, a press does nothing.", Ui.Amber);
        }
        void Save()
        {
            if (IsOwn())
                return;
            if (Name().Length == 0 || string.IsNullOrEmpty(password.Text))
            {
                Say(Name().Length == 0 ? "Give it a name first." : "Type the password first.", Ui.Amber);
                (Name().Length == 0 ? name : password).Focus();
                return;
            }
            try
            {
                store.Set(Name(), password.Text);
                password.Text = "";
                Show();
            }
            catch (Exception ex)
            {
                Say($"Couldn't save it: {ex.Message}", Ui.Error);
            }
        }
        name.TextChanged += (_, _) =>
        {
            apply(IsOwn() ? "" : Name());
            Show();
        };
        save.Click += (_, _) => Save();
        password.KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Enter)
                return;
            e.Handled = true;
            Save();
        };
        Show();
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        Grid.SetColumn(save, 2);
        line.Children.Add(password);
        line.Children.Add(save);
        return new StackPanel { Name = "Secret_" + field.Key, Spacing = 7, Children = { name, line, status } };
    }

    private static readonly (int Ms, string Name)[] Waits = [(0, "Goes on at once"), (100, "Waits 0.1 seconds"), (250, "Waits a quarter of a second"), (500, "Waits half a second"), (1000, "Waits 1 second"), (2000, "Waits 2 seconds"), (5000, "Waits 5 seconds")];

    /// <summary>
    /// Actions that run one after the other, or a single one: picked from a list, sorted with arrows, and each with
    /// the form it has on a key.
    /// </summary>
    private StackPanel StepsInput(SettingsEditor editor, SettingField field, Action<JsonElement?> commit)
    {
        var several = field.Default is { ValueKind: JsonValueKind.Array };
        var rows = new StackPanel { Name = "Steps_" + field.Key, Spacing = 4 };
        var open = -1;
        List<JsonObject> Read() => editor.Get(field.Key) switch
        {
            JsonArray all => [.. all.OfType<JsonObject>().Select(o => o.DeepClone().AsObject())],
            JsonObject one when IdOf(one).Length > 0 => [one.DeepClone().AsObject()],
            _ => [],
        };
        static string IdOf(JsonObject step) => step["action"]?.ToString() ?? "";
        void Write(List<JsonObject> steps)
        {
            editor.Set(field.Key, steps.Count == 0 ? null : several ? new JsonArray([.. steps.Select(s => s.DeepClone())]) : steps[0]);
            commit(editor.ToElement());
        }
        void Change(Action<List<JsonObject>> edit)
        {
            var steps = Read();
            edit(steps);
            Write(steps);
            Show();
        }
        Button Small(string icon, string name, string tip, bool enabled, Action run)
        {
            var button = Ui.Button("", "ghost", tip);
            button.Name = name;
            button.Content = IconView(icon, 14);
            button.Padding = new Thickness(6);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.IsEnabled = enabled;
            button.Opacity = enabled ? 1 : 0.35;
            Avalonia.Automation.AutomationProperties.SetName(button, tip);
            button.Click += (_, _) => run();
            return button;
        }

        void Show()
        {
            rows.Children.Clear();
            var steps = Read();
            for (var i = 0; i < steps.Count; i++)
            {
                var (index, step) = (i, steps[i]);
                var slot = new Slot { Action = IdOf(step), Settings = step["settings"] is JsonObject set ? JsonSerializer.SerializeToElement(set) : null };
                var head = Ui.Button("", "ghost", "Change its settings");
                head.Name = $"Step_{field.Key}_{index}";
                head.HorizontalAlignment = HorizontalAlignment.Stretch;
                head.HorizontalContentAlignment = HorizontalAlignment.Left;
                head.Padding = new Thickness(6, 5);
                head.Content = StepView(slot, several ? index + 1 : null);
                head.Click += (_, _) =>
                {
                    open = open == index ? -1 : index;
                    Show();
                };
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
                row.Children.Add(head);
                void Put(Control control, int column)
                {
                    Grid.SetColumn(control, column);
                    row.Children.Add(control);
                }
                void Swap(int to)
                {
                    open = open == index ? to : open == to ? index : open;
                    Change(l => (l[index], l[to]) = (l[to], l[index]));
                }
                if (several && steps.Count > 1)
                {
                    Put(Small("chevron-up", $"StepUp_{index}", "Move up", index > 0, () => Swap(index - 1)), 1);
                    Put(Small("chevron-down", $"StepDown_{index}", "Move down", index < steps.Count - 1, () => Swap(index + 1)), 2);
                }
                Put(Small("x", $"StepRemove_{field.Key}_{index}", "Remove", true, () =>
                {
                    open = -1;
                    Change(l => l.RemoveAt(index));
                }), 3);
                rows.Children.Add(row);
                if (open == index)
                    rows.Children.Add(StepForm(slot, index, steps.Count, head));
            }
            if (several || steps.Count == 0)
                rows.Children.Add(AddStep());
        }

        Border StepForm(Slot slot, int index, int count, Button head)
        {
            var form = new StackPanel { Spacing = 14, Name = "StepForm" };
            var fields = _session.Catalog.Fields(slot.Action);
            var own = new SettingsEditor(fields, slot.Settings);
            Avalonia.Controls.Control Editor(SettingField f) => FieldEditor(own, f, values =>
            {
                var steps = Read();
                steps[index]["settings"] = values is { } v ? JsonNode.Parse(v.GetRawText()) : null;
                Write(steps);
                head.Content = StepView(new Slot { Action = slot.Action, Settings = values }, several ? index + 1 : null);
            });
            foreach (var f in fields.Where(f => !f.IsLook && !f.Advanced))
                form.Children.Add(Editor(f));
            if (several && index < count - 1)
            {
                var now = (int?)Read()[index]["delayMs"] ?? 0;
                var waits = Waits.Any(w => w.Ms == now) ? Waits.ToList() : [.. Waits, (now, $"Waits {now / 1000.0:0.##} seconds")];
                var wait = new ComboBox { Name = "StepWait", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = waits.Select(w => w.Name).ToList(), SelectedIndex = waits.FindIndex(w => w.Ms == now) };
                wait.SelectionChanged += (_, _) =>
                {
                    if (_building || wait.SelectedIndex < 0)
                        return;
                    var steps = Read();
                    steps[index]["delayMs"] = waits[wait.SelectedIndex].Ms;
                    Write(steps);
                };
                form.Children.Add(Field("Before the next action", wait, null));
            }
            AddRare(form, "step-more", [.. fields.Where(f => !f.IsLook && f.Advanced)], Editor);
            if (form.Children.Count == 0)
                form.Children.Add(new TextBlock { Text = "Nothing to set up here.", Foreground = Ui.Dim, FontSize = 12 });
            return new Border { Child = form, Padding = new Thickness(10, 12), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(10), Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
        }

        ComboBox AddStep()
        {
            var actions = _session.Catalog.ForMenus.Where(a => a.Id != "deck.multi" && _session.WhyNotExtra(a.Id) is null).ToList();
            var add = new ComboBox
            {
                Name = "AddStep_" + field.Key, HorizontalAlignment = HorizontalAlignment.Stretch,
                PlaceholderText = several ? "Add an action\u2026" : "Choose an action\u2026", ItemsSource = actions.Select(a => a.DisplayName).ToList(),
            };
            add.SelectionChanged += (_, _) =>
            {
                if (_building || add.SelectedIndex < 0)
                    return;
                var id = actions[add.SelectedIndex].Id;
                // Not from inside the selection event.
                Dispatcher.UIThread.Post(() =>
                {
                    open = Read().Count;
                    Change(l => l.Add(new JsonObject { ["action"] = id }));
                });
            };
            return add;
        }

        Show();
        return rows;
    }

    private StackPanel StepView(Slot step, int? number)
    {
        var (face, kind) = _session.Catalog.FaceOf(step, null, _session.Document.Profile);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (number is { } n)
            row.Children.Add(new TextBlock { Text = $"{n}", Foreground = Ui.Faint, FontSize = 12, MinWidth = 12, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new Image { Source = new Bitmap(new MemoryStream(_session.Catalog.EntryIcon(face))), Width = 20, Height = 20, VerticalAlignment = VerticalAlignment.Center });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = face.Label, Foreground = Ui.Text, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 } } };
        if (!string.Equals(kind, face.Label, StringComparison.OrdinalIgnoreCase))
            text.Children.Add(new TextBlock { Text = kind, Foreground = Ui.Faint, FontSize = 11.5 });
        row.Children.Add(text);
        return row;
    }
}
