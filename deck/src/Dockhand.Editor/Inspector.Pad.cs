using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Dockhand.Core.Configuration;
using Dockhand.Device;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The shortcuts a pad sends for the selected key or knob.</summary>
internal sealed partial class Inspector
{
    private string? _learning;

    /// <summary>The size of the pad is set with these; any other with its numbers.</summary>
    private static readonly (int Rows, int Columns)[] PadSizes = [(2, 3), (3, 3), (4, 4)];

    private bool _padNumbers;

    /// <summary>The pad as a whole: its size, then all its shortcuts in one go. True while they are being recorded.</summary>
    private bool BuildPad()
    {
        var shape = _session.PadShape!;
        var inputs = _session.PadInputs;
        var known = inputs.Count(i => _session.ChordOf(i.Control, i.Kind) is not null);
        if (_session.Recording >= 0 && _session.Recording < inputs.Count)
        {
            BuildRecording(inputs);
            return true;
        }
        var size = $"{shape.Rows} \u00D7 {shape.Columns}" + (shape.Knobs switch { 0 => "", 1 => T(" with 1 knob", " mit 1 Regler"), var n => T($" with {n} knobs", $" mit {n} Reglern") });
        // Once all is recorded the pad is done, and its keys come first.
        var card = known < inputs.Count ? Section(T("Your pad", "Dein Pad")) : Folded("pad", T("Your pad", "Dein Pad"), null, T($"{size}, all shortcuts are known", $"{size}, alle Tastenkürzel sind bekannt"));
        var usual = shape.Knobs == 0 && PadSizes.Contains((shape.Rows, shape.Columns));
        card.Children.Add(Field(T("Size", "Größe"), Choice("PadSize", [.. PadSizes.Select(s => ($"{s.Rows}x{s.Columns}", $"{s.Rows} \u00D7 {s.Columns}")), ("other", T("Other", "Andere"))], usual && !_padNumbers ? $"{shape.Rows}x{shape.Columns}" : "other", pick =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _padNumbers = pick == "other";
                if (PadSizes.FirstOrDefault(s => $"{s.Rows}x{s.Columns}" == pick) is { Rows: > 0 } picked)
                    _session.SetPadShape(picked.Rows, picked.Columns, 0);
                Rebuild();
            })), usual && !_padNumbers ? T("Rows and keys per row.", "Reihen und Tasten pro Reihe.") : null));
        if (!usual || _padNumbers)
        {
            var numbers = new UniformGrid { Columns = 3, ColumnSpacing = 8 };
            void Number(string label, string name, int value, int min, int max, Action<int> set)
            {
                var box = new NumericUpDown { Name = name, Value = value, Minimum = min, Maximum = max, Increment = 1, FormatString = "0", MinWidth = 0 };
                box.ValueChanged += (_, _) =>
                {
                    if (!_building && box.Value is { } now)
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => set((int)now));
                };
                numbers.Children.Add(Field(label, box, null));
            }
            Number(T("Rows", "Reihen"), "ShapeRows", shape.Rows, 1, PadShape.MaxSide, n => _session.SetPadShape(n, shape.Columns, shape.Knobs));
            Number(T("Per row", "Pro Reihe"), "ShapeColumns", shape.Columns, 1, PadShape.MaxSide, n => _session.SetPadShape(shape.Rows, n, shape.Knobs));
            Number(T("Knobs", "Regler"), "ShapeKnobs", shape.Knobs, 0, PadShape.MaxKnobs, n => _session.SetPadShape(shape.Rows, shape.Columns, n));
            card.Children.Add(numbers);
        }
        var record = Ui.Button(known == inputs.Count ? T("Record all again", "Alle neu aufnehmen") : known == 0 ? T("Record all keys", "Alle Tasten aufnehmen") : T("Record the rest", "Den Rest aufnehmen"), known < inputs.Count ? "primary" : "quiet");
        record.Name = "RecordPad";
        record.HorizontalAlignment = HorizontalAlignment.Stretch;
        record.HorizontalContentAlignment = HorizontalAlignment.Center;
        record.Click += (_, _) => _session.RecordPad();
        if (known < inputs.Count)
            card.Children.Add(Note(known > 0 ? T($"{inputs.Count - known} of {inputs.Count} have no shortcut yet, so Dockhand can't hear them.", $"{inputs.Count - known} von {inputs.Count} haben noch kein Tastenkürzel, deshalb hört Dockhand sie nicht.")
                : T("Dockhand has to learn which key is which. Set the pad to send F13 to F24, or Ctrl+Alt+Shift with a key, then press its keys one after the other.", "Dockhand muss lernen, welche Taste welche ist. Stell das Pad so ein, dass es F13 bis F24 sendet, oder Strg+Alt+Umschalt mit einer Taste, und drück dann seine Tasten der Reihe nach.")));
        card.Children.Add(record);
        return false;
    }

    /// <summary>Waits for one input after the other. The key it means is lit in the middle.</summary>
    private void BuildRecording(IReadOnlyList<(DeckControl Control, string Kind)> inputs)
    {
        var (control, kind) = inputs[_session.Recording];
        var name = EditorSession.PadName(control);
        if (!German)
            name = name.ToLowerInvariant();
        var problem = new TextBlock { Name = "RecordProblem", FontSize = 12.5, Foreground = Ui.Error, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsVisible = false };
        var box = new Border
        {
            Name = "PadRecorder", Focusable = true, Background = Ui.AmberSoft, BorderBrush = Ui.AmberLine, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 18),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new TextBlock { Name = "RecordWhat", Text = kind switch { InputBinding.TurnLeft => T($"Turn {name} to the left", $"{name} nach links drehen"), InputBinding.TurnRight => T($"Turn {name} to the right", $"{name} nach rechts drehen"), _ => T($"Press {name} on your pad", $"{name} auf deinem Pad drücken") }, FontSize = 16, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = T($"{_session.Recording + 1} of {inputs.Count}. The next one follows by itself.", $"{_session.Recording + 1} von {inputs.Count}. Die nächste folgt von selbst."), Foreground = Ui.Dim, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
                    problem,
                },
            },
        };
        // Tunnelled: every key belongs to the pad, also Ctrl+Z, Tab and Enter.
        box.AddHandler(InputElement.KeyDownEvent, (object? _, KeyEventArgs e) =>
        {
            e.Handled = true;
            if (e is { Key: Key.Escape, KeyModifiers: KeyModifiers.None })
            {
                _session.StopRecording();
                return;
            }
            if (ChordCapture.Format(e.Key, e.KeyModifiers) is not { } chord)
                return;
            // A key that is held repeats itself, and a turned knob often sends its shortcut several times.
            if (chord == _lastRecorded.Chord && Environment.TickCount64 - _lastRecorded.At < 1000)
            {
                _lastRecorded.At = Environment.TickCount64;
                return;
            }
            if (_session.Record(chord) is { } no)
                (problem.Text, problem.IsVisible) = (no, true);
            else
                _lastRecorded = (chord, Environment.TickCount64);
        }, RoutingStrategies.Tunnel);
        box.LostFocus += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (box.IsLoaded && !IsKeyboardFocusWithin)
                _session.StopRecording(); // clicked elsewhere
        });
        var card = Section(T("Record the pad", "Pad aufnehmen"));
        card.Children.Add(box);
        var skip = Ui.Button(T("Skip this one", "Diese überspringen"), "ghost");
        skip.Name = "RecordSkip";
        skip.Click += (_, _) => _session.RecordNext();
        var stop = Ui.Button(T("Stop", "Stopp"), "ghost", T("Keeps what is recorded", "Behält, was aufgenommen ist"));
        stop.Name = "RecordStop";
        stop.Click += (_, _) => _session.StopRecording();
        card.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Children = { skip, stop } });
        Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus());
    }

    private (string Chord, long At) _lastRecorded = ("", 0);

    private void BuildPadShortcuts(DeckControl control)
    {
        var slot = _session.SlotOf(control);
        var card = Section(T("Shortcut from the pad", "Tastenkürzel vom Pad"));
        card.Children.Add(ShortcutRow(control, InputBinding.Press, control.Type == ControlType.Knob ? T("Press", "Drücken") : T("Key", "Taste"), slot?.Chord));
        if (control.Type == ControlType.Knob)
        {
            card.Children.Add(ShortcutRow(control, InputBinding.TurnLeft, T("Turn left", "Nach links drehen"), slot?.TurnLeft));
            card.Children.Add(ShortcutRow(control, InputBinding.TurnRight, T("Turn right", "Nach rechts drehen"), slot?.TurnRight));
        }
    }

    private Avalonia.Controls.Control ShortcutRow(DeckControl control, string kind, string label, string? chord)
    {
        var box = new TextBox { Text = Keys(chord ?? ""), PlaceholderText = T("none yet", "noch keines"), IsReadOnly = true, Name = "Chord_" + kind, MinWidth = 150 };
        var learning = _learning == kind;
        var learn = Ui.Button(learning ? T("Press the key…", "Drück die Taste…") : T("Record", "Aufnehmen"), learning ? "primary" : "ghost", T("Then press the key on the pad", "Danach drückst du die Taste auf dem Pad"));
        learn.Name = "Learn_" + kind;
        var clear = Ui.Button("✕", "ghost", T("Remove the shortcut", "Tastenkürzel entfernen"));
        clear.Name = "Clear_" + kind;
        clear.IsEnabled = chord is not null;
        learn.Click += (_, _) =>
        {
            _learning = _learning == kind ? null : kind;
            Rebuild();
            if (_learning is not null)
                FocusLearning();
        };
        clear.Click += (_, _) =>
        {
            _learning = null;
            _session.SetChord(control, kind, null);
            Rebuild();
        };
        if (learning)
        {
            box.AddHandler(InputElement.KeyDownEvent, (object? _, KeyEventArgs e) =>
            {
                e.Handled = true;
                if (ChordCapture.Format(e.Key, e.KeyModifiers) is not { } text)
                    return;
                _learning = null;
                _session.SetChord(control, kind, text);
                Rebuild();
            }, RoutingStrategies.Tunnel);
            box.LostFocus += (_, _) =>
            {
                if (_learning == kind)
                {
                    _learning = null;
                    Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);
                }
            };
            _learnBox = box;
        }
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("78,*,Auto,Auto"), ColumnSpacing = 6 };
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Dim });
        Grid.SetColumn(box, 1);
        Grid.SetColumn(learn, 2);
        Grid.SetColumn(clear, 3);
        row.Children.Add(box);
        row.Children.Add(learn);
        row.Children.Add(clear);
        return row;
    }

    private TextBox? _learnBox;

    private void FocusLearning() => Avalonia.Threading.Dispatcher.UIThread.Post(() => _learnBox?.Focus());
}
