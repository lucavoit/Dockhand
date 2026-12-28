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
        var size = $"{shape.Rows} \u00D7 {shape.Columns}" + (shape.Knobs switch { 0 => "", 1 => " with 1 knob", var n => $" with {n} knobs" });
        // Once all is recorded the pad is done, and its keys come first.
        var card = known < inputs.Count ? Section("Your pad") : Folded("pad", "Your pad", null, $"{size}, all shortcuts are known");
        var usual = shape.Knobs == 0 && PadSizes.Contains((shape.Rows, shape.Columns));
        card.Children.Add(Field("Size", Choice("PadSize", [.. PadSizes.Select(s => ($"{s.Rows}x{s.Columns}", $"{s.Rows} \u00D7 {s.Columns}")), ("other", "Other")], usual && !_padNumbers ? $"{shape.Rows}x{shape.Columns}" : "other", pick =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _padNumbers = pick == "other";
                if (PadSizes.FirstOrDefault(s => $"{s.Rows}x{s.Columns}" == pick) is { Rows: > 0 } picked)
                    _session.SetPadShape(picked.Rows, picked.Columns, 0);
                Rebuild();
            })), usual && !_padNumbers ? "Rows and keys per row." : null));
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
            Number("Rows", "ShapeRows", shape.Rows, 1, PadShape.MaxSide, n => _session.SetPadShape(n, shape.Columns, shape.Knobs));
            Number("Per row", "ShapeColumns", shape.Columns, 1, PadShape.MaxSide, n => _session.SetPadShape(shape.Rows, n, shape.Knobs));
            Number("Knobs", "ShapeKnobs", shape.Knobs, 0, PadShape.MaxKnobs, n => _session.SetPadShape(shape.Rows, shape.Columns, n));
            card.Children.Add(numbers);
        }
        var record = Ui.Button(known == inputs.Count ? "Record all again" : known == 0 ? "Record all keys" : "Record the rest", known < inputs.Count ? "primary" : "quiet");
        record.Name = "RecordPad";
        record.HorizontalAlignment = HorizontalAlignment.Stretch;
        record.HorizontalContentAlignment = HorizontalAlignment.Center;
        record.Click += (_, _) => _session.RecordPad();
        if (known < inputs.Count)
            card.Children.Add(Note(known > 0 ? $"{inputs.Count - known} of {inputs.Count} have no shortcut yet, so Dockhand can't hear them."
                : "Dockhand has to learn which key is which. Set the pad to send F13 to F24, or Ctrl+Alt+Shift with a key, then press its keys one after the other."));
        card.Children.Add(record);
        return false;
    }

    /// <summary>Waits for one input after the other. The key it means is lit in the middle.</summary>
    private void BuildRecording(IReadOnlyList<(DeckControl Control, string Kind)> inputs)
    {
        var (control, kind) = inputs[_session.Recording];
        var name = EditorSession.PadName(control).ToLowerInvariant();
        var problem = new TextBlock { Name = "RecordProblem", FontSize = 12.5, Foreground = Ui.Error, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsVisible = false };
        var box = new Border
        {
            Name = "PadRecorder", Focusable = true, Background = Ui.AmberSoft, BorderBrush = Ui.AmberLine, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 18),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new TextBlock { Name = "RecordWhat", Text = kind switch { InputBinding.TurnLeft => $"Turn {name} to the left", InputBinding.TurnRight => $"Turn {name} to the right", _ => $"Press {name} on your pad" }, FontSize = 16, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = $"{_session.Recording + 1} of {inputs.Count}. The next one follows by itself.", Foreground = Ui.Dim, FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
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
        var card = Section("Record the pad");
        card.Children.Add(box);
        var skip = Ui.Button("Skip this one", "ghost");
        skip.Name = "RecordSkip";
        skip.Click += (_, _) => _session.RecordNext();
        var stop = Ui.Button("Stop", "ghost", "Keeps what is recorded");
        stop.Name = "RecordStop";
        stop.Click += (_, _) => _session.StopRecording();
        card.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Children = { skip, stop } });
        Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Focus());
    }

    private (string Chord, long At) _lastRecorded = ("", 0);

    private void BuildPadShortcuts(DeckControl control)
    {
        var slot = _session.SlotOf(control);
        var card = Section("Shortcut from the pad");
        card.Children.Add(ShortcutRow(control, InputBinding.Press, control.Type == ControlType.Knob ? "Press" : "Key", slot?.Chord));
        if (control.Type == ControlType.Knob)
        {
            card.Children.Add(ShortcutRow(control, InputBinding.TurnLeft, "Turn left", slot?.TurnLeft));
            card.Children.Add(ShortcutRow(control, InputBinding.TurnRight, "Turn right", slot?.TurnRight));
        }
    }

    private Avalonia.Controls.Control ShortcutRow(DeckControl control, string kind, string label, string? chord)
    {
        var box = new TextBox { Text = chord ?? "", PlaceholderText = "none yet", IsReadOnly = true, Name = "Chord_" + kind, MinWidth = 150 };
        var learning = _learning == kind;
        var learn = Ui.Button(learning ? "Press the key…" : "Record", learning ? "primary" : "ghost", "Then press the key on the pad");
        learn.Name = "Learn_" + kind;
        var clear = Ui.Button("✕", "ghost", "Remove the shortcut");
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
