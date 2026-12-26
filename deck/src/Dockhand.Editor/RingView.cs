using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Dockhand.Core.Configuration;
using Dockhand.Core.Rings;

namespace Dockhand.Editor;

/// <summary>
/// The ring in the middle of the editor, as it opens at the pointer: moving over it lights up what would be
/// chosen, and a click opens that slice's settings.
/// </summary>
internal sealed class RingView : StackPanel
{
    private readonly EditorSession _session;
    private readonly WrapPanel _tabs = new() { Name = "RingTabs", HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Image _picture = new() { Name = "RingPicture", Width = Side, Height = Side, Cursor = new Cursor(StandardCursorType.Hand) };
    private readonly TextBlock _opens = new() { Name = "RingOpens", Foreground = Ui.Dim, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };

    private const double Side = 2 * RingPicture.Radius;

    /// <summary>The slices on the ring with their place in the profile's list; -1 for a page's keys.</summary>
    private List<(RingSlice Slice, int Index)> _shown = [];
    private IReadOnlyList<RingFace> _faces = [];
    private RingChoice? _hover;
    private string? _drawn;
    private string? _tabKey;

    public RingView(EditorSession session)
    {
        _session = session;
        Spacing = 10;
        HorizontalAlignment = HorizontalAlignment.Center;
        var change = Ui.Link("Change", "RingChangeOpening");
        change.Click += (_, _) => _session.ShowRingOpening(true);
        Children.Add(new Border
        {
            Background = Ui.Surface, BorderBrush = Ui.LineSoft, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(4),
            Child = _tabs, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 640,
        });
        // Transparent, so that the pointer is also seen between the pieces.
        Children.Add(new Border { Background = Brushes.Transparent, Child = _picture, HorizontalAlignment = HorizontalAlignment.Center });
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, Children = { _opens, change } });

        _picture.PointerMoved += (_, e) =>
        {
            var at = e.GetPosition(_picture);
            _hover ??= new RingChoice([.. _faces.Select(f => f.Fan.Count)]);
            var fan = SelectedPlace;
            if (_hover.Slice < 0 && fan.Entry < 0 && fan.Slice >= 0 && _faces[fan.Slice].Fan.Count > 0)
                _hover.Turn(fan.Slice + 1); // its fan is on show, so it can be reached
            _hover.Point((float)(at.X - Side / 2), (float)(at.Y - Side / 2), still: true);
            Draw();
        };
        _picture.PointerExited += (_, _) =>
        {
            _hover = null;
            Draw();
        };
        _picture.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            if (_hover is not { Slice: >= 0 } at || at.Slice >= _shown.Count || _shown[at.Slice].Index is < 0 and var none)
                return;
            var (slice, index) = _shown[at.Slice];
            if (slice.Fan is not { } entries)
                _session.OpenOnRing(index);
            else
                _session.OpenRingFan(index, at.Entry < 0 ? -1 : VisibleIndex(entries, at.Entry));
        };
    }

    private static int VisibleIndex(List<RingSlice> items, int shown) =>
        items.Select((s, i) => (s, i)).Where(x => !x.s.Hidden).Select(x => x.i).ElementAtOrDefault(shown);

    /// <summary>What the sidebar has open, as a place on the ring.</summary>
    private (int Slice, int Entry) SelectedPlace
    {
        get
        {
            var fan = _session.RingFan;
            var slice = _shown.FindIndex(s => s.Index >= 0 && s.Index == (fan >= 0 ? fan : _session.RingItem));
            if (fan < 0 || slice < 0 || _shown[slice].Slice.Fan is not { } entries || entries.ElementAtOrDefault(_session.RingItem) is not { Hidden: false } open)
                return (slice, -1);
            return (slice, entries.Where(s => !s.Hidden).ToList().IndexOf(open));
        }
    }

    public void Refresh()
    {
        var ring = _session.AppRing;
        var profile = _session.Document.Profile;
        var tabKey = string.Join('\n', _session.Ring.Rings.Select(r => r.Name)) + "|" + _session.RingIndex;
        if (tabKey != _tabKey)
        {
            _tabKey = tabKey;
            _tabs.Children.Clear();
            for (var i = 0; i < _session.Ring.Rings.Count; i++)
            {
                var index = i;
                var tab = Ui.Button(_session.Ring.Rings[i].Name, "tab");
                tab.Name = $"RingTab_{i}";
                tab.Padding = new Thickness(12, 5);
                tab.Classes.Set("selected", i == _session.RingIndex);
                tab.Click += (_, _) => _session.SelectRing(index);
                _tabs.Children.Add(tab);
            }
            var add = Ui.Button("+", "ghost", "Add a ring for another program");
            add.Name = "AddRing";
            add.Padding = new Thickness(10, 4);
            add.Click += (_, _) => _session.AddAppRing();
            _tabs.Children.Add(add);
        }
        var visible = ring.Shown(profile);
        _shown = [.. visible.Select(s => (s, ring.Page is null ? ring.Slices.IndexOf(s) : -1))];
        _faces = [.. visible.Select(s => _session.Catalog.FaceOf(s, ring, profile))];
        _hover = null;
        var ways = _session.Ring.Open!.Select(o => RingInput.TryParse(o.Input, out var input) ? Way(o.How, input.Value) : null).OfType<string>().ToList();
        _opens.Text = ways.Count == 0 ? "Only a key or knob of the deck opens it." : "Opens when you " + string.Join(", or ", ways) + ".";
        Draw();
    }

    private static string Way(string how, RingInput input)
    {
        var name = input.IsMouse ? input.Describe().Replace("Middle", "middle").Replace("Right", "right").Replace("Left", "left").Replace("Back", "back").Replace("Forward", "forward") : input.Describe();
        name = input is { IsMouse: true, Modifiers: RingModifiers.None } ? "the " + name : name;
        return how switch { RingTrigger.Hold => "hold ", RingTrigger.Double => input.IsMouse ? "double-click " : "press ", _ => input.IsMouse ? "click " : "press " } + name
            + (how == RingTrigger.Double && !input.IsMouse ? " twice" : "");
    }

    private void Draw()
    {
        var ring = _session.AppRing;
        var (slice, entry) = _hover is { Slice: >= 0 } at ? (at.Slice, at.Entry) : SelectedPlace;
        var key = $"{slice}|{entry}|{ring.Name}|{ring.Color}|{_session.LookKey}|{string.Join('\n', _shown.Select(s => RingSlice.KeyOf(s.Slice)))}|{MenusKey()}";
        if (key == _drawn)
            return;
        _drawn = key;
        _picture.Source = new Bitmap(new MemoryStream(ActionCatalogView.Preview(ring, _faces, slice, entry, _session.PanelStyle)));
    }

    private string MenusKey() => string.Join('\n', _shown.Select(s => s.Slice.Menu).OfType<string>().Distinct().Select(m => _session.MenuOf(m)).OfType<DeckMenu>().Select(DeckMenu.KeyOf));
}
