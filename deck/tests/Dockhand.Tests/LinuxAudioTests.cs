#pragma warning disable CA1416 // skipped elsewhere; the analyzer can't see that
using System.Diagnostics;
using Dockhand.Actions.Desktop;

namespace Dockhand.Tests;

/// <summary>Against a sound server of its own, with speakers and a microphone that make no sound.</summary>
public sealed class LinuxAudioTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-audio-").FullName;
    private Process? _server;

    private string Address => $"unix:{_dir}/native";

    public void Dispose()
    {
        _server?.Kill();
        _server?.Dispose();
        TempFolder.Delete(_dir);
    }

    private async Task StartServer(string more = "")
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() && File.Exists("/usr/bin/pulseaudio") && File.Exists("/usr/bin/pactl"), "needs pulseaudio");
        var script = Path.Combine(_dir, "server.pa");
        File.WriteAllText(script, $"""
            load-module module-native-protocol-unix auth-anonymous=1 socket={_dir}/native
            load-module module-null-sink sink_name=speakers
            {more}
            """);
        var start = new ProcessStartInfo("/usr/bin/pulseaudio", ["-n", "--daemonize=no", "--exit-idle-time=-1", "--use-pid-file=no", "--system=no", "-F", script]) { RedirectStandardError = true };
        start.Environment["XDG_RUNTIME_DIR"] = start.Environment["HOME"] = _dir;
        _server = Process.Start(start)!;
        _server.ErrorDataReceived += (_, _) => { };
        _server.BeginErrorReadLine();
        await Wait.Until(() => File.Exists(Path.Combine(_dir, "native")));
    }

    private string Pactl(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/pactl", ["-s", Address, .. arguments]) { RedirectStandardOutput = true })!;
        return process.StandardOutput.ReadToEnd();
    }

    [Fact]
    public async Task Volume_and_mute_reach_the_speakers_and_changes_by_others_are_noticed()
    {
        await StartServer("load-module module-null-sink sink_name=pipe\nload-module module-remap-source source_name=mic master=pipe.monitor\nset-default-sink speakers\nset-default-source mic");
        var audio = new LinuxAudio(Address);
        Pactl("set-sink-volume", "speakers", "50%");
        Assert.False(audio.IsMuted(AudioDevice.Speakers));
        await Wait.Until(() => audio.Level() is > 0.49f and < 0.51f);

        // A knob turned quickly: every click counts.
        for (var i = 0; i < 10; i++)
            Assert.True(audio.Change(0.02f));
        await Wait.Until(() => Pactl("get-sink-volume", "speakers").Contains("70%", StringComparison.Ordinal));
        Assert.True(audio.Change(5));
        await Wait.Until(() => Pactl("get-sink-volume", "speakers").Contains("100%", StringComparison.Ordinal), because: "it stops at full volume");

        Assert.True(audio.SetMuted(AudioDevice.Speakers, true));
        await Wait.Until(() => Pactl("get-sink-mute", "speakers").Contains("yes", StringComparison.Ordinal));
        Assert.True(audio.Change(0.02f));
        await Wait.Until(() => Pactl("get-sink-mute", "speakers").Contains("no", StringComparison.Ordinal), because: "louder switches the sound on");

        Assert.False(audio.IsMuted(AudioDevice.Microphone));
        Pactl("set-source-mute", "mic", "1");
        await Wait.Until(() => audio.IsMuted(AudioDevice.Microphone) == true, because: "another program muted it");
        Assert.False(audio.SetMuted(AudioDevice.Microphone, false));
        await Wait.Until(() => Pactl("get-source-mute", "mic").Contains("no", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_microphone_there_is_nothing_to_mute()
    {
        await StartServer();
        var audio = new LinuxAudio(Address);
        Assert.False(audio.IsMuted(AudioDevice.Speakers));
        Assert.Null(audio.IsMuted(AudioDevice.Microphone));
        Assert.Null(audio.SetMuted(AudioDevice.Microphone, true));
    }

    [Fact]
    public void Without_a_sound_server_nothing_happens()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only");
        var audio = new LinuxAudio($"unix:{_dir}/none");
        Assert.Null(audio.IsMuted(AudioDevice.Speakers));
        Assert.False(audio.Change(0.02f));
    }
}
