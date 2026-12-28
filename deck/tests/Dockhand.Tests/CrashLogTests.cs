using Dockhand.Core.Configuration;
using Dockhand.Editor;

namespace Dockhand.Tests;

public sealed class CrashLogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dockhand-crash-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void An_error_is_appended_with_its_stack()
    {
        var logs = Path.Combine(_root, "logs");
        Exception? thrown = null;
        try { throw new InvalidOperationException("boom"); } catch (Exception ex) { thrown = ex; }

        var path = CrashLog.Write(logs, thrown, "crash");
        CrashLog.Write(logs, new IOException("again"), "error");

        Assert.Equal(Path.Combine(logs, CrashLog.FileName), path);
        var text = File.ReadAllText(path!);
        Assert.Contains("boom", text);
        Assert.Contains("again", text);
        Assert.Contains("editor, crash", text);
    }

    [Fact]
    public void A_log_folder_that_cannot_be_written_does_not_hide_the_error()
    {
        var blocker = Path.Combine(_root, "file");
        Directory.CreateDirectory(_root);
        File.WriteAllText(blocker, "x"); // a file where the folder should be
        Assert.Null(CrashLog.Write(Path.Combine(blocker, "logs"), new Exception("x"), "crash"));
    }

    [Fact]
    public void Backups_go_to_the_data_folder_until_one_is_chosen()
    {
        var paths = new DeckPaths(Path.Combine(_root, "profile.json"), Path.Combine(_root, "data"));
        Assert.Equal(Path.Combine(_root, "data", "backups"), paths.BackupsDirectory);
        Assert.True(new BackupSettings().IsDefault);
    }
}
