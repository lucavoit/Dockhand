using System.Diagnostics;

namespace Dockhand.Actions.Desktop;

/// <summary>
/// The Linux program for a Windows one that ready-made keys start, such as the calculator. Which one there is
/// depends on the desktop, so several are tried; many are Flatpaks, which have no command of their own.
/// </summary>
internal static class LinuxPrograms
{
    /// <summary>Runs the first that is there. A name with dots is a Flatpak. "--" ends the names; the rest goes to the program.</summary>
    private const string FirstOf = """
        names=; while [ "$1" != -- ]; do names="$names $1"; shift; done; shift
        for n in $names; do case $n in
        *.*) flatpak info "$n" >/dev/null 2>&1 && exec flatpak run "$n" "$@" ;;
        *) command -v "$n" >/dev/null 2>&1 && exec "$n" "$@" ;;
        esac; done
        """;

    private static readonly Dictionary<string, string[]> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["calc"] = ["gnome-calculator", "kcalc", "org.gnome.Calculator", "org.kde.kcalc", "qalculate-gtk", "mate-calc", "galculator"],
        ["taskmgr"] = ["gnome-system-monitor", "plasma-systemmonitor", "org.gnome.SystemMonitor", "io.missioncenter.MissionCenter", "ksysguard"],
        ["chrome"] = ["google-chrome", "google-chrome-stable", "com.google.Chrome", "chromium", "chromium-browser", "org.chromium.Chromium"],
        ["msedge"] = ["microsoft-edge", "microsoft-edge-stable", "com.microsoft.Edge"],
        ["firefox"] = ["firefox", "org.mozilla.firefox"],
        ["brave"] = ["brave-browser", "brave", "com.brave.Browser"],
        ["opera"] = ["opera", "com.opera.Opera"],
    };

    /// <summary>Null on Windows, and for programs that are started under their own name.</summary>
    public static ProcessStartInfo? Find(string program, IEnumerable<string> arguments) => OperatingSystem.IsLinux() ? Of(program, [.. arguments]) : null;

    internal static ProcessStartInfo? Of(string program, IReadOnlyList<string> arguments)
    {
        var name = program.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase))
            return new ProcessStartInfo("xdg-open") { UseShellExecute = false, ArgumentList = { arguments is [var folder, ..] && Path.IsPathRooted(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) } };
        if (!Known.TryGetValue(name, out var names))
            return null;
        // The usual browser is better than none.
        var fallback = arguments is [var first, ..] && first.Contains("://", StringComparison.Ordinal) ? "exec xdg-open \"$1\"" : "exit 127";
        var info = new ProcessStartInfo("sh") { UseShellExecute = false, ArgumentList = { "-c", FirstOf + "\n" + fallback, "sh" } };
        foreach (var arg in names.Append("--").Concat(arguments))
            info.ArgumentList.Add(arg);
        return info;
    }
}
