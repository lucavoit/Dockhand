#pragma warning disable CA1416 // skipped elsewhere; the analyzer can't see that
using Dockhand.Actions.Media;
using Dockhand.Core.Linux;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;
using Tmds.DBus.Protocol;

namespace Dockhand.Tests;

/// <summary>Players on a D-Bus of their own.</summary>
public sealed class LinuxMediaTests : IDisposable
{
    private const string PlayerPath = "/org/mpris/MediaPlayer2", Player = "org.mpris.MediaPlayer2.Player";
    private readonly string _dir = Directory.CreateTempSubdirectory("dockhand-media-").FullName;

    public void Dispose() => TempFolder.Delete(_dir);

    private sealed class FakePlayer
    {
        public string Status = "Playing", Title = "Midnight Harbour";
        public string? Cover;
        public readonly List<string> Asked = [];

        public Task<DBusConnection> StartAsync(TestBus bus, string name) => bus.ServeAsync("org.mpris.MediaPlayer2." + name, PlayerPath, c =>
        {
            if (c.Request.MemberAsString != "GetAll")
            {
                lock (Asked)
                    Asked.Add(c.Request.MemberAsString!);
                TestBus.Reply(c);
                return;
            }
            var song = new Dict<string, VariantValue> { ["xesam:title"] = Title, ["xesam:artist"] = VariantValue.Array(new string[] { "The Paper Boats", "Ana" }), ["mpris:length"] = 214_000_000UL };
            if (Cover is not null)
                song["mpris:artUrl"] = Cover;
            TestBus.Reply(c, "a{sv}", (ref MessageWriter w) => w.WriteDictionary(new Dictionary<string, VariantValue>
            {
                ["PlaybackStatus"] = Status, ["Position"] = 82_000_000L, ["Metadata"] = song.AsVariantValue(),
            }));
        });

        public static void Changed(DBusConnection bus) => TestBus.Signal(bus, PlayerPath, LinuxBus.Properties, "PropertiesChanged", "sa{sv}as", (ref MessageWriter w) =>
        {
            w.WriteString(Player);
            w.WriteDictionary(new Dictionary<string, VariantValue>());
            w.WriteArray(Array.Empty<string>());
        });
    }

    [Fact]
    public async Task Songs_show_up_change_and_take_the_media_keys()
    {
        using var bus = TestBus.Start();
        var file = Path.Combine(_dir, "my cover.png");
        using (var image = NowPlayingTests.Cover())
        using (var png = image.Encode(SKEncodedImageFormat.Png, 90))
            File.WriteAllBytes(file, png.ToArray());
        var spotify = new FakePlayer { Status = "Paused", Cover = new Uri(file).AbsoluteUri };
        var browser = new FakePlayer { Title = "A video" };
        using var spotifyBus = await spotify.StartAsync(bus, "spotify");
        using var browserBus = await browser.StartAsync(bus, "firefox.instance_1_42");
        using var repeats = await new FakePlayer().StartAsync(bus, "playerctld");

        // Through the filter a Flatpak has, with the installer's permissions.
        var sandboxed = await bus.ConnectAsFlatpakAsync(_dir, LinuxTrayTests.FlatpakPermissions());
        var service = new NowPlayingService(() => new LinuxMediaSource(async () => sandboxed ?? await bus.ConnectAsync()));
        using var stop = new CancellationTokenSource();
        service.Attach(NullLogger.Instance, () => Task.CompletedTask);
        var run = service.RunAsync(stop.Token);
        await Wait.Until(() => service.Tracks.Count == 2);
        Assert.Equal("A video", service.Find(null)?.Title); // the one that plays
        var song = service.Find(["spotify"])!;
        Assert.Equal(("Midnight Harbour", "The Paper Boats, Ana", false), (song.Title, song.Artist, song.Playing));
        Assert.Equal((82, 214), ((int)song.Position.TotalSeconds, (int)song.Length.TotalSeconds));
        Assert.Equal(300, song.Cover?.Width);

        Assert.True(await service.SkipAsync(next: true));
        Assert.True(await service.PressAsync(MediaCommand.PlayPause));
        Assert.Equal(["Next", "PlayPause"], browser.Asked);
        Assert.Empty(spotify.Asked);

        (browser.Status, spotify.Status, spotify.Title) = ("Paused", "Playing", "Second song");
        FakePlayer.Changed(spotifyBus);
        await Wait.Until(() => service.Find(null)?.Title == "Second song", because: "the player said that it changed");
        spotify.Status = "Paused";
        FakePlayer.Changed(spotifyBus);
        await Wait.Until(() => service.Find(null) is { Title: "Second song", Playing: false }, because: "what played last stays when all are paused");

        spotifyBus.Dispose();
        await Wait.Until(() => service.Find(null)?.Title == "A video", because: "the player was closed");
        browserBus.Dispose();
        await Wait.Until(() => service.Tracks.Count == 0);
        Assert.False(await service.PressAsync(MediaCommand.PlayPause));
        await stop.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        await service.StopRunAsync(final: true);
    }
}
