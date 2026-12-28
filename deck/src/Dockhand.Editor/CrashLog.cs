using System.Text;

namespace Dockhand.Editor;

/// <summary>
/// The editor runs in its own process, so when it dies nobody sees why. Every error nobody caught is
/// appended to <c>editor-error.log</c> in the logs folder (tray: Open logs).
/// </summary>
internal static class CrashLog
{
    public const string FileName = "editor-error.log";
    private const long MaxBytes = 256 * 1024;

    public static void Watch(string logsDirectory)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write(logsDirectory, e.ExceptionObject as Exception, e.IsTerminating ? "crash" : "error");
        TaskScheduler.UnobservedTaskException += (_, e) => Write(logsDirectory, e.Exception, "error in a task");
        // Logged only: the editor still closes the way it would have without this.
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => Write(logsDirectory, e.Exception, "crash");
    }

    /// <summary>Appends one entry. Never throws: a full disk must not hide the original error.</summary>
    public static string? Write(string logsDirectory, Exception? error, string what)
    {
        try
        {
            Directory.CreateDirectory(logsDirectory);
            var path = Path.Combine(logsDirectory, FileName);
            // Keeps one earlier file instead of growing for ever.
            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                File.Move(path, path + ".old", overwrite: true);
            var text = new StringBuilder()
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("  Dockhand ").Append(Dockhand.Core.AppVersion.Text)
                .Append(" editor, ").AppendLine(what)
                .AppendLine(error?.ToString() ?? "(no details)")
                .AppendLine();
            File.AppendAllText(path, text.ToString());
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
