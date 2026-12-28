using Dockhand.Core;
using System.Diagnostics;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Remote;
using Dockhand.Core.Runtime;
using Microsoft.Extensions.Hosting;

namespace Dockhand.Host.Linux;

/// <summary>An entry of the tray icon's menu. No text = a line between entries.</summary>
internal sealed record TrayEntry(int Id, string? Text, Action? Run = null, bool Checked = false, IReadOnlyList<TrayEntry>? Children = null)
{
    public bool Enabled => Run is not null || Children is { Count: > 0 };
}

/// <summary>What the tray icon says and offers, the same as on Windows (<see cref="Tray.TrayIcon"/>).</summary>
internal sealed class TrayMenu(DeckRuntime runtime, DeckPaths paths, ProfileStore profiles, RemoteServer remote, IDeckOverlay overlay, IHostApplicationLifetime lifetime)
{
    private const int PageBase = 100;

    public string Tooltip => $"{(runtime.Model?.Name ?? (runtime.DeckProblem is null ? "no deck (virtual only)" : "deck found, but not allowed yet"))} · {runtime.CurrentPage}{(runtime.IsAsleep ? " · screen off" : "")}";

    public IReadOnlyList<TrayEntry> Entries()
    {
        var link = remote.Link;
        var shortcut = profiles.Current.Popup is { } p ? p.Hotkey : new PopupSettings().Hotkey;
        var pages = runtime.Pages.Select((name, i) => new TrayEntry(PageBase + i, name, () => runtime.GoToPage(name), Checked: name == runtime.CurrentPage)).ToList();
        return
        [
            new(1, runtime.Model is { } m ? $"{m.Name} connected" : runtime.DeckProblem is null ? "No deck connected" : "Deck found, but Linux doesn't allow it yet"),
            .. runtime.Model is null && runtime.DeckProblem is not null ? [new TrayEntry(2, "Show how to allow it", ShowProblem)] : Array.Empty<TrayEntry>(),
            new(3, null),
            new(4, "Open editor", OpenEditor),
            .. overlay is NoDeckOverlay ? Array.Empty<TrayEntry>() : [new TrayEntry(5, string.IsNullOrWhiteSpace(shortcut) ? "On-screen deck" : $"On-screen deck ({shortcut})", overlay.Toggle)],
            link is null ? new(6, "Phone remote (off: turn on in the editor)") : new(6, "Phone remote: open link", () => Open(link)),
            new(7, "Page", Children: pages),
            new(8, "Screen off", () => { if (runtime.IsAsleep) runtime.Wake(); else runtime.Sleep(); }, Checked: runtime.IsAsleep),
            new(9, "Reconnect deck", runtime.ReconnectDeck),
            new(10, null),
            new(11, "Open profile folder", () => OpenFolder(paths.ConfigDirectory)),
            new(12, "Open logs", () => OpenFolder(paths.LogsDirectory)),
            new(13, null),
            new(14, "Quit Dockhand", lifetime.StopApplication),
            new(15, $"Dockhand {AppVersion.Text}"), // greyed out: it only says which version this is
        ];
    }

    /// <summary>A click on the icon itself.</summary>
    public void Activate()
    {
        if (runtime.Model is null && runtime.DeckProblem is null && overlay is not NoDeckOverlay)
            overlay.Toggle();
        else
            OpenEditor();
    }

    /// <summary>The command is too long for a menu, so it goes into a text file that can be copied from.</summary>
    private void ShowProblem()
    {
        Directory.CreateDirectory(paths.DataDirectory);
        var file = Path.Combine(paths.DataDirectory, "allow-the-deck.txt");
        File.WriteAllText(file, $"{runtime.DeckProblem}\n\nThe rule it adds:\n\n{Dockhand.Device.LinuxAccess.Rules}");
        Open(file);
    }

    public static void OpenEditor()
    {
        if (Environment.ProcessPath is { } exe)
            Process.Start(new ProcessStartInfo(exe, "edit") { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory })?.Dispose();
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Open(path);
    }

    private static void Open(string what) => Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose();
}
