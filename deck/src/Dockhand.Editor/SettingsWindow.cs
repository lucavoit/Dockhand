using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Dockhand.Core;
using Dockhand.Core.Actions;
using KeyCanvas = Dockhand.Core.Rendering.KeyCanvas;
using IconLibrary = Dockhand.Core.Rendering.IconLibrary;
using Avalonia.Controls.Primitives;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dockhand.Device;
using DeckControl = Dockhand.Device.Control;
using Dockhand.Core.Configuration;
using Dockhand.Core.Remote;
using Dockhand.Core.Runtime;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

internal enum SettingsTab { General, Popup, Inputs, Remote, Apps, Backup, Usage }

/// <summary>Everything that isn't about one key or how keys look. Changes apply right away, like in the editor.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly SettingsPanel _content;
    private readonly List<(SettingsTab Tab, Button Button)> _tabs = [];

    public SettingsWindow(EditorSession session, Updates? updates = null)
    {
        Title = T("Dockhand settings", "Dockhand-Einstellungen");
        Width = 760;
        Height = 560;
        MinWidth = 600;
        MinHeight = 400;
        Background = Ui.Bg;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _content = new SettingsPanel(session, updates);

        var nav = new StackPanel { Spacing = 4, Margin = new Thickness(12, 18) };
        foreach (var (tab, name) in new[]
        {
            (SettingsTab.General, T("General", "Allgemein")), (SettingsTab.Popup, T("On-screen deck", "Deck am Bildschirm")), (SettingsTab.Inputs, T("Other inputs", "Andere Eingaben")), (SettingsTab.Remote, T("Phone remote", "Handy-Fernbedienung")),
            (SettingsTab.Apps, T("Integrations", "Integrationen")), (SettingsTab.Backup, T("Backups", "Sicherungen")), (SettingsTab.Usage, T("Usage", "Nutzung")),
        })
        {
            var button = Ui.Button(name, "tab");
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Click += (_, _) => Show(tab);
            _tabs.Add((tab, button));
            nav.Children.Add(button);
        }
        var version = new TextBlock { Text = $"Dockhand {AppVersion.Text}", Foreground = Ui.Dim, FontSize = 12, Margin = new Thickness(16, 0, 12, 14), VerticalAlignment = VerticalAlignment.Bottom, Name = "Version" };
        var side = new Border { Width = 216, Background = Ui.Surface, BorderBrush = Ui.LineSoft, BorderThickness = new Thickness(0, 0, 1, 0), Child = new Grid { Children = { nav, version } } };
        DockPanel.SetDock(side, Dock.Left);
        Content = new DockPanel { Children = { side, _content } };
        // Tunnelled, so a key that is being learned never also presses a button or closes the window.
        AddHandler(Avalonia.Input.InputElement.KeyDownEvent, (_, e) =>
        {
            if (_content.Capture(e.Key, e.KeyModifiers))
                e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
                Close();
        };
        var ports = (session.RemotePortTaken, session.ConnectPortTaken);
        void OnChanged()
        {
            if (ports == (session.RemotePortTaken, session.ConnectPortTaken))
                return;
            ports = (session.RemotePortTaken, session.ConnectPortTaken);
            _content.PortsChanged();
        }
        session.Changed += OnChanged;
        Closed += (_, _) => session.Changed -= OnChanged;
        Show(SettingsTab.General);
    }

    public void Show(SettingsTab tab)
    {
        foreach (var (t, button) in _tabs)
            button.Classes.Set("selected", t == tab);
        _content.Show(tab);
    }
}

/// <summary>The forms behind the settings window's tabs.</summary>
internal sealed partial class SettingsPanel(EditorSession session, Updates? updates = null) : FormPanel(session)
{
    public void Show(SettingsTab tab)
    {
        _building = true;
        _tab = tab;
        try
        {
            _panel.Children.Clear();
            if (tab != SettingsTab.Inputs)
                _inputsLoaded = false;
            var profile = _session.Document.Profile;
            switch (tab)
            {
                case SettingsTab.General: BuildGeneral(profile); break;
                case SettingsTab.Popup: BuildPopup(profile); break;
                case SettingsTab.Inputs: BuildInputs(profile); break;
                case SettingsTab.Remote: BuildRemote(profile); break;
                case SettingsTab.Apps: BuildIntegrations(profile); break;
                case SettingsTab.Backup: BuildBackup(profile); break;
                default: BuildUsage(profile); break;
            }
        }
        finally
        {
            _building = false;
        }
    }

    private void BuildGeneral(Profile profile)
    {
        SectionCard<AppSettings>(T("Look", "Aussehen"), null, profile.App, (p, v) => p.App = v, v => v.IsDefault);
        if (AutostartSwitch.Supported)
            BuildAutostart();
        if (updates is not null)
            Section(T("New versions", "Neue Versionen")).Children.Add(new UpdateSetting(updates, UpdateParts.Look, (text, on, set) =>
            {
                var check = new CheckBox { Name = "LookForVersions", Content = text, IsChecked = on };
                check.IsCheckedChanged += (_, _) => set(check.IsChecked == true);
                return check;
            }, (name, text, click) =>
            {
                var button = Ui.Button(text);
                button.Name = name;
                button.Click += (_, _) => click();
                return button;
            }));
        _panel.Children.Add(new MadeByOtters(UpdateParts.Look));
    }

    private void BuildAutostart()
    {
        var card = Section(T("Start", "Start"));
        var note = new TextBlock { Foreground = Ui.AmberInk, FontSize = 12, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        var toggle = new ToggleSwitch { IsChecked = AutostartSwitch.IsOn() };
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_building)
                return;
            var wanted = toggle.IsChecked == true;
            if (AutostartSwitch.Set(wanted))
            {
                note.IsVisible = false;
                return;
            }
            // The system refused: show what is true, not what was asked for.
            note.Text = wanted
                ? T("Couldn't turn this on. Your system doesn't let Dockhand start with it.", "Einschalten hat nicht geklappt. Dein System lässt Dockhand nicht mitstarten.")
                : T("Couldn't turn this off. Your system doesn't let Dockhand change it.", "Ausschalten hat nicht geklappt. Dein System lässt Dockhand das nicht ändern.");
            note.IsVisible = true;
            _building = true;
            toggle.IsChecked = !wanted;
            _building = false;
        };
        card.Children.Add(Field(T("Start Dockhand when I sign in", "Dockhand beim Anmelden starten"), toggle, T("So the deck lights up as soon as you are at your desk.", "Damit das Deck leuchtet, sobald du am Schreibtisch bist.")));
        card.Children.Add(note);
    }

    private void BuildPopup(Profile profile) =>
        SectionCard<PopupSettings>(T("On-screen deck", "Deck am Bildschirm"), T("Your keys in a small window on the screen, for when the deck is out of reach. Click them, or use 1\u20139 or the arrow keys and Enter. Tab shows the next page, Esc closes it.", "Deine Tasten in einem kleinen Fenster am Bildschirm, wenn das Deck nicht in Reichweite ist. Klick sie an, oder nimm 1–9 oder die Pfeiltasten und Enter. Tab zeigt die nächste Seite, Esc schließt es."),
            profile.Popup, (p, v) => p.Popup = v, v => v.IsDefault);

    // ---- other inputs ----

    private List<InputBinding> _inputs = [];
    private int _listening = -1;
    private string? _inputProblem;
    private bool _inputsLoaded;

    private void SaveInputs() => _session.SetInputs(_inputs.Where(i => i.IsValid).ToList());

    /// <summary>One entry in the "acts as" list: a control and what is done to it.</summary>
    private IReadOnlyList<(string Text, string Control, int Index, string Kind)> Targets()
    {
        var list = new List<(string, string, int, string)>();
        for (var i = 0; i < _session.Keys; i++)
            list.Add((T($"Key {i + 1}", $"Taste {i + 1}"), "key", i, InputBinding.Press));
        for (var i = 0; i < _session.Buttons; i++)
            list.Add((T($"Button {i + 1}", $"Knopf {i + 1}"), "button", i, InputBinding.Press));
        for (var i = 0; i < 3; i++)
        {
            list.Add((T($"{Heading(Dockhand.Device.Control.Knob(i))}, pressed", $"{Heading(Dockhand.Device.Control.Knob(i))}, gedrückt"), "knob", i, InputBinding.Press));
            list.Add((T($"{Heading(Dockhand.Device.Control.Knob(i))}, turned left", $"{Heading(Dockhand.Device.Control.Knob(i))}, nach links gedreht"), "knob", i, InputBinding.TurnLeft));
            list.Add((T($"{Heading(Dockhand.Device.Control.Knob(i))}, turned right", $"{Heading(Dockhand.Device.Control.Knob(i))}, nach rechts gedreht"), "knob", i, InputBinding.TurnRight));
        }
        return list;
    }

    private void BuildInputs(Profile profile)
    {
        if (!_inputsLoaded)
        {
            // Rows being edited (still without a shortcut) live only here, so keep them while the page is redrawn.
            _inputs = (profile.Inputs ?? []).Select(i => new InputBinding { Chord = i.Chord, Control = i.Control, Index = i.Index, Kind = i.Kind }).ToList();
            _inputsLoaded = true;
            _listening = -1;
        }
        var card = Section(T("Other inputs", "Andere Eingaben"),
            T("Let a macro pad, a second keyboard or a USB knob press the keys of your deck. Set it up to send shortcuts that nothing else uses, such as Ctrl+Alt+Shift+F12 or F13. ", "Lass ein Makro-Pad, eine zweite Tastatur oder einen USB-Regler die Tasten deines Decks drücken. Stell das Gerät so ein, dass es Tastenkürzel sendet, die sonst nichts verwendet, etwa Strg+Alt+Umschalt+F12 oder F13. ")
            + T("Then click Add, press the key on the pad, and pick what it stands for.", "Klick dann auf „Hinzufügen“, drück die Taste auf dem Pad und wähl, wofür sie steht."));
        var targets = Targets();
        for (var at = 0; at < _inputs.Count; at++)
        {
            var row = at; // each row's handlers need their own copy
            var index = row;
            var input = _inputs[row];
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("170,*,Auto,Auto"), Margin = new Thickness(0, 2) };
            var chord = new TextBlock
            {
                Text = _listening == row ? T("Press the key on the pad\u2026", "Drück die Taste auf dem Pad…") : string.IsNullOrWhiteSpace(input.Chord) ? T("No shortcut yet", "Noch kein Tastenkürzel") : Keys(input.Chord),
                Foreground = string.IsNullOrWhiteSpace(input.Chord) || _listening == row ? Ui.AmberInk : Ui.Text, VerticalAlignment = VerticalAlignment.Center,
                Name = "Chord_" + row,
            };
            var acts = new ComboBox { ItemsSource = targets.Select(t => t.Text).ToList(), HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 190, Margin = new Thickness(8, 0), Name = "Acts_" + row };
            acts.SelectedIndex = targets.ToList().FindIndex(t => string.Equals(t.Control, input.Control, StringComparison.OrdinalIgnoreCase) && t.Index == input.Index && t.Kind == input.Kind);
            acts.SelectionChanged += (_, _) =>
            {
                if (_building || acts.SelectedIndex < 0)
                    return;
                var t = targets[acts.SelectedIndex];
                (input.Control, input.Index, input.Kind) = (t.Control, t.Index, t.Kind);
                SaveInputs();
            };
            var learn = Ui.Button(_listening == row ? T("Cancel", "Abbrechen") : T("Change", "Ändern"), "ghost", _listening == row ? T("Keeps the shortcut it had", "Behält das bisherige Tastenkürzel") : T("Then press the key on the pad or knob", "Danach drückst du die Taste auf dem Pad oder Regler"));
            learn.Name = "Learn_" + row;
            learn.Click += (_, _) =>
            {
                if (_listening == row)
                {
                    StopListening();
                }
                else
                {
                    // The old shortcut stays until a new one is pressed, so leaving this page loses nothing.
                    (_listening, _inputProblem) = (row, null);
                }
                Dispatcher.UIThread.Post(() => Show(SettingsTab.Inputs));
            };
            var remove = Ui.Button(T("Remove", "Entfernen"), "ghost");
            remove.Name = "Remove_" + row;
            remove.Click += (_, _) =>
            {
                _inputs.RemoveAt(index);
                SaveInputs();
                Dispatcher.UIThread.Post(() => Show(SettingsTab.Inputs));
            };
            Grid.SetColumn(acts, 1);
            Grid.SetColumn(learn, 2);
            Grid.SetColumn(remove, 3);
            foreach (var c in new Avalonia.Controls.Control[] { chord, acts, learn, remove })
                grid.Children.Add(c);
            card.Children.Add(grid);
            if (_listening == row && _inputProblem is not null)
                card.Children.Add(new TextBlock { Name = "InputProblem", Text = _inputProblem, Foreground = Ui.Error, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
        }
        if (_inputs.Count == 0)
            card.Children.Add(new TextBlock { Text = T("Nothing added yet.", "Noch nichts hinzugefügt."), Foreground = Ui.Dim });
        var add = Ui.Button(T("Add", "Hinzufügen"), "primary", T("Then press the key on your pad", "Danach drückst du die Taste auf deinem Pad"));
        add.Name = "AddInput";
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) =>
        {
            _inputs.Add(new InputBinding { Control = "key", Index = Math.Min(_inputs.Count, Math.Max(_session.Keys - 1, 0)), Kind = InputBinding.Press });
            (_listening, _inputProblem) = (_inputs.Count - 1, null);
            Dispatcher.UIThread.Post(() => Show(SettingsTab.Inputs));
        };
        card.Children.Add(add);
    }

    /// <summary>The row keeps the shortcut it had.</summary>
    private void StopListening() => (_listening, _inputProblem) = (-1, null);

    /// <summary>While "Learn" is on, takes the next key as the shortcut. True if the key was used up.</summary>
    public bool Capture(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers modifiers)
    {
        if (_listening < 0 || _listening >= _inputs.Count)
            return false;
        if (key == Avalonia.Input.Key.Escape)
        {
            StopListening();
            Dispatcher.UIThread.Post(() => Show(SettingsTab.Inputs));
            return true;
        }
        if (ChordCapture.Format(key, modifiers) is not { } chord)
            return true; // a modifier on its own: wait for the rest
        var input = _inputs[_listening];
        if (_session.WhyNotInput(chord, input.Chord, _inputs.Where(i => i != input).Select(i => i.Chord)) is { } no)
        {
            _inputProblem = no; // and it goes on listening
        }
        else
        {
            input.Chord = chord;
            StopListening();
            SaveInputs();
        }
        Dispatcher.UIThread.Post(() => Show(SettingsTab.Inputs));
        return true;
    }

    private void BuildRemote(Profile profile)
    {
        var shown = profile.Remote is { Enabled: true };
        var remoteCard = SectionCard<RemoteSettings>(T("Phone remote", "Handy-Fernbedienung"), T("Use the deck from a phone or another PC's browser on your home network.", "Bedien das Deck vom Handy oder vom Browser eines anderen PCs in deinem Heimnetz."),
            profile.Remote, (p, v) => p.Remote = v, v => v.IsDefault,
            edited: () =>
            {
                // The link appears once the remote is on. Rebuild after the switch has finished its own event.
                if (_session.Document.Profile.Remote is { Enabled: true } != shown)
                    Dispatcher.UIThread.Post(() => Show(SettingsTab.Remote));
            });
        if (profile.Remote is { Enabled: true } taken && _session.RemotePortTaken == taken.Port)
        {
            remoteCard.Children.Add(PortNote("RemoteTaken", taken.Port));
        }
        else if (profile.Remote is { Enabled: true } remote)
        {
            var link = $"http://{RemoteServer.LanAddress() ?? "localhost"}:{remote.Port}/#{RemoteServer.LoadOrCreateToken(_session.Paths.DataDirectory)}";
            var box = new TextBox { Text = link, IsReadOnly = true, FontSize = 12 };
            var copy = Ui.Button(T("Copy link", "Link kopieren"), "ghost", T("Send it to your phone; anyone with this link on your network can press your keys", "Schick ihn an dein Handy; wer diesen Link in deinem Netz hat, kann deine Tasten drücken"));
            copy.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(_panel)?.Clipboard is { } clipboard)
                    await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, link);
            };
            remoteCard.Children.Add(Field(T("Link", "Link"), box, T("Open it on your phone. Whoever has this link can press your keys, so keep it to yourself.", "Öffne ihn am Handy. Wer diesen Link hat, kann deine Tasten drücken, also behalte ihn für dich.")));
            remoteCard.Children.Add(copy);
        }
    }

    /// <summary>Says that a server of the deck can't start. Choosing another port tries again by itself.</summary>
    private static TextBlock PortNote(string name, int port) => new()
    {
        Name = name, Foreground = Ui.Error, FontSize = 13, TextWrapping = TextWrapping.Wrap,
        Text = T($"Another program is using port {port}, so this doesn't work now. Choose another port under More options, or close that program and turn this off and on again.",
            $"Ein anderes Programm verwendet den Port {port}, deshalb geht das gerade nicht. Wähl unter „Weitere Optionen“ einen anderen Port, oder schließ das Programm und schalt das hier aus und wieder ein."),
    };

    private SettingsTab _tab;

    /// <summary>The deck found a port taken or free: the page that says so is drawn again.</summary>
    internal void PortsChanged()
    {
        if (_tab is SettingsTab.Remote or SettingsTab.Apps)
            Show(_tab);
    }

    private void BuildBackup(Profile profile)
    {
        var backupCard = SectionCard<BackupSettings>(T("Backups", "Sicherungen"), T("Dockhand saves a copy of your setup after every change. Passwords are never included.", "Dockhand sichert deine Einrichtung nach jeder Änderung. Passwörter sind nie dabei."),
            profile.Backup, (p, v) => p.Backup = v, v => v.IsDefault);
        var transfer = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var export = Ui.Button(T("Export…", "Exportieren…"), "ghost", T("Save the profile and its images as one .dockhand file", "Speichert das Profil und seine Bilder als eine .dockhand-Datei"));
        var import = Ui.Button(T("Import…", "Importieren…"), "ghost", T("Replace the profile with a .dockhand file; the current one is kept as a .bak", "Ersetzt das Profil durch eine .dockhand-Datei; das jetzige bleibt als .bak erhalten"));
        export.Click += async (_, _) => await ExportAsync();
        import.Click += async (_, _) => await ImportAsync();
        transfer.Children.Add(export);
        transfer.Children.Add(import);
        backupCard.Children.Add(transfer);
        _transferNote = new TextBlock { Name = "TransferNote", FontSize = 13, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        backupCard.Children.Add(_transferNote);
    }

    private StackPanel SectionCard<T>(string title, string? note, T? current, Action<Profile, T?> assign, Func<T, bool> isDefault, Action? edited = null) where T : class, new()
    {
        var card = Section(title, note);
        var fields = SettingsSchema.ForSettings(typeof(T));
        var editor = new SettingsEditor(fields, EditorSession.SectionValues(current));
        void Add(StackPanel to, SettingField field) => to.Children.Add(FieldEditor(editor, field, v =>
        {
            _session.SetSection(v, assign, isDefault);
            edited?.Invoke();
        }));
        foreach (var field in fields.Where(f => !f.Advanced))
            Add(card, field);
        if (fields.Any(f => f.Advanced))
        {
            var more = Folded("settings-" + typeof(T).Name, Texts.T("More options", "Weitere Optionen"));
            foreach (var field in fields.Where(f => f.Advanced))
                Add(more, field);
        }
        return card;
    }

    private void BuildUsage(Profile profile)
    {
        var stats = _session.Stats;
        var card = Section(T("Usage", "Nutzung"), stats is null
            ? T("Dockhand counts presses on this PC to show which keys you never use. Nothing counted yet.", "Dockhand zählt auf diesem PC mit, wie oft du drückst, um zu zeigen, welche Tasten du nie verwendest. Noch nichts gezählt.")
            : T($"Presses counted since {stats.Since:d MMM yyyy}.", $"Gezählt seit {stats.Since.ToString("d. MMM yyyy", Culture)}."));
        if (stats is null)
            return;
        var top = stats.Keys.Values.Where(e => e.Count > 0).Sum(e => e.Count);
        card.Children.Add(new TextBlock { Text = T($"{top} presses in total", $"{top}-mal gedrückt insgesamt"), Foreground = Ui.Dim });
        var unused = PressStats.Unused(profile, stats).ToList();
        card.Children.Add(Ui.Label(unused.Count == 0 ? T("Every key has been used", "Jede Taste wurde verwendet") : T($"Never pressed ({unused.Count})", $"Nie gedrückt ({unused.Count})")));
        foreach (var (page, control, action, title) in unused.Take(12))
        {
            var name = _session.Catalog.Registry.Get(action)?.DisplayName ?? action;
            card.Children.Add(new TextBlock
            {
                Text = $"{page} · {Heading(control)} · {title ?? name}", Foreground = Ui.Text, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }
        if (unused.Count > 12)
            card.Children.Add(new TextBlock { Text = T($"and {unused.Count - 12} more (Dockhand stats lists them all)", $"und {unused.Count - 12} weitere („Dockhand stats“ listet alle auf)"), Foreground = Ui.Faint, FontSize = 12 });
    }

    private TextBlock? _transferNote;

    private void SayTransfer(string text, bool problem = false)
    {
        if (_transferNote is not { } note)
            return;
        (note.Text, note.Foreground, note.IsVisible) = (text, problem ? Ui.Error : Ui.Ok, true);
    }

    /// <summary>Writes the profile to a file and says how it went, below the buttons.</summary>
    internal void ExportTo(string path)
    {
        try
        {
            _session.SaveIfDirty();
            ProfileArchive.Export(File.ReadAllText(_session.Document.Path), path);
            SayTransfer(T($"Exported to {Path.GetFileName(path)}.", $"Nach {Path.GetFileName(path)} exportiert."));
        }
        catch (Exception ex)
        {
            SayTransfer(T($"Not exported: {ex.Message}", $"Nicht exportiert: {ex.Message}"), problem: true);
        }
    }

    /// <summary>Takes over a profile file. With a wrong one everything stays as it is.</summary>
    internal void ImportFrom(string path)
    {
        try
        {
            _session.SaveIfDirty(); // so that the .bak has the latest edits
            _session.Import(path);
            Show(SettingsTab.Backup); // it may bring its own settings
            SayTransfer(T($"{Path.GetFileName(path)} imported. Undo in the main window brings your old setup back.", $"{Path.GetFileName(path)} importiert. „Rückgängig“ im Hauptfenster holt deine alte Einrichtung zurück."));
        }
        catch (Exception ex)
        {
            SayTransfer(T($"Not imported, your setup is unchanged: {ex.Message}", $"Nicht importiert, deine Einrichtung ist unverändert: {ex.Message}"), problem: true);
        }
    }

    private async Task ExportAsync()
    {
        if (TopLevel.GetTopLevel(_panel)?.StorageProvider is not { } storage)
            return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = T("Export profile", "Profil exportieren"),
            SuggestedFileName = $"dockhand-{DateTime.Now:yyyy-MM-dd}{ProfileArchive.Extension}",
            DefaultExtension = ProfileArchive.Extension,
            FileTypeChoices = [new FilePickerFileType(T("Dockhand profile", "Dockhand-Profil")) { Patterns = ["*" + ProfileArchive.Extension] }],
        });
        if (file?.TryGetLocalPath() is { } path)
            ExportTo(path);
    }

    private async Task ImportAsync()
    {
        if (TopLevel.GetTopLevel(_panel)?.StorageProvider is not { } storage)
            return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = T("Import profile", "Profil importieren"),
            FileTypeFilter = [new FilePickerFileType(T("Dockhand profile", "Dockhand-Profil")) { Patterns = ["*" + ProfileArchive.Extension] }],
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
            ImportFrom(path);
    }
}
