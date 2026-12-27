using System.Runtime.InteropServices;
using Dockhand.Core.Connect;
using Microsoft.Extensions.Logging;
using Tmds.DBus.Protocol;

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
        return await Task.Run(() => MessageBoxW(IntPtr.Zero, Text(request), "Dockhand: allow an app?", YesNo | QuestionIcon | DefaultNo | SetForeground | TopMost) == Yes, ct);
    }

    internal static string Text(ConnectApprovalRequest r)
    {
        var lines = new List<string>
        {
            r.Replacing
                ? $"\"{r.Name}\" ({r.App}) wants to connect again with new details."
                : $"\"{r.Name}\" ({r.App}) wants to add keys to your deck.",
            "",
            "If you allow it, it can offer actions that you place on keys, show text on those keys, and receive their presses. It cannot see your profile or other apps' keys.",
        };
        if (r.Launch is not null)
            lines.Add($"\nDockhand may start it with:\n{r.Launch}");
        if (r.Callback is not null)
            lines.Add($"\nPresses are sent to:\n{r.Callback}");
        lines.Add("\nAllow it?");
        return string.Join('\n', lines);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);
}
