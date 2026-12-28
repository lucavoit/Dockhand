using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Dockhand.Core.Configuration;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The holiday themes under Deck: choosing one, how much it moves, and when it comes on by itself.</summary>
internal sealed partial class Inspector
{
    private static string DayName(DateOnly day) => day.ToString(T("d MMMM", "d. MMMM"), Culture);

    private void BuildHolidayCards()
    {
        _panel.Children.Add(new TextBlock { Text = T("Holidays", "Feiertage"), FontSize = 15, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont, Margin = new Thickness(2, 8, 0, 0) });
        var cards = new UniformGrid { Columns = 2, ColumnSpacing = 10, RowSpacing = 10 };
        foreach (var (name, theme) in Themes.Holidays)
            cards.Children.Add(ThemeCard("Theme_" + name.Replace(" ", ""), name, theme, Themes.Same(name, _session.ThemeName), () => _session.UseTheme(name)));
        _panel.Children.Add(cards);
        var on = Holiday.All.Where(h => _session.Holidays.DatesOf(h).On).Select(h => Of(h.Name)).ToList();
        Section(null).Children.Add(new StackPanel { Margin = new Thickness(-8, -6), Children = { ScreenRow(DeckScreen.Dates, T("Switch on by date", "Nach Datum einschalten"), on.Count == 0 ? T("Off", "Aus") : string.Join(", ", on)) } });
    }

    private void BuildHoliday()
    {
        DeckHead(_session.ThemeTitle);
        var holiday = Holiday.Find(_session.Theme.Scene)!;

        var movement = Section(null);
        movement.Children.Add(Strong(T("Movement", "Bewegung")));
        movement.Children.Add(Choice(T("Movement", "Bewegung"), [(HolidaySettings.Full, T("Full", "Voll")), (HolidaySettings.Calm, T("Now and then", "Ab und zu")), (HolidaySettings.None, T("None", "Keine"))], _session.Holidays.Movement, v =>
        {
            _session.SetHolidays(h => h.Movement = v);
            Dispatcher.UIThread.Post(Reload);
        }));
        movement.Children.Add(Note(_session.Holidays.Movement switch
        {
            HolidaySettings.Calm => T("Something passes by every few seconds.", "Alle paar Sekunden zieht etwas vorbei."),
            HolidaySettings.None => T("A still picture.", "Ein stehendes Bild."),
            _ => T("Everything moves. If your deck can't keep up, it shows fewer pictures.", "Alles bewegt sich. Wenn dein Deck nicht mitkommt, zeigt es weniger Bilder."),
        }));

        if (_session.Holidays.Movement != HolidaySettings.None)
        {
            var press = Section(null);
            press.Children.Add(Strong(T("Press a key", "Taste drücken")));
            press.Children.Add(Note(holiday.Name switch
            {
                Holiday.Halloween => T("A ghost looks out.", "Ein Geist schaut heraus."),
                Holiday.Christmas => T("The snow falls off the key.", "Der Schnee fällt von der Taste."),
                Holiday.NewYear => T("A firework goes off.", "Ein Feuerwerk geht los."),
                _ => T("A chick hatches.", "Ein Küken schlüpft."),
            }));
            var show = Step("ShowPress", "play", T("Show me", "Zeig es mir"));
            show.HorizontalAlignment = HorizontalAlignment.Left;
            show.Click += (_, _) => _session.Poke();
            press.Children.Add(show);
        }

        AddDates(holiday, T("Switch on by date", "Nach Datum einschalten"));

        var font = Section(null);
        font.Children.Add(Strong(T("Font", "Schrift")));
        AddFonts(font, T("Usual font", "Übliche Schrift"), _session.Holidays.Font, chosen => _session.SetHolidays(h => h.Font = chosen));
        _panel.Children.Add(Note(T("Movement and font count for all holiday themes. The colors belong to the picture.", "Bewegung und Schrift gelten für alle Feiertagsdesigns. Die Farben gehören zum Bild.")));
    }

    private void BuildDates()
    {
        _panel.Children.Add(Note(T("Each theme comes and goes by itself, then your own returns. If two overlap, the nearer holiday shows.", "Jedes Design kommt und geht von selbst, danach kehrt deines zurück. Wenn sich zwei überschneiden, zeigt sich der nähere Feiertag.")));
        foreach (var holiday in Holiday.All)
            AddDates(holiday, holiday.Name == Holiday.Easter ? T("Easter Sunday", "Ostersonntag") : $"{Of(holiday.Name)}, {DayName(holiday.In(2000))}");
    }

    /// <summary>A holiday's switch, and from how many days before until how many after its theme shows.</summary>
    private void AddDates(Holiday holiday, string title)
    {
        var id = holiday.Name.Replace(" ", "");
        var dates = _session.Holidays.DatesOf(holiday);
        var card = Section(null);
        var toggle = new ToggleSwitch { Name = "Dates_" + id, IsChecked = dates.On, OnContent = "", OffContent = "", Margin = new Thickness(0, -6) };
        Avalonia.Automation.AutomationProperties.SetName(toggle, title);
        Grid.SetColumn(toggle, 1);
        card.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Strong(title), toggle } });
        toggle.IsCheckedChanged += (_, _) =>
        {
            if (_building)
                return;
            _session.SetDates(holiday, new HolidayDates { On = toggle.IsChecked == true, Before = dates.Before, After = dates.After });
            Dispatcher.UIThread.Post(() =>
            {
                if (_session.ThemeScreen == DeckScreen.EditTheme && !Themes.Same(_session.Theme.Scene, holiday.Name))
                    _session.CloseScreen(); // it was only on by date, so another theme is back
                else
                    Reload();
            });
        };
        if (!dates.On)
            return;

        var range = Note("");
        range.Name = "Range_" + id;
        var reset = Ui.Link(T("Reset", "Zurücksetzen"), "Reset_" + id, T($"{holiday.Before} days before, {holiday.After} after", $"{holiday.Before} Tage davor, {holiday.After} danach"));
        void Show()
        {
            var (from, until) = holiday.Next(dates, _session.Today);
            range.Text = T($"On from {DayName(from)} until {DayName(until)}{(holiday.Name == Holiday.Easter ? $" {until.Year}" : "")}.", $"An von {DayName(from)} bis {DayName(until)}{(holiday.Name == Holiday.Easter ? $" {until.Year}" : "")}.");
            reset.IsVisible = (dates.Before, dates.After) != (holiday.Before, holiday.After);
        }
        NumericUpDown Days(string side, string label, int value, Action<int> set)
        {
            var box = new NumericUpDown { Name = $"{side}_{id}", Value = value, Minimum = 0, Maximum = HolidayDates.Most, Increment = 1, FormatString = "0", Width = 128 };
            Avalonia.Automation.AutomationProperties.SetName(box, label);
            box.ValueChanged += (_, e) =>
            {
                if (_building || e.NewValue is not { } now)
                    return;
                set((int)now);
                _session.SetDates(holiday, dates);
                Show();
            };
            Grid.SetColumn(box, 1);
            card.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children = { new TextBlock { Text = label, FontSize = 13, Foreground = Ui.Dim, VerticalAlignment = VerticalAlignment.Center }, box },
            });
            return box;
        }
        dates = new HolidayDates { On = true, Before = dates.Before, After = dates.After };
        var before = Days(T("Before", "Davor"), T("Days before", "Tage davor"), dates.Before, v => dates = new HolidayDates { On = true, Before = v, After = dates.After });
        var after = Days(T("After", "Danach"), T("Days after", "Tage danach"), dates.After, v => dates = new HolidayDates { On = true, Before = dates.Before, After = v });
        reset.Click += (_, _) => (before.Value, after.Value) = (holiday.Before, holiday.After);
        Grid.SetColumn(reset, 1);
        range.VerticalAlignment = VerticalAlignment.Center;
        card.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, -2, -8, -6), Children = { range, reset } });
        Show();
    }
}
