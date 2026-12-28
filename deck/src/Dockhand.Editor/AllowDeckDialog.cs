using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Dockhand.Device;
using static Dockhand.Core.Texts;

namespace Dockhand.Editor;

/// <summary>Linux only: the deck is plugged in, but Dockhand may not use it until the user has run one command. Closes by itself once the deck works.</summary>
internal sealed class AllowDeckDialog : Window
{
    private readonly EditorSession _session;

    public AllowDeckDialog(EditorSession session)
    {
        _session = session;
        Title = Heading;
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        Background = Ui.Bg;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var close = Ui.Button(T("Close", "Schließen"), "ghost");
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(22, 20), Spacing = 14,
            Children =
            {
                new TextBlock { Text = Heading, FontSize = 20, FontWeight = FontWeight.SemiBold, FontFamily = Ui.DisplayFont, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap },
                Steps(),
                close,
            },
        };
        session.Changed += OnChanged;
        Closed += (_, _) => session.Changed -= OnChanged;
    }

    public static string Heading => T("Linux doesn't let Dockhand use the deck yet", "Linux lässt Dockhand das Deck noch nicht verwenden");

    /// <summary>What to do, with the command to copy. The wizard shows it too.</summary>
    public static StackPanel Steps()
    {
        var command = new TextBox { Name = "AllowCommand", Text = LinuxAccess.AllowCommand, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontFamily = new FontFamily("monospace") };
        var copy = Ui.Button(T("Copy command", "Befehl kopieren"), "primary");
        copy.Name = "CopyAllowCommand";
        copy.HorizontalAlignment = HorizontalAlignment.Left;
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(copy)?.Clipboard is not { } clipboard)
                return;
            await clipboard.SetTextAsync(command.Text);
            copy.Content = T("Copied", "Kopiert");
        };
        TextBlock Text(string text) => new() { Text = text, Foreground = Ui.Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        return new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Text(T("Run this command once in a terminal. It asks for your password and saves a rule that lets you use the deck.", "Führ diesen Befehl einmal in einem Terminal aus. Er fragt nach deinem Passwort und speichert eine Regel, mit der du das Deck verwenden darfst.")),
                command,
                copy,
                Text(T("The deck lights up by itself. If it doesn't, unplug it and plug it in again.", "Das Deck leuchtet dann von selbst auf. Wenn nicht, steck es ab und wieder an.")),
            },
        };
    }

    private void OnChanged()
    {
        if (!_session.DeckNotAllowed)
            Close();
    }
}
