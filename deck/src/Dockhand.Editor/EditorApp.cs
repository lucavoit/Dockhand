using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Dockhand.Core.Configuration;

namespace Dockhand.Editor;

/// <summary>Avalonia application for "Dockhand edit". Code-only (no XAML) to stay small.</summary>
public sealed class EditorApp : Application
{
    internal static DeckPaths Paths { get; set; } = new();
    private static Updates? _updates;

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Default; // like the system, until the profile is read
        Ui.Apply(this);
        TitleBar.Style(this, Ui.Text, Ui.CaptionButton, Ui.CaptionButton);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _updates = Dockhand.Core.NewVersions.For(Paths);
            // The window saves when it closes, and with it the editor ends. The new version opens its own.
            _updates.Leave += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.MainWindow?.Close());
            var ends = new CancellationTokenSource();
            desktop.Exit += (_, _) => ends.Cancel();
            _ = _updates.KeepLookingAsync(ends.Token);
            desktop.MainWindow = FirstWindow(desktop);
            _ = OneEditor.ListenAsync(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => BringForward(desktop.MainWindow)), ends.Token);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>The editor, or the window that repairs a profile it can't read.</summary>
    private static Avalonia.Controls.Window FirstWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            return NewWindow();
        }
        catch (Exception ex) when (DamagedProfile.IsDamage(ex))
        {
            RepairWindow repair = null!;
            repair = new RepairWindow(new DamagedProfile(Paths, Path.Combine(AppContext.BaseDirectory, "profile.example.json")), () =>
            {
                var window = NewWindow();
                desktop.MainWindow = window;
                window.Show();
                repair.Close();
            });
            return repair;
        }
    }

    private static void BringForward(Avalonia.Controls.Window? window)
    {
        if (window is null)
            return;
        if (window.WindowState == Avalonia.Controls.WindowState.Minimized)
            window.WindowState = Avalonia.Controls.WindowState.Normal;
        window.Activate();
        // A dialog on top is where the next click has to go.
        window.OwnedWindows.LastOrDefault()?.Activate();
    }

    private static MainWindow NewWindow() =>
        new(new EditorSession(Paths, new ActionCatalogView(secrets: Dockhand.Core.Security.SecretStore.CreateDefault(), connectDirectory: Paths.ConnectAppsDirectory, paths: Paths)), _updates);

    /// <summary>The windows are built in one language. For another one the editor opens again in the same place, back in the settings.</summary>
    internal static void Reopen(MainWindow old)
    {
        if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop || desktop.MainWindow != old)
            return;
        if (!old.TrySave())
            return; // the old window says why
        var window = NewWindow();
        (window.Width, window.Height, window.WindowState) = (old.Width, old.Height, old.WindowState);
        (window.WindowStartupLocation, window.Position) = (Avalonia.Controls.WindowStartupLocation.Manual, old.Position);
        desktop.MainWindow = window;
        window.Show();
        old.Close();
        window.ShowSettings();
    }

    // Drawn window decorations are what lets the title bar be our own on Linux. Without them the desktop's bar stays.
#pragma warning disable AVALONIA_X11_CSD
    public static AppBuilder Build() => AppBuilder.Configure<EditorApp>().UsePlatformDetect().With(new X11PlatformOptions { EnableDrawnDecorations = true });
#pragma warning restore AVALONIA_X11_CSD

    /// <summary>Entry point for "Dockhand edit". One editor at a time.</summary>
    public static int Run(DeckPaths paths, string[] args)
    {
        using var single = OneEditor.TryTake();
        if (single is null)
        {
            OneEditor.ShowOther();
            return 0;
        }
        Paths = paths;
        CrashLog.Watch(paths.LogsDirectory);
        return Build().StartWithClassicDesktopLifetime(args);
    }
}
