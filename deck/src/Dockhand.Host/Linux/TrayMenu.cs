using Dockhand.Core;
using System.Diagnostics;
using Dockhand.Core.Configuration;
using Dockhand.Core.Popups;
using Dockhand.Core.Remote;
using Dockhand.Core.Runtime;
using Microsoft.Extensions.Hosting;
using static Dockhand.Core.Texts;

namespace Dockhand.Host.Linux;

/// <summary>An entry of the tray icon's menu. No text = a line between entries.</summary>
internal sealed record TrayEntry(int Id, string? Text, Action? Run = null, bool Checked = false, IReadOnlyList<TrayEntry>? Children = null)
{
    public bool Enabled => Run is not null || Children is { Count: > 0 };
}

/// <summary>What the tray icon says and offers, the same as on Windows (<see cref="Tray.TrayIcon"/>).</summary>
internal sealed class TrayMenu(DeckRuntime runtime, DeckPaths paths, ProfileStore profiles, RemoteServer remote, IDeckOverlay overlay, IHostApplicationLifetime lifetime, Updates updates)
{
    private const int PageBase = 100;

    public string Tooltip => $"{(runtime.Model?.Name ?? (runtime.DeckProblem is null ? T("no deck (virtual only)", "kein Deck (nur virtuell)") : T("deck found, but not allowed yet", "Deck gefunden, aber noch nicht erlaubt")))} · {runtime.CurrentPage}{(runtime.IsAsleep ? T(" · screen off", " · Bildschirm aus") : "")}";

    public IReadOnlyList<TrayEntry> Entries()
    {
        var link = remote.Link;
        var shortcut = profiles.Current.Popup is { } p ? p.Hotkey : new PopupSettings().Hotkey;
        var pages = runtime.Pages.Select((name, i) => new TrayEntry(PageBase + i, name, () => runtime.GoToPage(name), Checked: name == runtime.CurrentPage)).ToList();
        return
        [
            new(1, runtime.Model is { } m ? T($"{m.Name} connected", $"{m.Name} verbunden") : runtime.DeckProblem is null ? T("No deck connected", "Kein Deck verbunden") : T("Deck found, but Linux doesn't allow it yet", "Deck gefunden, aber Linux erlaubt es noch nicht")),
            .. runtime.Model is null && runtime.DeckProblem is not null ? [new TrayEntry(2, T("Show how to allow it", "Zeigen, wie man es erlaubt"), ShowProblem)] : Array.Empty<TrayEntry>(),
            new(3, null),
            new(4, T("Open editor", "Editor öffnen"), OpenEditor),
            .. overlay is NoDeckOverlay ? Array.Empty<TrayEntry>() : [new TrayEntry(5, string.IsNullOrWhiteSpace(shortcut) ? T("On-screen deck", "Deck am Bildschirm") : T($"On-screen deck ({shortcut})", $"Deck am Bildschirm ({Keys(shortcut)})"), overlay.Toggle)],
            link is null ? new(6, T("Phone remote (off: turn on in the editor)", "Handy-Fernbedienung (aus: im Editor einschalten)")) : new(6, T("Phone remote: open link", "Handy-Fernbedienung: Link öffnen"), () => Open(link)),
            new(7, T("Page", "Seite"), Children: pages),
            new(8, T("Screen off", "Bildschirm aus"), () => { if (runtime.IsAsleep) runtime.Wake(); else runtime.Sleep(); }, Checked: runtime.IsAsleep),
            new(9, T("Reconnect deck", "Deck neu verbinden"), runtime.ReconnectDeck),
            new(10, null),
            new(11, T("Open profile folder", "Profilordner öffnen"), () => OpenFolder(paths.ConfigDirectory)),
            new(12, T("Open logs", "Protokolle öffnen"), () => OpenFolder(paths.LogsDirectory)),
            new(13, null),
            new(14, T("Quit Dockhand", "Dockhand beenden"), lifetime.StopApplication),
            .. updates.Line(T) is { } line ? [new TrayEntry(16, line, OpenEditor)] : Array.Empty<TrayEntry>(),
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
        File.WriteAllText(file, T($"{runtime.DeckProblem}\n\nThe rule it adds:\n\n{Dockhand.Device.LinuxAccess.Rules}", $"{runtime.DeckProblem}\n\nDiese Regel fügt es hinzu:\n\n{Dockhand.Device.LinuxAccess.Rules}"));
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
