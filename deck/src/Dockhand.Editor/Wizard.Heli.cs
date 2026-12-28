using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Actions.Now;
using static Dockhand.Core.Texts;
using Control = Avalonia.Controls.Control;
using DeckControl = Dockhand.Device.Control;

namespace Dockhand.Editor;

/// <summary>Helpmut in the wizard: he says hello on the first page, and shows which key he visits after the first one.</summary>
internal sealed partial class Wizard
{
    /// <summary>Feierabend introduced him already, so he is short about it and comes small.</summary>
    private bool _knowsHim;

    private bool _heliAsked;
    private HeliStage? _stage;

    /// <summary>For tests: his pictures at a fixed moment.</summary>
    internal HeliStage? Stage => _stage;

    internal bool KnowsHim
    {
        get => _knowsHim;
        set
        {
            _knowsHim = value;
            if (At is Step.Welcome or Step.Heli)
                Show();
        }
    }

    /// <summary>Asks the deck whether Feierabend introduced him.</summary>
    private async Task AskWhetherKnownAsync()
    {
        if (_heliAsked)
            return;
        _heliAsked = true;
        if ((await _session.TogetherAsync())?.Met == true)
            Dispatcher.UIThread.Post(() => KnowsHim = true);
    }

    private Control Welcome()
    {
        _ = AskWhetherKnownAsync();
        var words = new StackPanel { Spacing = 10, Width = 350, HorizontalAlignment = HorizontalAlignment.Left };
        words.Children.Add(Heading(_knowsHim ? T("Good to see you again!", "Schön, dich wiederzusehen!") : T("Hi, I’m Helpmut!", "Hallo, ich bin Helpmut!")));
        void Say(string text, IBrush color) => words.Children.Add(new TextBlock { Text = text, FontSize = 14.5, Foreground = color, TextWrapping = TextWrapping.Wrap });
        if (_knowsHim)
        {
            Say(T("You know me from Feierabend. I can help on your deck, too.", "Du kennst mich aus Feierabend. Ich helfe dir auch auf deinem Deck."), Ui.Text);
        }
        else
        {
            Say(T("My friends call me Heli.", "Meine Freunde nennen mich Heli."), Ui.Text);
            Say(T("I come from a tribe of very friendly otters, and we love to help.", "Ich komme aus einer Sippe sehr freundlicher Otter, und wir helfen für unser Leben gern."), Ui.Text);
            Say(T("I live on the meadow in Feierabend, and I love to visit.", "Ich wohne auf der Wiese in Feierabend und bin gern zu Besuch."), Ui.Text);
        }
        Say(T("Let’s set up your deck together. It takes about a minute, and you can change everything later.", "Richten wir dein Deck gemeinsam ein. Es dauert etwa eine Minute, und du kannst später alles ändern."), Ui.Dim);
        var list = List(T("See if your dock is found", "Schauen, ob dein Dock gefunden wird"), T("Pick a starter layout", "Eine Startbelegung wählen"),
            T("Drag your first tile onto a key", "Die erste Kachel auf eine Taste ziehen"), T("Meet me on your deck", "Mich auf deinem Deck treffen"));
        list.Margin = new Thickness(0, 14, 0, 0);
        words.Children.Add(list);

        var picture = new Canvas { Width = 270, Height = 400, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        void Put(Control what, double x, double y)
        {
            Canvas.SetLeft(what, x);
            Canvas.SetTop(what, y);
            picture.Children.Add(what);
        }
        if (!_knowsHim) // the others of his tribe, small and pale behind him
        {
            foreach (var (name, x, y) in new[] { ("grey", -10, 130), ("frido", 46, 92), ("dark", 134, 94), ("sand", 190, 132) })
                Put(new Image { Source = OtterArt.Picture("tribe-" + name), Width = 92, Opacity = 0.42 }, x, y);
        }
        _stage = new HeliStage(_knowsHim) { Name = "WizardHeli", Width = 256, Height = 256 };
        Put(_stage, 7, 142);
        return new Grid { Children = { words, picture } };
    }

    private int? NowKey => Enumerable.Range(0, _session.Keys).Where(i => _session.SlotOf(DeckControl.Key(i))?.Action == NowAction.Id).Select(i => (int?)i).FirstOrDefault();

    /// <summary>True while the key that shows what needs you is there, and he visits it.</summary>
    private bool HeliLives => NowKey is { } key
        && !(_session.SlotOf(DeckControl.Key(key))!.Settings is { ValueKind: JsonValueKind.Object } settings && settings.TryGetProperty("quiet", out var quiet) && quiet.GetString() != NowSettings.Heli);

    private Control Heli_()
    {
        ShowDeckPage();
        // On your own pages nothing changes by itself; there you switch him on.
        if (_firstRun && NowKey is null && _session.FirstEmptyKey is not null)
            LetHeliLive(true);
        _ = _session.HeliWasIntroducedAsync();

        var (key, lives) = (NowKey, HeliLives);
        var deck = Deck(key);
        if (_target is Border border)
            (border.BorderBrush, border.BoxShadow) = (Brushes.Transparent, default);
        _stage = new HeliStage(_knowsHim) { Name = "WizardHeli", Key = (_target as Border)?.Child, Lives = lives };

        var toggle = new ToggleSwitch { Name = "WizardHeliLives", IsChecked = lives, IsEnabled = key is not null || _session.FirstEmptyKey is not null, OnContent = "", OffContent = "", MinWidth = 0, Margin = new Thickness(0, -6, 4, -6) };
        var label = T("Heli visits this key", "Heli besucht diese Taste");
        AutomationProperties.SetName(toggle, label);
        toggle.IsCheckedChanged += (_, _) =>
        {
            LetHeliLive(toggle.IsChecked == true);
            Show();
            Focus(_next);
        };
        var right = new StackPanel
        {
            Spacing = 14, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                deck,
                toggle.IsEnabled
                    ? new StackPanel { Orientation = Orientation.Horizontal, Children = { toggle, new TextBlock { Text = label, FontSize = 14, VerticalAlignment = VerticalAlignment.Center } } }
                    : Note(T("Every key on this page is taken. Drag “Right now” from the shelf onto a key, and I visit you there.", "Auf dieser Seite ist jede Taste belegt. Zieh „Gerade jetzt“ aus der Leiste auf eine Taste, dann besuche ich dich dort.")),
                Note(T("When something needs you, I call you. Press my key to deal with it, or hold it for “not now”.", "Wenn dich etwas braucht, rufe ich dich. Drück meine Taste, um es zu erledigen, oder halt sie für „jetzt nicht“.")),
            },
        };
        var again = Ui.Link(T("Show me again", "Noch einmal zeigen"), "WizardHeliAgain");
        again.IsVisible = lives;
        again.HorizontalAlignment = HorizontalAlignment.Left;
        again.VerticalAlignment = VerticalAlignment.Bottom;
        var stage = _stage;
        again.Click += (_, _) => stage.Again();

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("42*,58*"), Children = { right, again } };
        Grid.SetColumn(right, 1);
        return Page(T("This is where I visit you", "Hier besuche ich dich"),
            _knowsHim ? T("Keys are tiny, so I come small, the way you know me.", "Tasten sind winzig, also komme ich klein, so wie du mich kennst.") : T("Keys are tiny, so I make myself small. Watch this.", "Tasten sind winzig, also mache ich mich klein. Schau her."),
            new Grid { Children = { columns, _stage } });
    }

    private void LetHeliLive(bool lives)
    {
        var key = NowKey;
        if (key is null)
        {
            if (!lives || _session.FirstEmptyKey is not { } free)
                return;
            _session.SetAction(DeckControl.Key(free), NowAction.Id);
            key = free;
        }
        var control = DeckControl.Key(key.Value);
        var settings = _session.SlotOf(control)?.Settings is { ValueKind: JsonValueKind.Object } own ? System.Text.Json.Nodes.JsonObject.Create(own)! : [];
        if (lives)
            settings.Remove("quiet");
        else
            settings["quiet"] = NowSettings.Clock;
        _session.SetSettings(control, settings.Count == 0 ? null : JsonSerializer.SerializeToElement(settings));
    }
}
