using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>The parts of windows that ask one question.</summary>
internal static class Question
{
    public static Button Choice(string id, string kind, string text, string about, Action click)
    {
        var button = Ui.Button("", kind);
        button.Name = id;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Padding = new Thickness(14, 10);
        button.Content = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 14 },
                new TextBlock { Text = about, FontSize = 12, FontWeight = FontWeight.Normal, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 },
            },
        };
        Avalonia.Automation.AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    public static TextBlock Title(string text) => new() { Text = text, FontSize = 20, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap };

    public static TextBlock Text(string text, IBrush? color = null) => new() { Text = text, Foreground = color ?? Ui.Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap };
}

internal enum UnsavedChoice { Stay, Retry, Discard }

/// <summary>Shown when the editor closes with edits that can't be saved.</summary>
internal sealed class UnsavedDialog : Window
{
    public UnsavedDialog(string problem, string path)
    {
        Title = T("Changes not saved", "Änderungen nicht gespeichert");
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        Background = Ui.Bg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var stay = Ui.Button(T("Back to the editor", "Zurück zum Editor"), "ghost");
        stay.Name = "StayUnsaved";
        stay.IsCancel = true;
        stay.HorizontalAlignment = HorizontalAlignment.Right;
        stay.Click += (_, _) => Close(UnsavedChoice.Stay);
        Content = new StackPanel
        {
            Margin = new Thickness(22, 20), Spacing = 14,
            Children =
            {
                Question.Title(Title),
                Question.Text(T($"Dockhand can't write {path}.", $"Dockhand kann {path} nicht schreiben.")),
                Question.Text(problem, Ui.Error),
                Question.Choice("RetrySave", "primary", T("Try again", "Noch einmal versuchen"), T("Saves your changes and closes the editor.", "Speichert deine Änderungen und schließt den Editor."), () => Close(UnsavedChoice.Retry)),
                Question.Choice("DiscardSave", "quiet", T("Close without saving", "Ohne Speichern schließen"), T("Everything since the last save is lost.", "Alles seit dem letzten Speichern geht verloren."), () => Close(UnsavedChoice.Discard)),
                stay,
            },
        };
    }
}

/// <summary>Takes the place of the editor when profile.json can't be read.</summary>
internal sealed class RepairWindow : Window
{
    public RepairWindow(DamagedProfile damaged, Action repaired)
    {
        Title = "Dockhand";
        Width = 500;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        Background = Ui.Bg;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var problem = Question.Text("", Ui.Error);
        problem.Name = "RepairProblem";
        problem.IsVisible = false;
        void Try(Func<bool> repair)
        {
            try
            {
                if (repair())
                {
                    repaired();
                    return;
                }
                problem.Text = T("None of the backups can be read.", "Keine der Sicherungen lässt sich lesen.");
            }
            catch (Exception ex)
            {
                problem.Text = T($"That didn't work: {ex.Message}", $"Das hat nicht geklappt: {ex.Message}");
            }
            problem.IsVisible = true;
        }

        var panel = new StackPanel
        {
            Margin = new Thickness(22, 20), Spacing = 14,
            Children =
            {
                Question.Title(T("Your setup can't be read", "Deine Einrichtung lässt sich nicht lesen")),
                Question.Text(T($"The file {damaged.FilePath} is damaged. Whatever you choose, it is kept next to the new one.", $"Die Datei {damaged.FilePath} ist beschädigt. Egal was du wählst, sie bleibt neben der neuen erhalten.")),
            },
        };
        if (damaged.Backups() is [var newest, ..])
            panel.Children.Add(Question.Choice("UseBackup", "primary", T("Use the last backup", "Letzte Sicherung verwenden"),
                T($"From {File.GetLastWriteTime(newest):d MMM yyyy, HH:mm}.", $"Vom {File.GetLastWriteTime(newest).ToString("d. MMM yyyy, HH:mm", System.Globalization.CultureInfo.GetCultureInfo("de-AT"))}."), () => Try(() => damaged.RestoreBackup() is not null)));
        panel.Children.Add(Question.Choice("StartFresh", "quiet", T("Start fresh", "Neu anfangen"), T("Sets Dockhand up as after installing.", "Richtet Dockhand ein wie nach dem Installieren."), () => Try(() =>
        {
            damaged.StartFresh();
            return true;
        })));
        panel.Children.Add(problem);
        Content = panel;
    }
}
