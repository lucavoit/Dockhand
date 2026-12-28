using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Dockhand.Device;
using Microsoft.Win32.SafeHandles;

namespace Dockhand.Tests;

[SupportedOSPlatform("linux")]
public sealed class LinuxDeckTests : IDisposable
{
    // Usage page 0xFFA0, usage 1, 512 bytes in, 1024 bytes out, no report ID: how a vendor interface describes itself.
    private static readonly byte[] DeckDescriptor =
        [0x06, 0xA0, 0xFF, 0x09, 0x01, 0xA1, 0x01, 0x09, 0x02, 0x15, 0x00, 0x26, 0xFF, 0x00, 0x75, 0x08, 0x96, 0x00, 0x02, 0x81, 0x02,
         0x09, 0x03, 0x96, 0x00, 0x04, 0x91, 0x02, 0xC0];
    private static readonly byte[] KeyboardDescriptor =
        [0x05, 0x01, 0x09, 0x06, 0xA1, 0x01, 0x05, 0x07, 0x19, 0xE0, 0x29, 0xE7, 0x75, 0x01, 0x95, 0x08, 0x81, 0x02, 0x95, 0x05, 0x05, 0x08, 0x91, 0x02, 0x95, 0x01, 0x75, 0x03, 0x91, 0x01, 0xC0];

    private readonly string _root = Directory.CreateTempSubdirectory("dockhand-hidraw").FullName;
    private string Sys => Path.Combine(_root, "sys");
    private string Dev => Path.Combine(_root, "dev");

    public LinuxDeckTests()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only");
        Directory.CreateDirectory(Sys);
        Directory.CreateDirectory(Dev);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private void Plug(string name, string id, byte[] descriptor)
    {
        var device = Directory.CreateDirectory(Path.Combine(Sys, name, "device")).FullName;
        File.WriteAllText(Path.Combine(device, "uevent"), $"DRIVER=hid-generic\nHID_ID={id}\nHID_NAME=HOTSPOTEKUSB\nHID_UNIQ=355499441494\n");
        File.WriteAllBytes(Path.Combine(device, "report_descriptor"), descriptor);
        File.WriteAllText(Path.Combine(Dev, name), "");
    }

    [Fact]
    public void The_descriptor_says_what_an_interface_is_for()
    {
        var deck = HidReportDescriptor.Parse(DeckDescriptor);
        Assert.Equal([0xFFA00001u], deck.Usages);
        Assert.Equal(1025, deck.MaxOutputLength);
        var keyboard = HidReportDescriptor.Parse(KeyboardDescriptor);
        Assert.Equal([0x00010006u], keyboard.Usages);
        Assert.Equal(2, keyboard.MaxOutputLength);
        Assert.Empty(HidReportDescriptor.Parse([0x06, 0xA0]).Usages); // cut off
    }

    [Fact]
    public void The_kernels_files_are_read_although_they_name_a_wrong_size()
    {
        const string file = "/sys/class/net/lo/address";
        Assert.SkipUnless(File.Exists(file), "no /sys here");
        Assert.True(new FileInfo(file).Length > 18);
        Assert.Equal("00:00:00:00:00:00\n"u8.ToArray(), HidrawDeviceSource.ReadSys(file));
    }

    [Fact]
    public void Only_the_decks_own_interface_counts()
    {
        Plug("hidraw0", "0003:0000046D:0000C52B", DeckDescriptor);
        Plug("hidraw1", "0003:00000300:00003002", KeyboardDescriptor);
        Plug("hidraw2", "0003:00000300:00003002", DeckDescriptor);
        using var source = new HidrawDeviceSource(Sys, Dev);
        var deck = Assert.Single(source.Enumerate());
        Assert.Equal((Path.Combine(Dev, "hidraw2"), "akp03e-rev2", "355499441494"), (deck.Path, deck.Model.Id, deck.SerialNumber));
        Assert.Equal(3, source.List().Count);
    }

    [Fact]
    public async Task Plugging_in_and_getting_permission_are_noticed()
    {
        using var source = new HidrawDeviceSource(Sys, Dev);
        var changes = 0;
        source.Changed += (_, _) => Interlocked.Increment(ref changes);
        Plug("hidraw5", "0003:00000300:00003002", DeckDescriptor);
        await Wait.Until(() => Volatile.Read(ref changes) == 1);
        File.SetUnixFileMode(Path.Combine(Dev, "hidraw5"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        await Wait.Until(() => Volatile.Read(ref changes) == 2);
    }

    [Fact]
    public void A_deck_without_permission_says_how_to_get_it()
    {
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "root may open everything");
        Plug("hidraw0", "0003:00000300:00003002", DeckDescriptor);
        File.SetUnixFileMode(Path.Combine(Dev, "hidraw0"), UnixFileMode.None);
        using var source = new HidrawDeviceSource(Sys, Dev);
        var error = Assert.Throws<DeckAccessException>(() => source.Open(source.Enumerate()[0]));
        Assert.Contains("udev | sudo tee /etc/udev/rules.d/70-dockhand.rules", error.Message);
    }

    [Fact]
    public async Task Reads_and_writes_pass_and_closing_ends_a_waiting_read()
    {
        var fds = new int[2];
        Assert.Equal(0, socketpair(1, 5 /* SOCK_SEQPACKET: keeps reports apart, as hidraw does */, 0, fds));
        using var deck = new SafeFileHandle(fds[1], ownsHandle: true);
        var stream = new HidrawDeviceSource.Stream(new SafeFileHandle(fds[0], ownsHandle: true), maxOutputLength: 1025);
        stream.Write(new byte[513]);
        var received = new byte[2000];
        Assert.Equal(1025, recv(deck, received, received.Length, 0));

        var buffer = new byte[1025];
        Assert.Equal(3, send(deck, "ACK"u8.ToArray(), 3, 0));
        Assert.Equal(3, stream.Read(buffer));

        var waiting = Task.Run(() => Assert.ThrowsAny<ObjectDisposedException>(() => stream.Read(buffer)));
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        var clock = Stopwatch.StartNew();
        stream.Dispose();
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(clock.ElapsedMilliseconds < 1000);
    }

    [Fact]
    public void An_unplugged_deck_ends_the_read_with_an_error()
    {
        var fds = new int[2];
        Assert.Equal(0, socketpair(1, 5, 0, fds));
        using var stream = new HidrawDeviceSource.Stream(new SafeFileHandle(fds[0], ownsHandle: true), 0);
        new SafeFileHandle(fds[1], ownsHandle: true).Dispose();
        Assert.Throws<IOException>(() => stream.Read(new byte[10]));
    }

    [Fact]
    public void The_rule_only_opens_the_deck()
    {
        var rules = LinuxAccess.Rules.Split('\n').Where(l => l.Length > 0 && l[0] != '#').ToList();
        Assert.Equal("SUBSYSTEM==\"hidraw\", ATTRS{idVendor}==\"0300\", TAG+=\"uaccess\"", Assert.Single(rules));
    }

    [DllImport("libc")] private static extern int socketpair(int domain, int type, int protocol, int[] fds);
    [DllImport("libc")] private static extern nint recv(SafeFileHandle fd, byte[] buffer, nint length, int flags);
    [DllImport("libc")] private static extern nint send(SafeFileHandle fd, byte[] buffer, nint length, int flags);
}
