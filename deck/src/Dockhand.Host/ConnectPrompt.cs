using System.Runtime.InteropServices;
using Dockhand.Core.Connect;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Host;

/// <summary>
/// Asks whether an app may connect: in a message box on Windows, in a notification on Linux. It shows what the person agrees to:
/// the name, what Dockhand would start and where it would call back. No answer within a minute
/// counts as no (the box stays until closed, but its answer is then ignored).
/// </summary>
public sealed class ConnectPrompt(ILogger<ConnectPrompt> log) : IConnectApproval
{
    private const uint YesNo = 0x4, QuestionIcon = 0x20, DefaultNo = 0x100, SetForeground = 0x10000, TopMost = 0x40000;
    private const int Yes = 6;

    public async Task<bool> AskAsync(ConnectApprovalRequest request, CancellationToken ct)
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                return await Linux.LinuxConnectPrompt.AskAsync(await Core.Linux.LinuxBus.ConnectAsync(), request, ct);
            }
            catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
            {
                log.LogWarning("{App} wants to connect, but the desktop can't ask you: {Message}", request.App, ex.Message);
                return false;
            }
        }
        if (!OperatingSystem.IsWindows())
            return false;
        return await Task.Run(() => MessageBoxW(IntPtr.Zero, Text(request), T("Dockhand: allow an app?", "Dockhand: App erlauben?"), YesNo | QuestionIcon | DefaultNo | SetForeground | TopMost) == Yes, ct);
    }

    internal static string Text(ConnectApprovalRequest r)
    {
        var lines = new List<string>
        {
            r.Replacing
                ? T($"\"{r.Name}\" ({r.App}) wants to connect again with new details.", $"„{r.Name}“ ({r.App}) will sich mit neuen Angaben wieder verbinden.")
                : T($"\"{r.Name}\" ({r.App}) wants to add keys to your deck.", $"„{r.Name}“ ({r.App}) will Tasten zu deinem Deck hinzufügen."),
            "",
            T("If you allow it, it can offer actions that you place on keys, show text on those keys, and receive their presses. It cannot see your profile or other apps' keys.", "Wenn du es erlaubst, kann die App Aktionen anbieten, die du auf Tasten legst, Text auf diesen Tasten zeigen und erfahren, wenn du sie drückst. Dein Profil und die Tasten anderer Apps sieht sie nicht."),
        };
        if (r.Launch is not null)
            lines.Add(T($"\nDockhand may start it with:\n{r.Launch}", $"\nDockhand darf sie starten mit:\n{r.Launch}"));
        if (r.Callback is not null)
            lines.Add(T($"\nPresses are sent to:\n{r.Callback}", $"\nTastendrücke gehen an:\n{r.Callback}"));
        lines.Add(T("\nAllow it?", "\nErlauben?"));
        return string.Join('\n', lines);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
}
