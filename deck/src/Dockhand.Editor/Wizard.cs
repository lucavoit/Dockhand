using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using Control = Avalonia.Controls.Control;
using DeckControl = Dockhand.Device.Control;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>
/// Getting started, in eight short steps over the editor: the dock, a starter layout, the first key,
/// where Helpmut lives, using Dockhand without the dock, and an extra pad. It opens by itself on the very first start only;
/// the ? in the header opens it again. What it sets up are ordinary edits, so Undo takes them back.
/// </summary>
internal sealed partial class Wizard : Panel
{
    internal enum Step { Welcome, Dock, Layout, Key, Otter, Screen, Pad, Done }

    private static string[] Names => [T("Welcome", "Willkommen"), T("Your dock", "Dein Dock"), T("Starter layout", "Startbelegung"), T("Place a key", "Taste belegen"), "Dockmar", T("Without a dock", "Ohne Dock"), T("Extra pad", "Zusätzliches Pad"), T("All set", "Fertig")];
    private static (string Action, string Icon, string Name, string? Settings)[] Tiles =>
    [
        ("audio.mute", "volume-x", T("Mute", "Ton aus"), null), ("system.screenshot", "scissors", T("Screenshot", "Screenshot"), null),
        ("system.launch", "calculator", T("Calculator", "Rechner"), T("""{ "path": "calc.exe", "label": "Calculator", "icon": "calculator" }""", """{ "path": "calc.exe", "label": "Rechner", "icon": "calculator" }""")),
    ];
    private static readonly int[] PadSides = [3, 4, 5];

    private readonly EditorSession _session;
    private readonly bool _firstRun;
    private readonly Action _start;
    private readonly StackPanel _rail = new() { Spacing = 4 };
    private readonly ContentControl _body = new() { VerticalContentAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Button _back = Ui.Button(T("Back", "Zurück"), "ghost");
    private readonly Button _next = Ui.Button(T("Next", "Weiter"), "primary");
    private readonly Canvas _dragLayer = new() { IsHitTestVisible = false };

    // What was chosen so far. Going back and choosing again replaces it.
    private string? _layout;
    private string? _layoutPage;
    private string? _appliedLayout;
    private int? _keyIndex;
    private string? _placed;
    private bool? _wantsPad;
    private int _padSide = 4;
    private string? _padChord;
    private string? _padPage;

    private string? _dockState;
    private TextBlock? _message;
    private TextBlock? _padMessage;
    private Control? _target;
    private bool _dragged;

    public Wizard(EditorSession session, bool firstRun, Action start)
    {
        (_session, _firstRun, _start) = (session, firstRun, start);
        _layout = firstRun ? StarterLayout.All[0].Id : null;
        Name = "Wizard";
        Background = Ui.Backdrop;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);

        _back.Name = "WizardBack";
        _next.Name = "WizardNext";
        foreach (var button in new[] { _back, _next })
            (button.Padding, button.FontSize) = (new Thickness(20, 10), 14);
        _back.Background = Ui.Raised;
        _back.Click += (_, _) => Go(At - 1);
        _next.Click += (_, _) => Forward();

        var skip = Ui.Button(T("Skip the wizard", "Assistent überspringen"), "ghost", T("Close this. The ? at the top right opens it again.", "Schließt das hier. Das ? rechts oben öffnet es wieder."));
        skip.Name = "WizardSkip";
        skip.Padding = new Thickness(6, 5);
        skip.Click += (_, _) => Closed?.Invoke();
        _skip = skip;

        Control logo = Ui.Logo(24) is { } picture ? picture : Heading("Dockhand");
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        logo.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(logo, Dock.Top);
        DockPanel.SetDock(skip, Dock.Bottom);
        var side = new Border
        {
            Background = Ui.Surface, BorderBrush = Ui.LineSoft, BorderThickness = new Thickness(0, 0, 1, 0), CornerRadius = new CornerRadius(20, 0, 0, 20),
            Padding = new Thickness(20, 24, 16, 18), Child = new DockPanel { Children = { logo, skip, _rail } },
        };
        var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0), LastChildFill = false };
        DockPanel.SetDock(_next, Dock.Right);
        foot.Children.Add(_back);
        foot.Children.Add(_next);
        var main = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(30, 28, 30, 24) };
        main.Children.Add(_body);
        Grid.SetRow(foot, 1);
        main.Children.Add(foot);
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*"), Children = { side, main } };
        Grid.SetColumn(main, 1);
        Children.Add(new Border
        {
            Width = 880, Height = 550, Background = Ui.Card, BorderBrush = Ui.FieldLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(21),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, BoxShadow = BoxShadows.Parse("0 30 80 0 #B0000000"),
            Child = columns,
        });
        Children.Add(_dragLayer);

        // Tunnelled, so a pad's shortcut is heard wherever the focus is and does nothing else.
        AddHandler(KeyDownEvent, (_, e) => e.Handled = HearPad(e.Key, e.KeyModifiers), RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) =>
        {
            _session.Changed += OnSessionChanged;
            Focus(_next);
        };
        DetachedFromVisualTree += (_, _) => _session.Changed -= OnSessionChanged;
        Show();
    }

    private readonly Button _skip;

    public Step At { get; private set; }

    /// <summary>Raised when the wizard is finished or skipped.</summary>
    public event Action? Closed;

    /// <summary>The page to show once the wizard is closed: the one it made, if any.</summary>
    public string? ResultPage => _layoutPage;

    // ---- moving on ----

    private void Forward()
    {
        switch (At)
        {
            case Step.Layout:
                ApplyLayout();
                break;
            case Step.Key when _placed is null && _keyIndex is not null:
                _ = PlaceByItselfAsync();
                return;
            case Step.Pad:
                ApplyPad();
                break;
            case Step.Done:
                Closed?.Invoke();
                return;
        }
        Go(At + 1);
    }

    private void Go(Step step)
    {
        At = step;
        _watching++;
        Show();
        Focus(At == Step.Key && _placed is null && _firstTile is not null ? _firstTile : _next);
    }

    private static void Focus(Control? control) => Dispatcher.UIThread.Post(() => control?.Focus());

    private void ApplyLayout()
    {
        if (_layout == _appliedLayout)
            return;
        if (StarterLayout.All.FirstOrDefault(l => l.Id == _layout) is { } layout)
        {
            _layoutPage = _session.ApplyStarter(layout, _firstRun, _layoutPage);
        }
        else if (_layoutPage is { } page) // back to keeping the own layout
        {
            _session.SelectPage(page);
            _session.DeletePage();
            _layoutPage = null;
        }
        (_appliedLayout, _keyIndex, _placed) = (_layout, null, null);
    }

    private void ApplyPad()
    {
        if (_wantsPad != true)
        {
            if (_padPage is { } unwanted && _session.Document.Profile.Pages.ContainsKey(unwanted))
            {
                _session.SelectPage(unwanted);
                _session.DeletePage();
            }
            _padPage = null;
        }
        else
        {
            if (_padPage is { } page && _session.Document.Profile.Pages.ContainsKey(page))
                _session.SelectPage(page);
            else
                _padPage = _session.AddPad();
            _session.SetPadShape(_padSide, _padSide, 0);
            _session.SetChord(DeckControl.Key(0), InputBinding.Press, _padChord);
        }
        ShowDeckPage();
    }

    /// <summary>Back to the page the wizard works on; a pad's page has no pictures to show.</summary>
    private void ShowDeckPage() => _session.SelectPage(_layoutPage ?? (_session.OnPad || _session.OnSaver ? _session.HomePage : _session.Page));

    private void OnSessionChanged()
    {
        // The dock was plugged in or pulled out, or Dockhand was started.
        if (At == Step.Dock && _dockState != DockState)
            Show();
    }

    private string DockState => $"{_session.Live}|{_session.Device}|{_session.DeckNotAllowed}";

    private bool HasDock => _session.Device is not null;

    // ---- drawing ----

    private void Show()
    {
        (_target, _message, _padMessage, _firstTile, _dragged, _stage) = (null, null, null, null, false, null);
        _rail.Children.Clear();
        for (var i = 0; i < Names.Length; i++)
            _rail.Children.Add(RailStep(i));
        _back.IsVisible = At != Step.Welcome;
        _skip.IsVisible = At != Step.Done;
        _next.IsEnabled = true;
        _next.Content = At switch
        {
            Step.Welcome => T("Start", "Los geht’s"),
            Step.Dock when !HasDock => T("Continue without a dock", "Ohne Dock weiter"),
            Step.Done => T("Open the editor", "Editor öffnen"),
            _ => T("Next", "Weiter"),
        };
        _body.Content = At switch
        {
            Step.Welcome => Welcome(),
            Step.Dock => Dock_(),
            Step.Layout => Layout_(),
            Step.Key => Key_(),
            Step.Otter => Otter_(),
            Step.Screen => Screen_(),
            Step.Pad => Pad_(),
            _ => Done_(),
        };
    }

    private Control RailStep(int index)
    {
        var (done, current) = (index < (int)At, index == (int)At);
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Height = 32,
            Children =
            {
                new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(done ? 0 : 2),
                    BorderBrush = current ? Ui.AmberLine : Ui.Line, Background = done ? Ui.Ok : Brushes.Transparent,
                    Child = new TextBlock
                    {
                        Text = done ? "✓" : $"{index + 1}", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = done ? Ui.Bg : current ? Ui.AmberInk : Ui.Dim,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    },
                },
                new TextBlock { Text = Names[index], FontSize = 13.5, Foreground = current ? Ui.Text : Ui.Dim, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        if (current)
            AutomationProperties.SetName(row, T($"Step {index + 1} of {Names.Length}: {Names[index]}", $"Schritt {index + 1} von {Names.Length}: {Names[index]}"));
        return row;
    }

    private Control Dock_()
    {
        _dockState = DockState;
        _message = Message();
        var right = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        if (_session.Device is { } device)
        {
            right.Children.Add(Pill(T("Found and working", "Gefunden und bereit"), Ui.Ok, Ui.OkSoft));
            var name = device.Split(" (");
            right.Children.Add(new TextBlock { Text = name[0], FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (name.Length > 1)
                right.Children.Add(Note(name[1].TrimEnd(')')));
            right.Children.Add(Action(T("Light up all keys", "Alle Tasten leuchten lassen"), "WizardTest", async () =>
                Say(await _session.LightTestAsync() ? T("Every key should show its number now.", "Jede Taste sollte jetzt ihre Nummer zeigen.") : T("The dock didn't answer. Unplug it and plug it in again.", "Das Dock hat nicht geantwortet. Steck es ab und wieder an."), Ui.Ok)));
            right.Children.Add(_message);
            return Page(T("Your dock", "Dein Dock"), T("Dockhand found it, and it answers.", "Dockhand hat es gefunden, und es antwortet."), Two(Deck(), right));
        }
        if (_session.DeckNotAllowed)
        {
            right.Children.Add(Pill(T("Found, but not allowed yet", "Gefunden, aber noch nicht erlaubt"), Ui.AmberInk, Ui.AmberSoft));
            right.Children.Add(AllowDeckDialog.Steps());
            return Page(T("Allow your dock", "Erlaub dein Dock"), T("It is plugged in, but Linux doesn't let Dockhand use it yet.", "Es ist angesteckt, aber Linux lässt Dockhand es noch nicht verwenden."), Two(Deck(), right));
        }
        right.Children.Add(Pill(_session.Live ? T("No dock connected", "Kein Dock verbunden") : T("Dockhand isn't running", "Dockhand läuft nicht"), Ui.AmberInk, Ui.AmberSoft));
        if (_session.Live)
        {
            right.Children.Add(Note(OperatingSystem.IsLinux() ? T("Plug it in with its USB cable.", "Steck es mit dem USB-Kabel an.") : T("Plug it in with its USB cable. If it is plugged in, quit the Stream Dock software: only one program can use the dock at a time.", "Steck es mit dem USB-Kabel an. Wenn es angesteckt ist, beende die Stream-Dock-Software: Nur ein Programm kann das Dock gleichzeitig verwenden.")));
            right.Children.Add(Action(T("Check again", "Noch einmal prüfen"), "WizardCheck", async () =>
            {
                await _session.FindDeckAsync();
                if (!HasDock)
                    Say(T("Still no dock. You can carry on without it.", "Noch immer kein Dock. Du kannst ohne weitermachen."), Ui.AmberInk);
            }));
        }
        else
        {
            right.Children.Add(Note(T("The part that talks to the dock runs in the background. Start it, then this page looks for your dock.", "Der Teil, der mit dem Dock spricht, läuft im Hintergrund. Starte ihn, dann sucht diese Seite dein Dock.")));
            right.Children.Add(Action(T("Start Dockhand", "Dockhand starten"), "WizardStart", () =>
            {
                _start();
                Say(T("Starting…", "Startet…"), Ui.Dim);
                return Task.CompletedTask;
            }));
        }
        right.Children.Add(_message);
        return Page(T("No dock found", "Kein Dock gefunden"), T("That's fine. Dockhand works without one, and uses the dock as soon as you plug it in.", "Kein Problem. Dockhand geht auch ohne und verwendet das Dock, sobald du es ansteckst."), Two(Deck(), right));
    }

    private Control Layout_()
    {
        var cards = new List<Control>();
        if (!_firstRun)
            cards.Add(Card("keep", T("Keep mine", "Meine behalten"), T("Nothing changes.", "Nichts ändert sich."), new Viewbox { Child = DeckOf(OwnImage), MaxHeight = 96 }, _layout is null, () => _layout = null));
        foreach (var layout in StarterLayout.All)
        {
            var page = layout.Page;
            var picture = new Viewbox { Child = DeckOf(i => i < page.Keys.Count ? _session.Catalog.Preview(page.Keys[i], _session.DeckStyle, place: i) : null), MaxHeight = 96 };
            cards.Add(Card(layout.Id, layout.Name, layout.Text, picture, _layout == layout.Id, () => _layout = layout.Id));
        }
        return Page(T("Pick a starter layout", "Wähl eine Startbelegung"),
            !_firstRun ? T("A starter layout becomes a new page. Your own pages stay as they are.", "Eine Startbelegung wird zu einer neuen Seite. Deine eigenen Seiten bleiben, wie sie sind.")
                : HasDock ? T("It goes onto your dock when you press Next. You can change every key afterwards.", "Sie kommt auf dein Dock, wenn du „Weiter“ drückst. Danach kannst du jede Taste ändern.")
                : T("It is on your dock as soon as you plug it in. You can change every key afterwards.", "Sie ist auf deinem Dock, sobald du es ansteckst. Danach kannst du jede Taste ändern."), SideBySide(cards));
    }

    private Control Key_()
    {
        ShowDeckPage();
        _keyIndex ??= _session.FirstEmptyKey;
        _message = Message();
        if (_keyIndex is not { } index)
            return Page(T("Place your first key", "Belege deine erste Taste"), T("Every key on this page is taken, so there is nothing to practise on here.", "Auf dieser Seite ist jede Taste belegt, hier gibt es also nichts zu üben."),
                Two(Deck(), new TextBlock
                {
                    Text = T("In the editor, drag a tile from the shelf at the bottom onto any key. Drop it on the top half for the display, the bottom half for the press, or the middle for both.", "Zieh im Editor eine Kachel aus der Leiste unten auf eine Taste. Lass sie auf der oberen Hälfte los für die Anzeige, auf der unteren fürs Drücken, oder in der Mitte für beides."),
                    TextWrapping = TextWrapping.Wrap, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center,
                }));

        var shelf = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        foreach (var tile in Tiles)
        {
            var button = Tile(tile.Icon, tile.Name, () => Place(tile.Action, tile.Name, tile.Settings));
            button.Name = "WizardTile_" + tile.Action;
            _firstTile ??= button;
            shelf.Children.Add(button);
        }
        if (_placed is not null)
            Say(T("Nice. That is all there is to it.", "Schön. Mehr ist es nicht."), Ui.Ok);
        var right = new StackPanel
        {
            Spacing = 14, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Border { Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Child = shelf, HorizontalAlignment = HorizontalAlignment.Left },
                _message,
                Note(T("In the editor, click a key to change what it shows or does. The shelf there has many more tiles.", "Klick im Editor auf eine Taste, um zu ändern, was sie zeigt oder tut. In der Leiste dort sind noch viel mehr Kacheln.")),
            },
        };
        return Page(T("Place your first key", "Belege deine erste Taste"), T("This is the one gesture to learn. Take a tile from the shelf and drop it on the glowing key.", "Das ist der eine Handgriff, den du brauchst. Nimm eine Kachel aus der Leiste und lass sie auf der leuchtenden Taste los."), Two(Deck(index), right));
    }

    private Button? _firstTile;

    /// <summary>Counts the pages shown, so that a tile on its way notices that the user went on.</summary>
    private int _watching;

    internal static TimeSpan Flight { get; set; } = TimeSpan.FromMilliseconds(1100);
    internal static TimeSpan Look { get; set; } = TimeSpan.FromMilliseconds(1800);

    /// <summary>
    /// "Next" without a key placed: the first tile flies onto the glowing key while the user watches, stays
    /// there for a moment, and then the wizard goes on.
    /// </summary>
    private async Task PlaceByItselfAsync()
    {
        var tile = Tiles[0];
        var turn = _watching;
        bool Gone() => turn != _watching || At != Step.Key || TopLevel.GetTopLevel(this) is null;
        (_next.IsEnabled, _back.IsEnabled) = (false, false);
        try
        {
            if (Middle(_firstTile) is { } from && Middle(_target) is { } to)
            {
                Say(T("Watch: this is how a key gets its job.", "Schau zu: So bekommt eine Taste ihre Aufgabe."), Ui.AmberInk);
                var ghost = Ghost(tile.Icon);
                _dragLayer.Children.Clear();
                _dragLayer.Children.Add(ghost);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.Elapsed < Flight)
                {
                    var part = clock.Elapsed / Flight;
                    var eased = part * part * (3 - 2 * part);
                    var at = from + (to - from) * eased;
                    Canvas.SetLeft(ghost, at.X - 26);
                    Canvas.SetTop(ghost, at.Y - 26);
                    Glow(IsOverTarget(at));
                    await Task.Delay(16);
                    if (Gone())
                        return;
                }
            }
            if (_placed is null)
                Place(tile.Action, tile.Name, tile.Settings);
        }
        finally
        {
            _dragLayer.Children.Clear();
            (_next.IsEnabled, _back.IsEnabled) = (true, true);
        }
        await Task.Delay(Look);
        if (!Gone())
            Go(At + 1);
    }

    private Point? Middle(Control? control) => control?.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), this);

    private static Border Ghost(string icon) => new() { Width = 52, Height = 52, CornerRadius = new CornerRadius(12), Background = Ui.Amber, Opacity = 0.9, Child = FormPanel.IconView(icon, 26) };

    private void Place(string action, string name, string? settings)
    {
        if (_keyIndex is not { } index)
            return;
        ShowDeckPage();
        var key = DeckControl.Key(index);
        _session.Clear(key);
        _session.SetAction(key, action);
        if (settings is not null)
            _session.SetSettings(key, System.Text.Json.JsonDocument.Parse(settings).RootElement);
        _session.Select(key);
        _placed = name;
        Show();
        Focus(_next);
    }

    private Control Screen_()
    {
        var tray = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Strong(T("The tray icon", "Das Symbol im Infobereich")),
                Note(T("It sits near the clock, perhaps behind the ^ arrow. While no dock is plugged in, a click opens the on-screen deck. With a dock, right-click it.", "Es sitzt bei der Uhr, vielleicht hinter dem Pfeil ^. Ohne angestecktes Dock öffnet ein Klick das Deck am Bildschirm. Mit Dock nimm den Rechtsklick.")),
                TrayPicture(),
            },
        };
        var chord = (_session.Document.Profile.Popup ?? new PopupSettings()).Hotkey;
        var keys = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var part in Keys(chord ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            keys.Children.Add(KeyCap(part));
        var shortcut = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Strong(T("The shortcut", "Das Tastenkürzel")),
                chord is { Length: > 0 } ? keys : Note(T("You have none right now. Settings, On-screen deck sets one.", "Du hast gerade keines. Unter „Einstellungen“, „Deck am Bildschirm“ legst du eines fest.")),
                Note(T("Opens the same keys on your screen, from anywhere. Use the mouse, the arrow keys or 1 to 9.", "Öffnet dieselben Tasten am Bildschirm, von überall. Nimm die Maus, die Pfeiltasten oder 1 bis 9.")),
                new Border { Child = Deck(), MaxWidth = 210, HorizontalAlignment = HorizontalAlignment.Left },
            },
        };
        return Page(T("Using Dockhand without the dock", "Dockhand ohne das Dock"), HasDock ? T("Away from your desk, or the dock unplugged? Two ways to the same keys.", "Nicht am Schreibtisch, oder das Dock ist abgesteckt? Zwei Wege zu denselben Tasten.") : T("Two ways to your keys while no dock is plugged in.", "Zwei Wege zu deinen Tasten, solange kein Dock angesteckt ist."), Two(tray, shortcut));
    }

    private Control Pad_()
    {
        var title = T("Do you use an extra pad?", "Verwendest du ein zusätzliches Pad?");
        var text = T("A macro pad or a second keyboard whose keys send shortcuts. Dockhand gives it a page of its own.", "Ein Makro-Pad oder eine zweite Tastatur, deren Tasten Tastenkürzel senden. Dockhand gibt ihm eine eigene Seite.");
        if (_wantsPad is null or false)
        {
            return Page(title, text, SideBySide(
            [
                Card("yes", T("Yes, set one up", "Ja, einrichten"), T("Takes about 20 seconds.", "Dauert etwa 20 Sekunden."), null, false, () => _wantsPad = true),
                Card("no", T("No, not now", "Nein, jetzt nicht"), T("Add one later with + Pad at the top.", "Später geht es oben mit „+ Pad“."), null, _wantsPad == false, () => _wantsPad = false),
            ]));
        }
        var sides = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var side in PadSides)
        {
            var button = Ui.Button($"{side} × {side}", "tab");
            button.Name = $"WizardPad{side}";
            button.Classes.Set("selected", side == _padSide);
            button.Click += (_, _) =>
            {
                _padSide = side;
                Show();
            };
            sides.Children.Add(button);
        }
        _padMessage = new TextBlock
        {
            Name = "WizardHeard", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Text = _padChord is null ? T("Press the first key on your pad…", "Drück die erste Taste auf deinem Pad…") : T($"Heard {_padChord}. That is pad key 1.", $"{Keys(_padChord)} gehört. Das ist Taste 1 des Pads."), Foreground = _padChord is null ? Ui.Dim : Ui.Text,
        };
        var none = Ui.Link(T("I don't have one after all", "Ich habe doch keines"), "WizardNoPad");
        none.Click += (_, _) =>
        {
            (_wantsPad, _padChord) = (false, null);
            Show();
        };
        var left = new StackPanel
        {
            Spacing = 12, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Note(T("Size of the pad", "Größe des Pads")), sides,
                new Border
                {
                    BorderBrush = _padChord is null ? Ui.Line : Ui.Ok, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 16), Child = _padMessage,
                },
                Note(T("You set the other keys, another size and knobs in the editor, on the pad's own page.", "Die anderen Tasten, eine andere Größe und Regler stellst du im Editor ein, auf der eigenen Seite des Pads.")),
                none,
            },
        };
        var keys = new UniformGrid { Columns = _padSide, Rows = _padSide };
        for (var i = 0; i < _padSide * _padSide; i++)
        {
            var heard = i == 0 && _padChord is not null;
            keys.Children.Add(new Border
            {
                Width = 48, Height = 48, Margin = new Thickness(4), CornerRadius = new CornerRadius(9), Background = Ui.DeckCap,
                BorderBrush = heard ? Ui.DeckOk : Ui.DeckCapLine, BorderThickness = new Thickness(heard ? 2 : 1),
                Child = heard ? new TextBlock { Text = "1", Foreground = Ui.DeckText, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
            });
        }
        return Page(title, text, Two(left, new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = Body(keys) }));
    }

    /// <summary>While the pad step waits: takes the shortcut the pad sent. True if the key press was used.</summary>
    private bool HearPad(Key key, KeyModifiers modifiers)
    {
        if (At != Step.Pad || _wantsPad != true || ChordCapture.Format(key, modifiers) is not { } chord)
            return false;
        // Windows takes the shortcut away from every other app, so a plain letter would be gone from the keyboard.
        if ((modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0 && key is < Key.F13 or > Key.F24)
        {
            if (key is Key.Tab or Key.Enter or Key.Space)
                return false; // moving through this page with the keyboard
            SayPad(T($"That sent {chord}, which your keyboard needs too. Set the pad's key to something like Ctrl+Alt+Shift+F12, then press it again.", $"Das hat {Keys(chord)} gesendet, und das braucht deine Tastatur auch. Stell die Taste des Pads auf etwas wie Strg+Alt+Umschalt+F12 und drück sie noch einmal."));
            return true;
        }
        if (Taken(chord))
        {
            SayPad(T($"{chord} is in use in Dockhand already. Set the pad's key to another shortcut, then press it again.", $"{Keys(chord)} wird in Dockhand schon verwendet. Stell die Taste des Pads auf ein anderes Tastenkürzel und drück sie noch einmal."));
            return true;
        }
        _padChord = chord;
        Show();
        Focus(_next);
        return true;
    }

    private bool Taken(string chord)
    {
        bool Same(string? other) => string.Equals(other?.Replace(" ", ""), chord, StringComparison.OrdinalIgnoreCase);
        var profile = _session.Document.Profile;
        var own = _padPage is { } page ? profile.Pages.GetValueOrDefault(page)?.Keys.FirstOrDefault()?.Chord : null;
        return Same((profile.Popup ?? new PopupSettings()).Hotkey) || (!Same(own) && profile.AllInputs().Any(i => Same(i.Chord)));
    }

    private Control Done_()
    {
        var done = new List<string>
        {
            HasDock ? T($"Your dock works: {_session.Device!.Split(" (")[0]}", $"Dein Dock funktioniert: {_session.Device!.Split(" (")[0]}") : T("Dockhand works without a dock, and uses it once you plug it in", "Dockhand geht ohne Dock und verwendet es, sobald du es ansteckst"),
            _layoutPage is not null ? T($"Starter layout: {StarterLayout.All.First(l => l.Id == _appliedLayout).Name}", $"Startbelegung: {StarterLayout.All.First(l => l.Id == _appliedLayout).Name}") : T("Your own layout, as it was", "Deine eigene Belegung, wie sie war"),
        };
        if (_placed is not null)
            done.Add(T($"Your first key: {_placed}", $"Deine erste Taste: {_placed}"));
        if ((_session.Document.Profile.Popup ?? new PopupSettings()).Hotkey is { Length: > 0 } hotkey)
            done.Add(T($"On-screen deck: {hotkey}, or the tray icon", $"Deck am Bildschirm: {Keys(hotkey)} oder das Symbol im Infobereich"));
        if (_padPage is not null)
            done.Add(_padChord is null ? T($"Extra pad: {_padSide} × {_padSide}. Its keys still need their shortcuts: use Record on its page", $"Zusätzliches Pad: {_padSide} × {_padSide}. Seine Tasten brauchen noch ihre Tastenkürzel: Nimm „Aufnehmen“ auf seiner Seite")
                : T($"Extra pad: {_padSide} × {_padSide}, first key learned", $"Zusätzliches Pad: {_padSide} × {_padSide}, erste Taste gelernt"));
        var list = List([.. done]);
        list.Children.Add(new Border { Height = 8 });
        list.Children.Add(Note(T("The ? at the top right opens this again.", "Das ? rechts oben öffnet das hier wieder.")));
        return Page(T("You're all set", "Alles bereit"), T("Here is what is ready.", "Das ist eingerichtet."), list);
    }

    // ---- parts ----

    private static Control Page(string title, string text, Control content)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        var sub = new TextBlock { Text = text, Foreground = Ui.Dim, FontSize = 14.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 20) };
        Grid.SetRow(sub, 1);
        Grid.SetRow(content, 2);
        grid.Children.Add(Heading(title));
        grid.Children.Add(sub);
        grid.Children.Add(content);
        return grid;
    }

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 25, FontWeight = FontWeight.Bold, FontFamily = Ui.DisplayFont, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Strong(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeight.SemiBold };

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 13, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Message() => new() { Name = "WizardMessage", FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, MinHeight = 36 };

    private void Say(string text, IBrush color)
    {
        if (_message is { } message)
            (message.Text, message.Foreground) = (text, color);
    }

    private void SayPad(string text)
    {
        if (_padMessage is { } message)
            (message.Text, message.Foreground) = (text, Ui.AmberInk);
    }

    private static StackPanel List(params string[] lines)
    {
        var list = new StackPanel { Spacing = 12 };
        foreach (var line in lines)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,*") };
            var text = new TextBlock { Text = line, FontSize = 14.5, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(text, 1);
            row.Children.Add(new TextBlock { Text = "✓", Foreground = Ui.Ok, FontWeight = FontWeight.Bold, FontSize = 14.5 });
            row.Children.Add(text);
            list.Children.Add(row);
        }
        return list;
    }

    private static Control Two(Control left, Control right) => SideBySide([left, right], 28);

    private static Grid SideBySide(IReadOnlyList<Control> parts, double gap = 12)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(',', parts.Select(_ => "*"))), ColumnSpacing = gap, Margin = new Thickness(0, 0, 3, 0) }; // rounding would cut the last border off
        for (var i = 0; i < parts.Count; i++)
        {
            Grid.SetColumn(parts[i], i);
            grid.Children.Add(parts[i]);
        }
        return grid;
    }

    private static Control Pill(string text, IBrush color, IBrush background) => new Border
    {
        Background = background, CornerRadius = new CornerRadius(99), Padding = new Thickness(12, 6), HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock { Text = "●  " + text, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = color },
    };

    private static Button Action(string text, string name, Func<Task> run)
    {
        var button = Ui.Button(text, "ghost");
        button.Name = name;
        button.Background = Ui.Raised;
        button.Padding = new Thickness(16, 9);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            await run();
            button.IsEnabled = true;
        };
        return button;
    }

    private Button Card(string id, string title, string text, Control? picture, bool selected, Action choose)
    {
        var content = new StackPanel { Spacing = 5 };
        if (picture is not null)
        {
            picture.Margin = new Thickness(0, 0, 0, 7);
            content.Children.Add(picture);
        }
        content.Children.Add(Strong(title));
        content.Children.Add(Note(text));
        var card = Ui.Button("", "ghost");
        card.Name = "WizardCard_" + id;
        card.Content = content;
        card.Padding = new Thickness(13);
        card.CornerRadius = new CornerRadius(14);
        card.BorderThickness = new Thickness(2);
        card.BorderBrush = selected ? Ui.AmberLine : Ui.Line;
        card.Background = selected ? Ui.AmberSoft : Ui.Raised;
        card.HorizontalAlignment = HorizontalAlignment.Stretch;
        card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Classes.Set("active", selected);
        AutomationProperties.SetName(card, selected ? T($"{title}, chosen", $"{title}, gewählt") : title);
        card.Click += (_, _) =>
        {
            choose();
            Show();
            Focus(_next);
        };
        return card;
    }

    /// <summary>A tile that is dragged onto the glowing key. A click, or Enter, puts it there as well.</summary>
    private Button Tile(string icon, string name, Action place)
    {
        var tile = Ui.Button("", "ghost", T("Drag it onto the glowing key", "Zieh es auf die leuchtende Taste"));
        tile.Width = 78;
        tile.Padding = new Thickness(4, 10);
        tile.Background = Ui.Raised;
        tile.HorizontalContentAlignment = HorizontalAlignment.Center;
        tile.Cursor = new Cursor(StandardCursorType.Hand);
        AutomationProperties.SetName(tile, name);
        tile.Content = new StackPanel
        {
            Spacing = 7, IsHitTestVisible = false,
            Children = { FormPanel.IconView(icon, 24) ?? new Border { Height = 24 }, new TextBlock { Text = name, FontSize = 11.5, Foreground = Ui.Text, HorizontalAlignment = HorizontalAlignment.Center } },
        };
        Point? from = null;
        tile.AddHandler(PointerPressedEvent, (_, e) =>
        {
            _dragged = false;
            from = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? e.GetPosition(this) : null;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        tile.AddHandler(PointerMovedEvent, (_, e) =>
        {
            var at = e.GetPosition(this);
            if (from is not { } start || (!_dragged && Math.Abs(at.X - start.X) + Math.Abs(at.Y - start.Y) < 8))
                return;
            _dragged = true;
            var ghost = Ghost(icon);
            Canvas.SetLeft(ghost, at.X - 26);
            Canvas.SetTop(ghost, at.Y - 26);
            _dragLayer.Children.Clear();
            _dragLayer.Children.Add(ghost);
            Glow(IsOverTarget(at));
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        tile.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            var dropped = _dragged && IsOverTarget(e.GetPosition(this));
            EndDrag();
            if (dropped)
                Dispatcher.UIThread.Post(place); // afterwards: it rebuilds the page this event still runs in
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        tile.AddHandler(PointerCaptureLostEvent, (_, _) => EndDrag(), RoutingStrategies.Direct | RoutingStrategies.Bubble, handledEventsToo: true);
        tile.Click += (_, _) =>
        {
            if (!_dragged)
                place();
        };
        return tile;

        void EndDrag()
        {
            from = null;
            _dragLayer.Children.Clear();
            Glow(false);
            Dispatcher.UIThread.Post(() => _dragged = false); // after the click that may follow right now
        }
    }

    private bool IsOverTarget(Point at) =>
        _target is { } target && target.TranslatePoint(default, this) is { } start && target.TranslatePoint(new Point(target.Bounds.Width, target.Bounds.Height), this) is { } end
            && new Rect(start, end).Contains(at);

    private void Glow(bool over)
    {
        if (_target is Border target)
            target.BorderBrush = over ? Ui.DeckOk : Ui.Amber;
    }

    /// <summary>What a key of the page in view shows; null for an empty one.</summary>
    private byte[]? OwnImage(int key) => _session.IsUsed(DeckControl.Key(key)) || _session.GroupCell(key) is not null ? _session.KeyImage(key) : null;

    private Control Deck(int? target = null) => new Viewbox { Child = DeckOf(OwnImage, target), StretchDirection = StretchDirection.DownOnly };

    /// <summary>A small picture of the dock with these key images; <paramref name="target"/> is the key to drop on.</summary>
    private Control DeckOf(Func<int, byte[]?> image, int? target = null)
    {
        var keys = new UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < _session.Keys; i++)
        {
            Control face = image(i) is { } png
                ? new Image { Source = new Bitmap(new MemoryStream(png)), Stretch = Stretch.UniformToFill }
                : new TextBlock { Text = "+", FontSize = 20, Foreground = Ui.DeckNotch, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var key = new Border
            {
                Width = 66, Height = 66, Margin = new Thickness(3), Padding = new Thickness(2), CornerRadius = new CornerRadius(12), Background = Ui.Bezel, BorderThickness = new Thickness(2.5),
                BorderBrush = i == target ? _placed is null ? Ui.Amber : Ui.DeckOk : Brushes.Transparent,
                BoxShadow = i == target && _placed is null ? BoxShadows.Parse("0 0 14 2 #90F59E0B") : default,
                Child = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = face },
            };
            if (i == target)
                _target = key;
            keys.Children.Add(key);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { keys, Knobs() } };
        return Body(row);

        static Control Knobs() => new StackPanel
        {
            Spacing = 12, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Knob(62),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Children = { Knob(30), Knob(30) } },
            },
        };

        static Control Knob(double size) => new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Ui.DeckKnob, BorderBrush = Ui.DeckKnobLine, BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new Border { Width = 3, Height = size / 5, CornerRadius = new CornerRadius(1.5), Background = Ui.DeckNotch, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) },
        };
    }

    private static Border Body(Control content) => new()
    {
        Background = Ui.DeckBody, BorderBrush = Ui.DeckLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(20), Padding = new Thickness(14), Child = content,
    };

    private static Control KeyCap(string text) => new Border
    {
        Background = Ui.Surface, BorderBrush = Ui.FieldLine, BorderThickness = new Thickness(1, 1, 1, 3), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 3),
        Child = new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeight.SemiBold },
    };

    private static Control TrayPicture()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(new TextBlock { Text = "^", Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center });
        if (typeof(Wizard).Assembly.GetManifestResourceStream("dockhand.png") is { } icon)
            row.Children.Add(new Border { Padding = new Thickness(4), CornerRadius = new CornerRadius(6), Background = Ui.AmberSoft, Child = new Image { Source = new Bitmap(icon), Width = 20, Height = 20 } });
        row.Children.Add(new TextBlock { Text = "14:32", Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        return new Border { Background = Ui.Surface, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8), Child = row, Margin = new Thickness(0, 6, 0, 0) };
    }
}
