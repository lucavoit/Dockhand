using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Dockhand.Core.Actions;
using KeyCanvas = Dockhand.Core.Rendering.KeyCanvas;
using IconLibrary = Dockhand.Core.Rendering.IconLibrary;
using Avalonia.Controls.Primitives;
using Avalonia.Platform.Storage;
using Dockhand.Device;
using DeckControl = Dockhand.Device.Control;
using Dockhand.Core.Configuration;
using Dockhand.Core.Remote;
using Dockhand.Core.Runtime;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>A scrolling form made of cards: what the inspector and the settings window share.</summary>
internal abstract partial class FormPanel : UserControl
{
    private static (string Hex, string Name)[] Swatches =>
        [("#f59e0b", T("Amber", "Bernstein")), ("#38bdf8", T("Blue", "Blau")), ("#34d399", T("Green", "Grün")), ("#a78bfa", T("Violet", "Violett")), ("#ef4444", T("Red", "Rot")), ("#f472b6", T("Pink", "Rosa")), ("#e5e7eb", T("White", "Weiß")), ("#64748b", T("Gray", "Grau"))];

    protected readonly EditorSession _session;
    protected readonly StackPanel _panel = new() { Spacing = 14, Margin = new Thickness(22, 22, 22, 28) };

    /// <summary>True while the form is filled, when controls raise change events that aren't edits.</summary>
    protected bool _building;

    protected FormPanel(EditorSession session)
    {
        _session = session;
        Content = new ScrollViewer { Content = _panel };
    }

    /// <summary>Fills the form again after a control changed several settings at once.</summary>
    protected virtual void Reload()
    {
    }

    protected void AddHeading(string title, string kind)
    {
        var head = new StackPanel { Spacing = 2, Margin = new Thickness(2, 0, 0, 4) };
        head.Children.Add(Ui.Label(kind));
        head.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont });
        _panel.Children.Add(head);
    }

    /// <summary>While set, sections go into this open row instead of getting cards of their own.</summary>
    protected StackPanel? _into;

    private void AddCard(Avalonia.Controls.Control content)
    {
        if (_into is null)
            _panel.Children.Add(Ui.CardOf(content));
        else
            _into.Children.Add(content);
    }

    /// <summary>Adds a card to the panel and returns the stack to put its fields in.</summary>
    protected StackPanel Section(string? title, string? note = null)
    {
        var inner = new StackPanel { Spacing = 12 };
        if (title is not null || note is not null)
        {
            var head = new StackPanel { Spacing = 3, Margin = new Thickness(0, 0, 0, 2) };
            if (title is not null)
                head.Children.Add(Ui.Label(title));
            if (note is not null)
                head.Children.Add(new TextBlock { Text = note, Foreground = Ui.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            inner.Children.Add(head);
        }
        AddCard(inner);
        return inner;
    }

    protected Avalonia.Controls.Control FieldEditor(SettingsEditor editor, SettingField field, Action<System.Text.Json.JsonElement?> commit)
    {
        if (field.Shared is { } group)
        {
            // Kept in one place for all that use it. Only this field is written, so that forms don't undo each other.
            var own = editor = new SettingsEditor([field], _session.SharedValues(group));
            commit = _ => _session.SetShared(group, field.Key, own.Get(field.Key));
        }
        var error = new TextBlock { Foreground = MainWindow.Warn, FontSize = 12, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        void Apply(string? text)
        {
            // Controls can echo their initial value after the form is built; only real edits count.
            if (_building || (text ?? "") == editor.GetText(field))
                return;
            var message = editor.SetText(field, text);
            error.Text = message ?? "";
            error.IsVisible = message is not null;
            if (message is null)
                commit(editor.ToElement());
        }

        Avalonia.Controls.Control input;
        switch (field.Kind)
        {
            case SettingKind.Text or SettingKind.List when field.Format == SettingFormat.Shortcut:
                input = ShortcutInput(editor.GetText(field), several: field.Kind == SettingKind.List, Apply);
                break;
            case SettingKind.Text when field.Format is SettingFormat.Folder or SettingFormat.File:
                input = PathInput(field, editor.GetText(field), Apply);
                break;
            case SettingKind.Text when field.Format == SettingFormat.Program:
                input = ProgramInput(field, editor.GetText(field), Apply);
                break;
            case SettingKind.Text when field.Format == SettingFormat.Secret:
                input = SecretInput(field, editor.GetText(field), Apply);
                break;
            case SettingKind.Json when field.Format == SettingFormat.Steps:
                input = StepsInput(editor, field, commit);
                break;
            case SettingKind.Toggle:
                var toggle = new ToggleSwitch { IsChecked = editor.GetBool(field), OnContent = T("On", "Ein"), OffContent = T("Off", "Aus") };
                toggle.IsCheckedChanged += (_, _) =>
                {
                    if (_building)
                        return;
                    editor.SetBool(field, toggle.IsChecked == true);
                    commit(editor.ToElement());
                };
                input = toggle;
                break;
            case SettingKind.Order:
                input = OrderInput.For(field, editor.Get(field.Key), order =>
                {
                    editor.Set(field.Key, order);
                    commit(editor.ToElement());
                });
                break;
            case SettingKind.Choice:
                var choices = field.Choices.SelectMany(c => c switch
                {
                    ChoicesAttribute.Pages => _session.Document.Pages,
                    ChoicesAttribute.Fonts => KeyCanvas.InstalledFonts(),
                    Dockhand.Actions.Departures.RouteSettings.SourceNames => _session.Catalog.DepartureSources,
                    Dockhand.Actions.Weather.WeatherSettings.SourceNames => _session.Catalog.WeatherSources,
                    Dockhand.Actions.ShareNot.WorkflowSettings.ShareNotWorkflows => _session.Catalog.ShareNotWorkflows,
                    _ => [c],
                }).Where(c => c.Length > 0).Distinct().ToList();
                var current = editor.GetText(field);
                if (current.Length > 0 && !choices.Contains(current))
                    choices.Insert(0, current);
                // Optional choices (no default) can be reset to "use the default".
                var usual = T("Default", "Standard");
                if (field.Default is null)
                    choices.Insert(0, usual);
                var combo = new ComboBox
                {
                    ItemsSource = choices,
                    SelectedItem = current.Length > 0 ? current : field.Default is null ? usual : null,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                var fonts = field.Choices.Contains(ChoicesAttribute.Fonts);
                combo.ItemTemplate = new FuncDataTemplate<string>((value, _) => new TextBlock
                {
                    Text = value == usual ? field.Names.GetValueOrDefault("", usual) : field.NameOf(value ?? ""),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    FontFamily = !fonts || value is null || value == usual ? FontFamily.Default : new FontFamily(value),
                });
                combo.SelectionChanged += (_, _) => Apply(combo.SelectedItem as string == usual ? "" : combo.SelectedItem as string);
                input = combo;
                break;
            case SettingKind.Color:
                input = ColorInput(field, editor.GetText(field), Apply);
                break;
            case SettingKind.Options when _session.Catalog.Options(field) is { } source:
                input = OptionsPicker(editor, field, source, commit);
                break;
            case SettingKind.Search when _session.Catalog.Search(field) is { } finder:
                input = SearchInput(editor, field, finder, commit);
                break;
            case SettingKind.Icon:
                input = IconPicker(editor.GetText(field), Apply, field.Key == "icon" ? T("Usual icon", "Übliches Symbol") : field.Key.EndsWith("mage", StringComparison.Ordinal) ? T("No picture", "Kein Bild") : T("No icon", "Kein Symbol"));
                break;
            case SettingKind.Multiline:
            case SettingKind.List:
            case SettingKind.Json:
                var multi = new TextBox
                {
                    Text = editor.GetText(field),
                    AcceptsReturn = true,
                    TextWrapping = field.Kind == SettingKind.Json ? TextWrapping.NoWrap : TextWrapping.Wrap,
                    MinHeight = field.Kind == SettingKind.Json ? 110 : 64,
                    PlaceholderText = field.Example ?? (field.Kind == SettingKind.List ? T("One per line", "Eines pro Zeile") : null),
                    FontFamily = field.Kind == SettingKind.Json ? new FontFamily("Cascadia Mono, Consolas, monospace") : FontFamily.Default,
                };
                multi.TextChanged += (_, _) => Apply(multi.Text);
                input = multi;
                break;
            default:
                var text = new TextBox { Text = editor.GetText(field), PlaceholderText = field.Example, Name = "Field_" + field.Key };
                if (field.Kind is SettingKind.Integer or SettingKind.Number)
                {
                    text.Width = field.Unit is null ? 120 : 84;
                    text.HorizontalAlignment = HorizontalAlignment.Left;
                }
                text.TextChanged += (_, _) => Apply(text.Text);
                input = field.Unit is null ? text : new StackPanel
                {
                    Name = "Number_" + field.Key, Orientation = Orientation.Horizontal, Spacing = 9,
                    Children = { text, new TextBlock { Text = field.Unit, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center } },
                };
                Avalonia.Automation.AutomationProperties.SetName(text, field.Unit is null ? field.Label : $"{field.Label}, {field.Unit}");
                break;
        }
        input.Name ??= "Field_" + field.Key;
        var stack = (StackPanel)Field(field.Label, input, field.Description);
        stack.Children.Add(error);
        TextBlock? missing = null;
        if (field.Missing is not null)
        {
            missing = new TextBlock { Text = field.Missing, Foreground = Ui.AmberInk, FontSize = 12, TextWrapping = TextWrapping.Wrap, Name = "Missing_" + field.Key };
            stack.Children.Add(missing);
        }
        void Look()
        {
            stack.IsVisible = editor.Shows(field);
            if (missing is not null)
                missing.IsVisible = editor.GetText(field).Trim() is "" or "[]";
        }
        Look();
        editor.Changed += Look;
        return stack;
    }

    /// <summary>
    /// A dropdown with choices from an account, e.g. Toggl projects. Shows the saved choice at
    /// once and the rest when loaded; without a token it asks for one here.
    /// </summary>
    private StackPanel OptionsPicker(SettingsEditor editor, SettingField field, ISettingOptions source, Action<System.Text.Json.JsonElement?> commit)
    {
        var none = new SettingOption(source.NoneLabel, null, new Dictionary<string, System.Text.Json.Nodes.JsonNode?>());
        var id = editor.Get(field.Key)?.ToJsonString();
        var saved = id is null ? none : new SettingOption(
            editor.Get(source.NameKey)?.ToString() is { Length: > 0 } name ? name : id,
            source.ColorKey is { } colorKey ? editor.Get(colorKey)?.ToString() : null,
            source.Keys.ToDictionary(k => k, editor.Get));

        var combo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<SettingOption>((option, _) => OptionView(option)),
        };
        var filling = false;
        void Fill(IReadOnlyList<SettingOption> options)
        {
            var match = options.FirstOrDefault(o => id is not null && o.Values.GetValueOrDefault(field.Key)?.ToJsonString() == id);
            // An archived project, or a list that couldn't be loaded: keep what the key has.
            List<SettingOption> items = match is null && id is not null ? [none, saved, .. options] : [none, .. options];
            filling = true;
            combo.ItemsSource = items;
            combo.SelectedItem = match ?? saved;
            filling = false;
        }

        combo.SelectionChanged += (_, _) =>
        {
            if (_building || filling || combo.SelectedItem is not SettingOption option || ReferenceEquals(option, saved))
                return;
            editor.SetOption(source, option == none ? null : option);
            commit(editor.ToElement());
            // The colour field shows the new project's colour; not from inside the selection event.
            Avalonia.Threading.Dispatcher.UIThread.Post(Reload);
        };
        Fill([]);
        return AccountChoices(source, combo, Fill);
    }

    /// <summary>
    /// Puts what an account needs around a control with its choices: loading, problems, the token
    /// and a reload. <paramref name="fill"/> gets the choices each time they were loaded.
    /// </summary>
    protected static StackPanel AccountChoices(ISettingOptions source, Avalonia.Controls.Control choices, Action<IReadOnlyList<SettingOption>> fill)
    {
        var status = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        void Say(string? text, bool problem = false)
        {
            status.Text = text;
            status.IsVisible = text is not null;
            status.Foreground = problem ? MainWindow.Warn : MainWindow.Faint;
        }

        StackPanel tokenForm = null!;
        var reload = Ui.Button(T("Reload list", "Liste neu laden"), "ghost");
        var change = Ui.Button(T("Change token", "Token ändern"), "ghost");
        var links = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        links.Children.Add(reload);
        links.Children.Add(change);

        async Task Load(bool refresh)
        {
            tokenForm.IsVisible = !source.Connected;
            links.IsVisible = source.Connected;
            if (!source.Connected)
                return;
            Say(T("Loading\u2026", "Lädt…"));
            reload.IsEnabled = false;
            try
            {
                var options = await source.LoadAsync(refresh);
                fill(options);
                Say(options.Count == 0 ? T("Nothing to choose from in this account.", "In diesem Konto gibt es nichts zur Auswahl.") : null);
            }
            catch (Exception ex)
            {
                Say(T($"Couldn't load the list: {ex.Message}", $"Die Liste konnte nicht geladen werden: {ex.Message}"), problem: true);
            }
            finally
            {
                reload.IsEnabled = true;
            }
        }
        tokenForm = TokenForm(source, Say, () => Load(refresh: false));
        reload.Click += async (_, _) => await Load(refresh: true);
        change.Click += (_, _) => tokenForm.IsVisible = !tokenForm.IsVisible;

        _ = Load(refresh: false);

        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(choices);
        stack.Children.Add(status);
        stack.Children.Add(tokenForm);
        stack.Children.Add(links);
        return stack;
    }

    /// <summary>The box for a service's token. <paramref name="connected"/> runs once the service has accepted it.</summary>
    private static StackPanel TokenForm(ISettingAccount account, Action<string?, bool> say, Func<Task> connected)
    {
        var token = new TextBox { Name = T("Token", "Token"), PasswordChar = '\u2022', PlaceholderText = account.TokenLabel, HorizontalAlignment = HorizontalAlignment.Stretch };
        var connect = Ui.Button(T("Connect", "Verbinden"), "primary");
        connect.Name = "Connect";
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        Grid.SetColumn(connect, 2);
        row.Children.Add(token);
        row.Children.Add(connect);

        async Task Connect()
        {
            if (string.IsNullOrWhiteSpace(token.Text))
            {
                say(T("Paste your token here first.", "Füg hier zuerst deinen Token ein."), true);
                token.Focus();
                return;
            }
            connect.IsEnabled = false;
            say(T("Connecting\u2026", "Verbindet…"), false);
            try
            {
                await account.ConnectAsync(token.Text);
                token.Text = "";
                await connected();
            }
            catch (Exception ex)
            {
                say(ex.Message, true);
            }
            finally
            {
                connect.IsEnabled = true;
            }
        }
        connect.Click += async (_, _) => await Connect();
        token.KeyDown += async (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
                await Connect();
        };
        return new StackPanel
        {
            Spacing = 5,
            Children = { row, new TextBlock { Text = account.TokenHelp, Foreground = MainWindow.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap } },
        };
    }

    protected static Avalonia.Controls.Control OptionView(SettingOption? option)
    {
        if (option is null)
            return new TextBlock();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
        if (Color.TryParse(option.Color, out var color))
            row.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = option.Name, Foreground = option.Values.Count == 0 ? Ui.Dim : Ui.Text });
        return row;
    }

    /// <summary>
    /// The icon field: a preview, the current name or file, and a flyout to search the built-in
    /// icons or pick an image file.
    /// </summary>
    private Avalonia.Controls.Control IconPicker(string current, Action<string?> apply, string nothing)
    {
        var preview = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Background = Ui.Raised,
            BorderBrush = Ui.Line, BorderThickness = new Thickness(1),
        };
        var caption = new TextBlock { Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150 };
        void Show(string value)
        {
            preview.Child = IconView(value, 26);
            caption.Text = value.Length == 0 ? nothing : IconLibrary.Find(value) is { } e ? e.Title : System.IO.Path.GetFileName(value);
            ToolTip.SetTip(caption, value.Length == 0 ? null : value);
        }
        Show(current);

        var choose = Ui.Button(T("Choose…", "Wählen…"), "ghost");
        choose.Name = "ChooseIcon";
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        choose.Flyout = flyout;

        var search = new TextBox { Name = "IconSearch", Width = 340, PlaceholderText = T("Search icons and brands: mic, folder, spotify\u2026", "Symbole und Marken suchen: mic, folder, spotify…") };
        var found = new StackPanel { Name = "IconsFound", Spacing = 8, Width = 340 };
        void Add(string? title, IReadOnlyList<IconLibrary.Entry> entries)
        {
            if (entries.Count == 0)
                return;
            if (title is not null)
                found.Children.Add(Ui.Label(title));
            var grid = new WrapPanel();
            foreach (var entry in entries)
            {
                var b = new Button { Name = "Icon_" + entry.Name, Content = IconView(entry.Name, 22), Width = 42, Height = 42, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 4) };
                b.Classes.Add("ghost");
                ToolTip.SetTip(b, entry.IsBrand ? entry.Title : entry.Name);
                Avalonia.Automation.AutomationProperties.SetName(b, entry.IsBrand ? entry.Title : entry.Name);
                var name = entry.Name;
                b.Click += (_, _) => { Show(name); apply(name); flyout.Hide(); };
                grid.Children.Add(b);
            }
            found.Children.Add(grid);
        }
        void Fill()
        {
            found.Children.Clear();
            if (string.IsNullOrWhiteSpace(search.Text))
            {
                Add(T("On your deck", "Auf deinem Deck"), IconSuggestions.OnDeck(_session.Document.Profile));
                Add(T("Often used", "Oft verwendet"), IconSuggestions.Common);
                Add(T("Brands", "Marken"), IconSuggestions.Brands);
                return;
            }
            var results = IconLibrary.Search(search.Text, 80);
            Add(null, results);
            if (results.Count is 0 or 80)
                found.Children.Add(new TextBlock { Text = results.Count == 0 ? T($"Nothing called \u201C{search.Text.Trim()}\u201D. Try another word, or use a picture of your own.", $"Nichts mit dem Namen „{search.Text.Trim()}“. Versuch ein anderes Wort (die Namen sind englisch) oder nimm ein eigenes Bild.") : T("These are the first 80. Type more to narrow it down.", "Das sind die ersten 80. Tipp mehr, um die Auswahl einzugrenzen."), Foreground = Ui.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }
        search.TextChanged += (_, _) => Fill();

        var file = Ui.Button(T("Your own picture\u2026", "Eigenes Bild…"), "ghost", T("A PNG, JPEG or GIF from your PC", "Ein PNG, JPEG oder GIF von deinem PC"));
        file.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
                return;
            var picked = await storage.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = T("Key image", "Bild für die Taste"),
                AllowMultiple = false,
                FileTypeFilter = [new Avalonia.Platform.Storage.FilePickerFileType(T("Images", "Bilder")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.gif"] }],
            });
            if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
            {
                Show(path);
                apply(path);
                flyout.Hide();
            }
        };
        var none = Ui.Button(nothing, "ghost");
        none.Click += (_, _) => { Show(""); apply(""); flyout.Hide(); };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        actions.Children.Add(file);
        actions.Children.Add(none);

        var body = new StackPanel { Spacing = 10, Margin = new Thickness(2) };
        body.Children.Add(search);
        body.Children.Add(new ScrollViewer { Content = found, MaxHeight = 340 });
        body.Children.Add(actions);
        flyout.Content = body;
        flyout.Opened += (_, _) => { search.Text = ""; Fill(); search.Focus(); };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(preview);
        row.Children.Add(caption);
        row.Children.Add(choose);
        return row;
    }

    /// <summary>A built-in icon as crisp vector strokes, or a small image for a file, or nothing.</summary>
    internal static Avalonia.Controls.Control? IconView(string value, double size, IBrush? color = null)
    {
        if (IconLibrary.Find(value) is { } entry)
        {
            var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(entry.PathData), Width = 24, Height = 24 };
            if (entry.IsBrand && IconLibrary.KeyColor(entry.Name) is { } brand)
            {
                path.Fill = color ?? Ui.Tint(Color.FromArgb(brand.Alpha, brand.Red, brand.Green, brand.Blue));
            }
            else
            {
                path.Stroke = color ?? Ui.Text;
                path.StrokeThickness = 2;
                path.StrokeLineCap = PenLineCap.Round;
                path.StrokeJoin = PenLineJoin.Round;
            }
            return new Viewbox { Child = new Canvas { Width = 24, Height = 24, Children = { path } }, Width = size, Height = size };
        }
        if (value.Length > 0 && File.Exists(value))
        {
            try
            {
                using var stream = File.OpenRead(value);
                return new Image { Source = new Avalonia.Media.Imaging.Bitmap(stream), Width = size, Height = size };
            }
            catch (Exception)
            {
                return null;
            }
        }
        return null;
    }

    protected static Avalonia.Controls.Control Field(string label, Avalonia.Controls.Control input, string? help)
    {
        var stack = new StackPanel { Spacing = 5 };
        var name = new TextBlock { Text = label, FontWeight = FontWeight.Medium, FontSize = 13, Foreground = Ui.Text };
        if (string.IsNullOrEmpty(Avalonia.Automation.AutomationProperties.GetName(input)))
            Avalonia.Automation.AutomationProperties.SetName(input, label);
        if (input is ToggleSwitch toggle)
        {
            // On one line: the switch itself says whether it is on.
            (toggle.OnContent, toggle.OffContent) = (null, null);
            toggle.MinWidth = 0;
            toggle.Margin = new Thickness(8, -6, -4, -6);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.TextWrapping = TextWrapping.Wrap;
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(toggle, 1);
            line.Children.Add(name);
            line.Children.Add(toggle);
            stack.Children.Add(line);
        }
        else
        {
            stack.Children.Add(name);
            stack.Children.Add(input);
        }
        if (!string.IsNullOrWhiteSpace(help))
            stack.Children.Add(new TextBlock { Text = help, Foreground = MainWindow.Faint, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        return stack;
    }

    protected static string Heading(DeckControl c) => c.Type switch
    {
        ControlType.Key => T($"Key {c.Index + 1}", $"Taste {c.Index + 1}"),
        ControlType.Button => T($"Button {c.Index + 1}", $"Knopf {c.Index + 1}"),
        _ => DeckLayout.Knob(c.Index) switch { { Wide: true } => T("Big knob", "Großer Regler"), { Column: 0 } => T("Left knob", "Linker Regler"), _ => T("Right knob", "Rechter Regler") },
    };
}
