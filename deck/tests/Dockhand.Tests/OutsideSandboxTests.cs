using System.Diagnostics;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

public sealed class OutsideSandboxTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-out-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    [Theory]
    [InlineData("[Application]\nname=x\n\n[Session Bus Policy]\norg.kde.KWin=talk\norg.freedesktop.Flatpak=talk\n", true)]
    [InlineData("[Session Bus Policy]\norg.freedesktop.Flatpak=none\n", false)]
    [InlineData("[System Bus Policy]\norg.freedesktop.Flatpak=talk\n", false)]
    [InlineData("[Session Bus Policy]\norg.kde.KWin=talk\n", false)]
    public void The_permission_is_read_from_the_flatpak(string info, bool may) => Assert.Equal(may, OutsideSandbox.MayLeave(info));

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // as Connect passes it: one string
    public async Task A_program_gets_its_words_unchanged(bool oneString)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only");
        // Stands in for flatpak-spawn: runs what comes after its own options.
        var spawn = Script("flatpak-spawn", """[ "$1" = --host ] || exit 9; shift; case "$1" in --directory=*) cd "${1#*=}"; shift;; esac; exec "$@" """);
        var program = Script("my program", "pwd; printf '%s\\n' \"$@\"");
        var info = new ProcessStartInfo(program) { WorkingDirectory = _dir };
        if (oneString)
            info.Arguments = "--one \"two $HOME; words\"";
        else
        {
            info.ArgumentList.Add("--one");
            info.ArgumentList.Add("two $HOME; words");
        }
        var wrapped = OutsideSandbox.Wrap(info);
        Assert.Equal("flatpak-spawn", wrapped.FileName);
        wrapped.FileName = spawn;
        wrapped.RedirectStandardOutput = true;
        using var run = Process.Start(wrapped)!;
        Assert.Equal($"{_dir}\n--one\ntwo $HOME; words\n", await run.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_document_opens_in_its_program()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only");
        var document = Path.Combine(_dir, "a letter.txt");
        File.WriteAllText(document, "");
        var spawn = Script("flatpak-spawn", "shift; exec \"$@\"");
        Script("xdg-open", "echo \"opened $1\"");
        var wrapped = OutsideSandbox.Wrap(new ProcessStartInfo(document));
        wrapped.FileName = spawn;
        wrapped.Environment["PATH"] = _dir + ":" + Environment.GetEnvironmentVariable("PATH");
        wrapped.RedirectStandardOutput = true;
        using var run = Process.Start(wrapped)!;
        Assert.Equal($"opened {document}\n", await run.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("2", true)]
    [InlineData("0", false)]
    public async Task KDE_closes_the_windows_and_says_whether_there_were_any(string found, bool closed)
    {
        using var bus = TestBus.Start();
        string? script = null;
        DBusConnection? kwin = null;
        using var serving = kwin = await bus.ServeAsync("org.kde.KWin", "/Scripting", c =>
        {
            switch (c.Request.MemberAsString)
            {
                case "loadScript":
                    script = File.ReadAllText(c.Request.GetBodyReader().ReadString());
                    TestBus.Reply(c, "i", (ref MessageWriter w) => w.WriteInt32(1));
                    break;
                case "unloadScript":
                    TestBus.Reply(c, "b", (ref MessageWriter w) => w.WriteBool(true));
                    break;
                default:
                    TestBus.Reply(c);
                    var to = script!.Split("callDBus(\"")[1].Split('"')[0];
                    _ = kwin!.CallAsync(to, "/Close", "io.github.madebyotters.Dockhand.Close", "Closed", "s", (ref MessageWriter w) => w.WriteString(found));
                    break;
            }
        });
        using var flatpak = await bus.ConnectAsFlatpakAsync(_dir, LinuxTrayTests.FlatpakPermissions()) ?? await bus.ConnectAsync();
        Assert.Equal(closed, await OutsideSandbox.CloseWindowsAsync(flatpak, "Fire\"fox", _dir));
        Assert.Contains("fire\\u0022fox", script); // a name can't add lines to the script
    }

    private string Script(string name, string lines)
    {
        var file = Path.Combine(_dir, name);
        File.WriteAllText(file, "#!/bin/sh\n" + lines + "\n");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return file;
    }
}
